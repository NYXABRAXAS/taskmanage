using System.Globalization;
using System.Net;
using System.Text;
using System.Text.Json;
using ProHorizon.TaskPortal.Endpoints;

namespace ProHorizon.TaskPortal.Services;

/// <summary>
/// The scheduled Daily Task Report e-mail: HTML summary in the body + the Daily Task Report PDF attached.
/// Sent once per working day at Settings → Email report → time (app time zone), to the chosen To / CC users.
/// </summary>
public static class DailyReportMailer
{
    const string StateKey = "emailReportState";          // settings row (not part of PortalSettings)
    const int MaxAttemptsPerDay = 3;
    static readonly TimeSpan RetryAfter = TimeSpan.FromMinutes(10);
    static readonly TimeSpan SendWindow = TimeSpan.FromHours(6);   // a late wake-up still sends; the next morning does not
    static readonly SemaphoreSlim gate = new(1, 1);
    static State? cached;

    public sealed class State
    {
        public string? Date { get; set; }          // report date of the last scheduled/manual send attempt
        public int Attempts { get; set; }
        public bool Ok { get; set; }
        public DateTime? At { get; set; }
        public string? Message { get; set; }
        public int Recipients { get; set; }
        public string? Kind { get; set; }          // SCHEDULED | MANUAL
    }

    public sealed record Recipients(List<(User U, string Email)> To, List<(User U, string Email)> Cc, List<string> MissingEmail);

    public static async Task<State?> GetState(AppDb db)
    {
        var row = await db.Settings.AsNoTracking().FirstOrDefaultAsync(x => x.Key == StateKey);
        if (row == null) return null;
        try { return JsonSerializer.Deserialize<State>(row.Value, Json.Opts); } catch { return null; }
    }

    static async Task SaveState(AppDb db, State s)
    {
        var json = JsonSerializer.Serialize(s, Json.Opts);
        var row = await db.Settings.FirstOrDefaultAsync(x => x.Key == StateKey);
        if (row == null) db.Settings.Add(new Setting { Key = StateKey, Value = json, UpdatedAt = DateTime.UtcNow });
        else { row.Value = json; row.UpdatedAt = DateTime.UtcNow; }
        await db.SaveChangesAsync();
        cached = s;
    }

    public static async Task<Recipients> ResolveRecipients(AppDb db, PortalSettings s)
    {
        var ids = s.EmailReportToIds.Concat(s.EmailReportCcIds).Distinct().ToList();
        var users = await db.Users.AsNoTracking().Where(u => ids.Contains(u.Id) && u.Status == "ACTIVE").ToListAsync();
        var missing = new List<string>();
        List<(User, string)> Pick(IEnumerable<int> list, HashSet<int> skip)
        {
            var o = new List<(User, string)>();
            foreach (var id in list)
            {
                if (skip.Contains(id)) continue;
                var u = users.FirstOrDefault(x => x.Id == id);
                if (u == null) continue;
                if (!Mailer.Deliverable(u.Email)) { if (!missing.Contains(u.Name)) missing.Add(u.Name); continue; }
                skip.Add(id); o.Add((u, u.Email.Trim()));
            }
            return o;
        }
        var seen = new HashSet<int>();
        var to = Pick(s.EmailReportToIds, seen);
        var cc = Pick(s.EmailReportCcIds, seen);
        if (to.Count == 0 && cc.Count > 0) { to = cc; cc = new(); }
        return new Recipients(to, cc, missing);
    }

    static bool WorkingDay(PortalSettings s, HashSet<string> holidays, DateTime now) =>
        !s.WeekendDays.Contains((int)now.DayOfWeek) && !holidays.Contains(D.Ymd(DateOnly.FromDateTime(now)));

    /// <summary>Called every 30 s by the scheduler and by /api/cron/daily-report. Sends today's report once when it is due.</summary>
    public static async Task<string> RunIfDue(AppDb db, ILogger? log = null)
    {
        var s = await Cfg.Get(db);
        if (!s.EmailReportEnabled) return "disabled";
        if (await Mailer.NotConfiguredReason(db) != null) return "not-configured";
        if (!TimeSpan.TryParseExact(s.EmailReportTime, @"hh\:mm", CultureInfo.InvariantCulture, out var at)) return "invalid-time";
        var now = D.NowTz(); var today = D.TodayStr();
        if (now.TimeOfDay < at) return "not-yet";
        if (now.TimeOfDay > at + SendWindow) return "window-passed";
        // cheap in-memory check first so the 30-second timer does not query the database
        if (cached?.Date == today && (cached.Ok || cached.Attempts >= MaxAttemptsPerDay || (cached.At is { } t0 && DateTime.UtcNow - t0 < RetryAfter))) return cached.Ok ? "already-sent" : "waiting-retry";
        if (!WorkingDay(s, await Cfg.Holidays(db), now)) return "holiday";

        await gate.WaitAsync();
        try
        {
            var st = await GetState(db) ?? new State();
            cached = st;
            if (st.Date == today && st.Ok) return "already-sent";
            if (st.Date == today && (st.Attempts >= MaxAttemptsPerDay || (st.At is { } t1 && DateTime.UtcNow - t1 < RetryAfter))) return "waiting-retry";
            var attempts = st.Date == today ? st.Attempts + 1 : 1;
            try
            {
                var n = await Send(db, today, "SCHEDULED", null);
                await SaveState(db, new State { Date = today, Attempts = attempts, Ok = true, At = DateTime.UtcNow, Recipients = n, Kind = "SCHEDULED", Message = $"Sent to {n} recipient(s)" });
                log?.LogInformation("[email-report] {Date} sent to {Count} recipient(s)", today, n);
                return "sent";
            }
            catch (Exception e)
            {
                db.ChangeTracker.Clear();
                await SaveState(db, new State { Date = today, Attempts = attempts, Ok = false, At = DateTime.UtcNow, Kind = "SCHEDULED", Message = e.Message });
                log?.LogError(e, "[email-report] sending failed (attempt {Attempt})", attempts);
                return "failed";
            }
        }
        finally { gate.Release(); }
    }

    /// <summary>"Send today's report now" from Settings: goes to the configured recipients and counts as today's report.</summary>
    public static async Task<int> SendNow(AppDb db, HttpContext ctx, User actor)
    {
        await gate.WaitAsync();
        try
        {
            var today = D.TodayStr();
            try
            {
                var n = await Send(db, today, "MANUAL", actor, ctx);
                await SaveState(db, new State { Date = today, Attempts = 1, Ok = true, At = DateTime.UtcNow, Recipients = n, Kind = "MANUAL", Message = $"Sent to {n} recipient(s) by {actor.Name}" });
                return n;
            }
            catch (Exception e)
            {
                db.ChangeTracker.Clear();
                var prev = await GetState(db);
                if (prev?.Date != today || prev.Ok == false)
                    await SaveState(db, new State { Date = today, Attempts = (prev?.Date == today ? prev.Attempts : 0), Ok = false, At = DateTime.UtcNow, Kind = "MANUAL", Message = e.Message });
                throw ApiException.Bad($"E-mail could not be sent: {e.Message}");
            }
        }
        finally { gate.Release(); }
    }

    /// <summary>Test: today's report to one address only, subject marked [TEST]. Does not count as today's report.</summary>
    public static async Task SendTest(AppDb db, HttpContext ctx, User actor, string address)
    {
        if (!Mailer.Deliverable(address)) throw ApiException.Bad("Enter a valid e-mail address");
        var today = D.TodayStr();
        try
        {
            var (subject, html, pdf, file) = await Build(db, today);
            await Mailer.Send(db, new() { new(address.Trim()) }, new(), "[TEST] " + subject, html, new() { new(file, pdf, "application/pdf") });
        }
        catch (Exception e) when (e is not ApiException) { throw ApiException.Bad($"E-mail could not be sent: {e.Message}"); }
        await Audit.Write(db, ctx, "REPORT", entityRef: $"DAILY:{today}", action: "EMAIL_TEST", newValue: new { to = address.Trim() });
    }

    static async Task<int> Send(AppDb db, string date, string kind, User? actor, HttpContext? ctx = null)
    {
        var s = await Cfg.Get(db);
        var r = await ResolveRecipients(db, s);
        if (r.To.Count == 0) throw new InvalidOperationException("No recipient with a valid e-mail address. Choose recipients in Settings → Email report and check their e-mail addresses in User Management.");
        var (subject, html, pdf, file) = await Build(db, date);
        await Mailer.Send(db, r.To.Select(x => new MailAddressee(x.Email, x.U.Name)).ToList(), r.Cc.Select(x => new MailAddressee(x.Email, x.U.Name)).ToList(),
            subject, html, new() { new(file, pdf, "application/pdf") });
        await Audit.Write(db, ctx, "REPORT", entityRef: $"DAILY:{date}", action: kind == "MANUAL" ? "EMAIL_SENT_MANUAL" : "EMAIL_SENT",
            newValue: new { to = r.To.Select(x => x.Email), cc = r.Cc.Select(x => x.Email) }, actor: actor);
        return r.To.Count + r.Cc.Count;
    }

    static async Task<(string Subject, string Html, byte[] Pdf, string FileName)> Build(AppDb db, string date)
    {
        var s = await Cfg.Get(db);
        var rep = await ReportService.Daily(db, date);
        var pdf = (await ReportEndpoints.DailyPdf(db, rep, "the scheduled report e-mail")).Bytes();
        var subject = $"Daily Task Report – {rep["prettyDate"]} – {s.CompanyShortName}";
        return (subject, Html(rep, s, date), pdf, $"Daily_Task_Report_{date}.pdf");
    }

    // ------------------------------------------------------------------ HTML body ------------------------------------------------------------------
    static string E(object? v) => WebUtility.HtmlEncode(Convert.ToString(v, CultureInfo.InvariantCulture) ?? "");
    static int I(object? v) => v == null ? 0 : Convert.ToInt32(v, CultureInfo.InvariantCulture);
    static double Dbl(object? v) => v == null ? 0 : Convert.ToDouble(v, CultureInfo.InvariantCulture);
    static List<Obj> L(object? o) => o as List<Obj> ?? new();
    static string H(object? v) => Dbl(v).ToString("0.0", CultureInfo.InvariantCulture);

    static string Html(Obj rep, PortalSettings s, string date)
    {
        var m = (Obj)rep["summary"]!;
        var sb = new StringBuilder();
        const string font = "font-family:Segoe UI,Arial,sans-serif;";
        const string th = "padding:8px;border:1px solid #E2E8F0;background:#F1F5F9;text-align:left;font-size:12px;color:#334155;";
        const string td = "padding:8px;border:1px solid #E2E8F0;font-size:12px;color:#1E293B;vertical-align:top;";
        sb.Append("<!DOCTYPE html><html><head><meta charset=\"utf-8\"><meta name=\"viewport\" content=\"width=device-width\"></head><body style=\"margin:0;padding:12px;background:#fff\">");
        sb.Append($"<div style=\"{font}max-width:900px;margin:0 auto;color:#1E293B\">");
        sb.Append($"<div style=\"background:#4338CA;color:#fff;padding:18px 22px;border-radius:10px 10px 0 0\"><div style=\"font-size:12px;opacity:.85\">{E(s.CompanyName)}</div>");
        sb.Append($"<div style=\"font-size:20px;font-weight:600;margin-top:4px\">Daily Task Report – {E(rep["prettyDate"])}</div></div>");
        sb.Append("<div style=\"border:1px solid #E2E8F0;border-top:0;padding:18px 22px;border-radius:0 0 10px 10px\">");

        // KPI grid
        var kpis = new (string Label, object? Value, string Color)[]
        {
            ("Active employees", m["totalActiveEmployees"], "#1E293B"), ("Employees reported", $"{m["employeesReported"]}/{m["totalActiveEmployees"]}", "#1E293B"),
            ("Updates submitted", m["updatesSubmitted"], "#1E293B"), ("Tasks assigned today", m["totalTasksAssigned"], "#1E293B"),
            ("Completed today", m["completedToday"], "#059669"), ("In progress", m["inProgress"], "#2563EB"),
            ("Pending", m["pending"], "#D97706"), ("Overdue", m["overdue"], "#DC2626"),
            ("Under review", m["underReview"], "#0891B2"), ("Testing pending", m["testingPending"], "#7C3AED"), ("Hosting pending", m["hostingPending"], "#C026D3"), ("On hold", m["onHold"], "#1E293B"),
            ("Hours logged", H(m["totalHours"]), "#1E293B"), ("Overall completion", $"{m["overallCompletionPct"]}%", "#1E293B"),
        };
        sb.Append("<table style=\"width:100%;border-collapse:separate;border-spacing:6px\" cellpadding=\"0\" cellspacing=\"0\">");
        for (var i = 0; i < kpis.Length; i += 4)
        {
            sb.Append("<tr>");
            foreach (var k in kpis.Skip(i).Take(4))
                sb.Append($"<td style=\"width:25%;background:#F8FAFC;border:1px solid #E2E8F0;border-radius:8px;padding:10px\"><div style=\"font-size:11px;color:#64748B\">{E(k.Label)}</div><div style=\"font-size:18px;font-weight:600;color:{k.Color}\">{E(k.Value)}</div></td>");
            sb.Append("</tr>");
        }
        sb.Append("</table>");

        // employee-wise
        var emps = L(rep["employees"]).Where(e => I(e["totalAssigned"]) > 0 || I(e["testingPending"]) > 0 || I(e["hostingPending"]) > 0 || Dbl(e["hours"]) > 0 || L(e["workSummary"]).Count > 0).ToList();
        sb.Append("<h3 style=\"font-size:15px;margin:20px 0 8px\">Employee-wise report</h3>");
        if (emps.Count == 0) sb.Append("<p style=\"font-size:13px;color:#64748B\">No task activity recorded today.</p>");
        else
        {
            sb.Append($"<table style=\"width:100%;border-collapse:collapse\"><tr><th style=\"{th}\">Employee</th><th style=\"{th}\">Assigned</th><th style=\"{th}\">Done today</th><th style=\"{th}\">In progress</th><th style=\"{th}\">Under review</th><th style=\"{th}\">Testing pending</th><th style=\"{th}\">Hosting pending</th><th style=\"{th}\">Pending</th><th style=\"{th}\">Overdue</th><th style=\"{th}\">Hours</th><th style=\"{th}\">Today's work</th></tr>");
            foreach (var e in emps)
            {
                var work = L(e["workSummary"]);
                var w = work.Count > 0 ? string.Join("<br>", work.Select(x => $"• <b>{E(x["taskCode"])}</b>: {E(x["summary"])} ({E(x["progress"])}%)")) : I(e["totalAssigned"]) > 0 ? "<span style=\"color:#DC2626\">No update submitted</span>" : "—";
                var blockers = L(e["blockers"]).Select(b => $"<div style=\"color:#B45309\">Blocker – {E(b["taskCode"])}: {E(b["blocker"])}</div>");
                var od = I(e["overdue"]);
                sb.Append($"<tr><td style=\"{td}font-weight:600\">{E(e["name"])}</td><td style=\"{td}text-align:center\">{I(e["totalAssigned"])}</td><td style=\"{td}text-align:center\">{I(e["completedToday"])}</td>");
                sb.Append($"<td style=\"{td}text-align:center\">{I(e["inProgress"])}</td><td style=\"{td}text-align:center\">{I(e["underReview"])}</td><td style=\"{td}text-align:center\">{I(e["testingPending"])}</td><td style=\"{td}text-align:center\">{I(e["hostingPending"])}</td><td style=\"{td}text-align:center\">{I(e["pending"]) + I(e["onHold"])}</td>");
                sb.Append($"<td style=\"{td}text-align:center;{(od > 0 ? "color:#DC2626;font-weight:600" : "")}\">{od}</td><td style=\"{td}text-align:center\">{H(e["hours"])}</td><td style=\"{td}\">{w}{string.Concat(blockers)}</td></tr>");
            }
            sb.Append("</table>");
        }

        // overdue tasks
        var delayed = L(rep["delayed"]);
        if (delayed.Count > 0)
        {
            sb.Append($"<h3 style=\"font-size:15px;margin:20px 0 8px;color:#DC2626\">Overdue tasks ({delayed.Count})</h3>");
            sb.Append($"<table style=\"width:100%;border-collapse:collapse\"><tr><th style=\"{th}\">Task ID</th><th style=\"{th}\">Task</th><th style=\"{th}\">Employee</th><th style=\"{th}\">Deadline</th><th style=\"{th}\">Delay</th><th style=\"{th}\">Progress</th></tr>");
            foreach (var t in delayed.Take(40))
                sb.Append($"<tr><td style=\"{td}font-weight:600\">{E(t["code"])}</td><td style=\"{td}\">{E(t["title"])}</td><td style=\"{td}\">{E(t["employees"])}</td><td style=\"{td}\">{E(D.Short(Convert.ToString(t["deadline"])))}</td><td style=\"{td}color:#DC2626\">{I(t["delayDays"])} day(s)</td><td style=\"{td}text-align:center\">{I(t["progress"])}%</td></tr>");
            sb.Append("</table>");
            if (delayed.Count > 40) sb.Append($"<p style=\"font-size:12px;color:#64748B\">…and {delayed.Count - 40} more – see the attached PDF.</p>");
        }

        // tomorrow
        var tomorrow = L(rep["tomorrow"]);
        if (tomorrow.Count > 0)
        {
            sb.Append("<h3 style=\"font-size:15px;margin:20px 0 8px\">Tomorrow's planned activities</h3><ul style=\"font-size:12px;padding-left:18px;margin:0\">");
            foreach (var t in tomorrow.Take(40)) sb.Append($"<li><b>{E(t["employee"])}</b> – {E(t["taskCode"])}: {E(t["plan"])}</li>");
            sb.Append("</ul>");
        }

        sb.Append("<p style=\"font-size:12px;color:#475569;margin-top:20px\">The complete report (management summary, employee-wise and task-wise details, pending tasks and reasons) is attached as a PDF.</p>");
        if (AppConfig.PublicUrl != "")
            sb.Append($"<p style=\"margin:14px 0\"><a href=\"{E(AppConfig.PublicUrl)}/reports/daily?date={E(date)}\" style=\"background:#4338CA;color:#fff;text-decoration:none;padding:9px 16px;border-radius:6px;font-size:13px\">Open in the portal</a></p>");
        sb.Append($"<p style=\"font-size:11px;color:#94A3B8;margin-top:18px\">Sent automatically by the {E(s.CompanyShortName)} Task &amp; Productivity Portal. Confidential – internal use only.</p>");
        sb.Append("</div></div></body></html>");
        return sb.ToString();
    }
}
