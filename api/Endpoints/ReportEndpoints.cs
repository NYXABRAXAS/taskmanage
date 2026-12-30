using System.Globalization;
using System.Text.RegularExpressions;

namespace ProHorizon.TaskPortal.Endpoints;

public static class ReportEndpoints
{
    static string Pct(object? v) => v == null ? "—" : $"{Math.Round(Convert.ToDouble(v), MidpointRounding.AwayFromZero)}%";
    static string Hrs(object? v) => v == null ? "—" : Convert.ToDouble(v).ToString("0.0", CultureInfo.InvariantCulture);
    static string FD(object? s) => s == null ? "" : D.Short(s is DateOnly d ? D.Ymd(d) : s.ToString());
    static int I(object? v) => v == null ? 0 : Convert.ToInt32(v);
    static double Dbl(object? v) => v == null ? 0 : Convert.ToDouble(v);
    /// <summary>Daily Task Report PDF (used by the export button and the scheduled report e-mail).</summary>
    public static async Task<Pdf> DailyPdf(AppDb db, Obj rep, string generatedBy)
    {
        var pdf = await Pdf.For(db, "Daily Task Report", $"Report date: {rep["prettyDate"]}");
        var m = (Obj)rep["summary"]!;
        pdf.Section("Management Summary");
        pdf.Kpis(new List<Kpi>
        {
            new("Active Employees", m["totalActiveEmployees"]), new("Tasks Assigned Today", m["totalTasksAssigned"]), new("Completed Today", m["completedToday"], "#059669"),
            new("In Progress", m["inProgress"], "#2563EB"), new("Pending", m["pending"], "#D97706"), new("Overdue", m["overdue"], "#DC2626"),
            new("Under Review", m["underReview"]), new("Testing Pending", m["testingPending"], "#7C3AED"), new("Hosting Pending", m["hostingPending"], "#C026D3"), new("On Hold", m["onHold"]), new("Total Working Hours", Hrs(m["totalHours"])),
            new("Overall Completion", $"{m["overallCompletionPct"]}%"), new("Employees Reported", $"{m["employeesReported"]}/{m["totalActiveEmployees"]}"), new("Updates Submitted", m["updatesSubmitted"]),
        });
        pdf.Section("Employee-wise Report");
        pdf.Table(new List<PCol>
        {
            new("Employee", e => e["name"], 1.4, Bold: true), new("Assigned", e => e["totalAssigned"], 0.68, "center"), new("Done Today", e => e["completedToday"], 0.68, "center"),
            new("In Prog.", e => e["inProgress"], 0.62, "center"), new("Review", e => e["underReview"], 0.62, "center"), new("Testing", e => e["testingPending"], 0.62, "center"), new("Hosting", e => e["hostingPending"], 0.62, "center"), new("Pending", e => I(e["pending"]) + I(e["onHold"]), 0.62, "center"),
            new("Overdue", e => e["overdue"], 0.62, "center", Color: e => Red(e, "overdue")), new("Hours", e => Hrs(e["hours"]), 0.45, "center"),
            new("Daily Work Summary", e => L(e["workSummary"]).Count > 0 ? string.Join("\n", L(e["workSummary"]).Select(w => $"• {w["taskCode"]}: {w["summary"]} ({w["progress"]}%)")) : I(e["totalAssigned"]) > 0 ? "No update submitted" : "—", 2.6),
            new("Blockers / Next Day", e => string.Join("\n", L(e["blockers"]).Select(b => $"Blocker – {b["taskCode"]}: {b["blocker"]}").Concat(L(e["nextDay"]).Select(n => $"Next – {n["plan"]}"))), 1.8),
        }, L(rep["employees"]).Where(e => I(e["totalAssigned"]) > 0 || I(e["testingPending"]) > 0 || I(e["hostingPending"]) > 0 || Dbl(e["hours"]) > 0 || L(e["workSummary"]).Count > 0).ToList());
        pdf.Section("Task-wise Report");
        pdf.Table(new List<PCol>
        {
            new("Task ID", t => t["code"], 0.8, Bold: true), new("Employee", t => t["employees"], 1.2), new("Task Description", t => t["title"], 2.2), new("Status", t => t["status"], 0.9),
            new("Planned End", t => FD(t["plannedEndDate"]), 0.75), new("Completed On", t => FD(t["actualCompletionDate"]), 0.75), new("Today's Progress", t => t["todayProgress"], 2.2),
            new("%", t => $"{t["progress"]}%", 0.4, "center"), new("Hrs", t => Hrs(t["hoursToday"]), 0.4, "center"),
            new("Delay", t => I(t["delayDays"]) > 0 ? $"{t["delayDays"]}d" : "", 0.45, "center", Color: t => Red(t, "delayDays")), new("Remarks", t => t["remarks"], 1.6),
        }, L(rep["tasks"]));
        if (L(rep["testingPending"]).Count > 0)
        {
            pdf.Section("Testing Pending");
            pdf.Table(new List<PCol> { new("Task ID", t => t["code"], 0.8, Bold: true), new("Task", t => t["title"], 3.4), new("Tester", t => t["tester"], 1.4), new("Developer", t => t["employees"], 1.4), new("Deadline", t => FD(t["deadline"]), 0.8) }, L(rep["testingPending"]));
        }
        if (L(rep["hostingPending"]).Count > 0)
        {
            pdf.Section("Hosting Pending");
            pdf.Table(new List<PCol> { new("Task ID", t => t["code"], 0.8, Bold: true), new("Task", t => t["title"], 3.4), new("Tester", t => t["tester"] ?? "—", 1.4), new("Developer", t => t["employees"], 1.4), new("Deadline", t => FD(t["deadline"]), 0.8) }, L(rep["hostingPending"]));
        }
        if (L(rep["pending"]).Count > 0)
        {
            pdf.Section("Pending Tasks & Reasons");
            pdf.Table(new List<PCol> { new("Task ID", t => t["code"], 0.8, Bold: true), new("Task", t => t["title"], 2.6), new("Employee", t => t["employees"], 1.3), new("Status", t => t["status"], 1.1), new("Deadline", t => FD(t["deadline"]), 0.8), new("Reason", t => t["reason"], 3) }, L(rep["pending"]));
        }
        if (L(rep["tomorrow"]).Count > 0)
        {
            pdf.Section("Tomorrow's Planned Activities");
            pdf.Table(new List<PCol> { new("Employee", t => t["employee"], 1.3, Bold: true), new("Task", t => t["taskCode"], 0.8), new("Planned Activity", t => t["plan"], 6) }, L(rep["tomorrow"]));
        }
        pdf.Para($"Report generated by {generatedBy}. Figures are derived from daily activity records (progress updates, time entries and status history) for {rep["prettyDate"]}.", 7.5, color: "#64748B");
        return pdf;
    }

    static List<Obj> L(object? o) => o as List<Obj> ?? new();
    static string Red(Obj r, string k) => I(r[k]) > 0 ? "#DC2626" : "#1E293B";

    static (string From, string To) PeriodFrom(HttpRequest r)
    {
        var type = r.Q("type"); var month = r.Q("month") ?? "";
        if (type == "week") return D.WeekBounds(D.IsDate(r.Q("date")) ? r.Q("date")! : D.TodayStr());
        if (type == "month" || Regex.IsMatch(month, @"^\d{4}-\d{2}$")) return D.MonthBounds(Regex.IsMatch(month, @"^\d{4}-\d{2}$") ? month : D.TodayStr()[..7]);
        if (D.IsDate(r.Q("from")) && D.IsDate(r.Q("to")))
        {
            if (string.CompareOrdinal(r.Q("from"), r.Q("to")) > 0) throw ApiException.Bad("From date must be before To date");
            return (r.Q("from")!, r.Q("to")!);
        }
        return D.Preset(r.Q("preset") ?? "month");
    }
    static ReportService.Filter Flt(HttpRequest r) => new(int.TryParse(r.Q("departmentId"), out var d) ? d : null, int.TryParse(r.Q("projectId"), out var p) ? p : null);

    public static void Map(RouteGroupBuilder api)
    {
        // ======================================================= DASHBOARD =======================================================
        api.MapGet("/dashboard", async (HttpContext ctx, AppDb db) =>
        {
            var me = ctx.U(); var r = ctx.Request;
            var (from, to) = D.Preset(r.Q("preset") ?? "month", r.Q("from"), r.Q("to"));
            var today = D.TodayStr();
            var personal = r.Q("scope") == "me" || !Perms.SeesAll(me);
            var baseF = new Dictionary<string, string?> { ["departmentId"] = r.Q("departmentId"), ["projectId"] = r.Q("projectId") };
            if (personal) baseF["assigneeId"] = me.Id.ToString();
            var all = await TaskQuery.Run(db, me, baseF);

            string? S(Obj t, string k) => t[k] switch { DateOnly d => D.Ymd(d), string s => s, _ => null };
            string? Created(Obj t) => S(t, "startDate") ?? D.Ymd(D.DayOf((DateTime)t["createdAt"]!));
            string Cat(Obj t) => (string)t["statusCategory"]!;
            bool Handed(Obj t) => Cat(t) is "REVIEW" or "TESTING" or "HOSTING";   // with the reviewer or tester, or waiting for hosting: no longer the developer's open work
            bool In(string? s, string a, string b) => s != null && string.CompareOrdinal(s, a) >= 0 && string.CompareOrdinal(s, b) <= 0;
            var inPeriod = all.Where(t =>
            {
                var s = Created(t);
                if (Cat(t) == "DONE") return In(S(t, "actualCompletionDate"), from, to) || In(s, from, to);
                if (Cat(t) == "CLOSED") return In(s, from, to);
                return s == null || string.CompareOrdinal(s, to) <= 0;
            }).ToList();
            var completed = inPeriod.Where(t => Cat(t) == "DONE" && In(S(t, "actualCompletionDate"), from, to)).ToList();
            var open = inPeriod.Where(t => Statuses.IsOpen(Cat(t))).ToList();
            var onTime = completed.Count(t => I(t["delayDays"]) == 0);
            var estC = completed.Sum(t => Dbl(t["estimatedHours"])); var actC = completed.Sum(t => Dbl(t["actualHours"]));
            var assignedToday = all.Count(t => (t["sourceSheet"] != null ? S(t, "startDate") : D.Ymd(D.DayOf((DateTime)t["createdAt"]!))) == today);
            var overdueCount = open.Count(t => t["isOverdue"] is true);
            var cards = new Obj
            {
                ["totalTasks"] = inPeriod.Count, ["assignedToday"] = assignedToday, ["completed"] = completed.Count,
                ["inProgress"] = open.Count(t => Cat(t) == "ACTIVE"),
                ["pending"] = open.Count(t => (Cat(t) == "WAITING" && (string)t["status"]! != "ON_HOLD") || Cat(t) == "OPEN"),
                ["overdue"] = overdueCount, ["onHold"] = open.Count(t => (string)t["status"]! == "ON_HOLD"), ["awaitingReview"] = open.Count(t => Cat(t) == "REVIEW"),
                ["testingPending"] = open.Count(t => Cat(t) == "TESTING" && (!personal || t["testerId"] is int tid && tid == me.Id)),
                ["hostingPending"] = open.Count(t => Cat(t) == "HOSTING" && (!personal || (string?)t["hostingFromCategory"] != "TESTING" || t["testerId"] is int hid && hid == me.Id)),
                ["completionPct"] = completed.Count + open.Count > 0 ? Num.R2(completed.Count * 100.0 / (completed.Count + open.Count)) : 0,
                ["onTimeRate"] = completed.Count > 0 ? Num.R2(onTime * 100.0 / completed.Count) : null,
                ["effortVariancePct"] = estC != 0 ? Num.R2((actC - estC) / estC * 100) : null,
            };

            var period = await ReportService.Period(db, from, to, new ReportService.Filter(
                int.TryParse(r.Q("departmentId"), out var dep) ? dep : null, int.TryParse(r.Q("projectId"), out var prj) ? prj : null, personal ? me.Id : null));
            var first = D.Parse(today[..8] + "01")!.Value;
            var monthly = Enumerable.Range(0, 6).Select(i => D.Ymd(first.AddMonths(i - 5))[..7]).Select(m =>
            {
                var b = D.MonthBounds(m);
                var comp = all.Where(t => Cat(t) == "DONE" && In(S(t, "actualCompletionDate"), b.From, b.To)).ToList();
                return new Obj { ["month"] = m, ["completed"] = comp.Count, ["assigned"] = all.Count(t => In(Created(t), b.From, b.To)), ["onTime"] = comp.Count(t => I(t["delayDays"]) == 0) };
            }).ToList();

            var statusDist = inPeriod.GroupBy(t => (string)t["statusLabel"]!).Select(g => new Obj { ["name"] = g.Key, ["value"] = g.Count(), ["color"] = g.First()["statusColor"], ["key"] = g.First()["status"] }).ToList();
            var overdueList = open.Where(t => t["isOverdue"] is true).ToList();
            var buckets = new (string Name, int Min, int Max)[] { ("1-3 days", 1, 3), ("4-7 days", 4, 7), ("8-14 days", 8, 14), ("15+ days", 15, int.MaxValue) };
            var overdueBuckets = buckets.Select(b => new Obj { ["name"] = b.Name, ["value"] = overdueList.Count(t => I(t["delayDays"]) >= b.Min && I(t["delayDays"]) <= b.Max) }).ToList();
            var overdueByEmp = overdueList.GroupBy(t => (t["assignee"] as Obj)?["name"] as string ?? t["legacyAssigneeName"] as string ?? "Unassigned")
                .Select(g => new Obj { ["name"] = g.Key, ["value"] = g.Count() }).OrderByDescending(o => (int)o["value"]!).ToList();
            var depts = inPeriod.GroupBy(t => (t["department"] as Obj)?["name"] as string ?? "Unassigned").Select(g => new Obj
            {
                ["name"] = g.Key, ["open"] = g.Count(t => Statuses.IsOpen(Cat(t))), ["completed"] = g.Count(t => Cat(t) == "DONE"), ["total"] = g.Count(),
                ["id"] = (g.First()["department"] as Obj)?["id"],
            }).ToList();

            var workload = new Dictionary<int, Obj>();
            foreach (var t in all.Where(t => Statuses.IsOpen(Cat(t)) && !Handed(t)))
            {
                var ppl = new List<(int Id, string Name)>();
                if (t["assignee"] is Obj a) ppl.Add(((int)a["id"]!, (string)a["name"]!));
                if (t["members"] is System.Collections.IEnumerable ms) foreach (var m in ms) { var tp = m.GetType(); ppl.Add(((int)tp.GetProperty("id")!.GetValue(m)!, (string)tp.GetProperty("name")!.GetValue(m)!)); }
                foreach (var p in ppl)
                {
                    if (!workload.TryGetValue(p.Id, out var w)) workload[p.Id] = w = new Obj { ["userId"] = p.Id, ["name"] = p.Name, ["open"] = 0, ["overdue"] = 0, ["remainingHours"] = 0.0, ["critical"] = 0 };
                    w["open"] = (int)w["open"]! + 1;
                    if (t["isOverdue"] is true) w["overdue"] = (int)w["overdue"]! + 1;
                    if ((string)t["priority"]! is "CRITICAL" or "HIGH") w["critical"] = (int)w["critical"]! + 1;
                    w["remainingHours"] = (double)w["remainingHours"]! + Math.Max(0, Dbl(t["estimatedHours"]) - Dbl(t["actualHours"])) / ppl.Count;
                }
            }
            var recentQ = db.TaskUpdates.AsNoTracking().Where(u => u.Task!.DeletedAt == null);
            if (personal) recentQ = recentQ.Where(u => u.UserId == me.Id);
            var recent = await recentQ.OrderByDescending(u => u.CreatedAt).Take(8)
                .Select(u => new { u.Id, user = u.User!.Name, task = new { id = u.Task!.Id, code = u.Task.Code, title = u.Task.Title }, u.Summary, u.Progress, hours = (double)u.HoursSpent, date = u.UpdateDate, u.CreatedAt }).ToListAsync();
            var soon = D.AddDays(today, 3);
            var dueSoon = open.Where(t => !Handed(t) && S(t, "deadline") is { } dl && string.CompareOrdinal(dl, today) >= 0 && string.CompareOrdinal(dl, soon) <= 0)
                .OrderBy(t => S(t, "deadline"), StringComparer.Ordinal).Take(8)
                .Select(t => new { id = t["id"], code = t["code"], title = t["title"], deadline = t["deadline"], assignee = (t["assignee"] as Obj)?["name"], priority = t["priority"], statusLabel = t["statusLabel"], statusColor = t["statusColor"] }).ToList();

            return HttpExt.Ok(new Obj
            {
                ["from"] = from, ["to"] = to, ["personal"] = personal, ["cards"] = cards,
                ["charts"] = new Obj
                {
                    ["daily"] = period["trend"], ["monthly"] = monthly,
                    ["employees"] = L(period["employees"]).Where(e => I(e["activeInPeriod"]) > 0 || I(e["completed"]) > 0).Select(e => new Obj
                    {
                        ["userId"] = e["userId"], ["name"] = e["name"], ["completed"] = e["completed"], ["onTimeRate"] = e["onTimeRate"], ["completionRate"] = e["completionRate"],
                        ["hoursLogged"] = e["hoursLogged"], ["estimatedHours"] = e["estimatedHours"], ["actualHours"] = e["actualHours"], ["overdue"] = e["overdue"],
                    }).ToList(),
                    ["status"] = statusDist,
                    ["pendingVsCompleted"] = new[] { new Obj { ["name"] = "Completed", ["value"] = completed.Count, ["key"] = "completed" }, new Obj { ["name"] = "Pending / Open", ["value"] = open.Count(t => !Handed(t)), ["key"] = "active" }, new Obj { ["name"] = "Under review", ["value"] = open.Count(t => Cat(t) == "REVIEW"), ["key"] = "review" }, new Obj { ["name"] = "Testing pending", ["value"] = cards["testingPending"], ["key"] = "testing" }, new Obj { ["name"] = "Hosting pending", ["value"] = cards["hostingPending"], ["key"] = "hosting" }, new Obj { ["name"] = "Overdue", ["value"] = overdueCount, ["key"] = "overdue" } },
                    ["overdueBuckets"] = overdueBuckets, ["overdueByEmployee"] = overdueByEmp, ["departments"] = depts,
                    ["workload"] = workload.Values.Select(w => { w["remainingHours"] = Num.R2((double)w["remainingHours"]!); return w; }).OrderByDescending(w => (int)w["open"]!).ToList(),
                },
                ["recentUpdates"] = recent, ["dueSoon"] = dueSoon,
            });
        });

        api.MapGet("/dashboard/team", async (HttpContext ctx, AppDb db) =>
        {
            var me = ctx.U();
            var users = await db.Users.AsNoTracking().Include(u => u.Department).Include(u => u.Manager).Where(u => u.Status == "ACTIVE").OrderBy(u => u.Name).ToListAsync();
            var tasks = await TaskQuery.Run(db, me, new Dictionary<string, string?> { ["statusCategory"] = "OPEN,ACTIVE,WAITING,REVIEW,TESTING,HOSTING" });
            var today = D.Today();
            var ht = await db.TimeEntries.Where(e => e.EntryDate == today && e.Approval == "APPROVED").GroupBy(e => e.UserId).Select(g => new { g.Key, M = g.Sum(x => x.Minutes) }).ToDictionaryAsync(x => x.Key, x => x.M / 60.0);
            var ut = await db.TaskUpdates.Where(u => u.UpdateDate == today).GroupBy(u => u.UserId).Select(g => new { g.Key, C = g.Count() }).ToDictionaryAsync(x => x.Key, x => x.C);
            var timers = await db.ActiveTimers.AsNoTracking().Include(t => t.Task).ToDictionaryAsync(t => t.UserId);
            bool Mine(Obj t, int uid) =>
                (t["assignee"] as Obj)?["id"] is int a && a == uid ||
                (t["members"] is System.Collections.IEnumerable ms && ms.Cast<object>().Any(m => (int)m.GetType().GetProperty("id")!.GetValue(m)! == uid));
            return HttpExt.Ok(users.Where(u => Perms.IsManager(me) || u.Id == me.Id || u.ManagerId == me.Id).Select(u =>
            {
                var assigned = tasks.Where(t => Mine(t, u.Id)).ToList();
                var mine = assigned.Where(t => (string)t["statusCategory"]! is not ("REVIEW" or "TESTING" or "HOSTING")).ToList();
                var testing = tasks.Where(t => (string)t["statusCategory"]! == "TESTING" && t["testerId"] is int x && x == u.Id).ToList();
                var hosting = tasks.Where(t => (string)t["statusCategory"]! == "HOSTING" && ((string?)t["hostingFromCategory"] == "TESTING" ? t["testerId"] is int y && y == u.Id : Mine(t, u.Id))).ToList();
                timers.TryGetValue(u.Id, out var tm);
                return new Obj
                {
                    ["id"] = u.Id, ["name"] = u.Name, ["designation"] = u.Designation, ["department"] = u.Department?.Name, ["manager"] = u.Manager?.Name, ["role"] = u.Role, ["availability"] = u.Availability,
                    ["open"] = mine.Count, ["overdue"] = mine.Count(t => t["isOverdue"] is true), ["inProgress"] = mine.Count(t => (string)t["statusCategory"]! == "ACTIVE"),
                    ["review"] = assigned.Count(t => (string)t["statusCategory"]! == "REVIEW"), ["testing"] = testing.Count, ["hosting"] = hosting.Count, ["critical"] = mine.Count(t => (string)t["priority"]! is "CRITICAL" or "HIGH"),
                    ["remainingHours"] = Num.R2(mine.Sum(t => Math.Max(0, Dbl(t["estimatedHours"]) - Dbl(t["actualHours"])))),
                    ["hoursToday"] = Num.R2(ht.GetValueOrDefault(u.Id)), ["updatesToday"] = ut.GetValueOrDefault(u.Id),
                    ["timer"] = tm == null ? null : new { state = tm.State, task = new { code = tm.Task!.Code, title = tm.Task.Title } },
                    ["tasks"] = testing.Concat(mine).Take(20).Select(t => new { id = t["id"], code = t["code"], title = t["title"], statusLabel = t["statusLabel"], statusColor = t["statusColor"], deadline = t["deadline"], isOverdue = t["isOverdue"], priority = t["priority"], progress = t["progress"] }).ToList(),
                };
            }));
        });

        // ======================================================= REPORTS =======================================================
        var r = api.MapGroup("/reports");

        r.MapGet("/daily", async (HttpContext ctx, AppDb db) =>
        {
            Perms.Require(ctx.U(), "REPORTS_ALL");
            var date = D.IsDate(ctx.Request.Q("date")) ? ctx.Request.Q("date") : D.TodayStr();
            return HttpExt.Ok(await ReportService.Daily(db, date, Flt(ctx.Request)));
        });
        r.MapGet("/daily/whatsapp", async (HttpContext ctx, AppDb db) =>
        {
            var me = ctx.U(); Perms.Require(me, "REPORTS_ALL");
            var date = D.IsDate(ctx.Request.Q("date")) ? ctx.Request.Q("date")! : D.TodayStr();
            var rep = await ReportService.Daily(db, date, Flt(ctx.Request));
            var text = await ReportService.WhatsAppText(db, rep, me.Name, ctx.Request.Q("includeZero") == "1");
            await Audit.Write(db, ctx, "REPORT", entityRef: $"DAILY:{date}", action: "WHATSAPP_GENERATED");
            return HttpExt.Ok(new { date, text, summary = rep["summary"] });
        });
        r.MapGet("/daily/export", async (HttpContext ctx, AppDb db) =>
        {
            var me = ctx.U(); Perms.Require(me, "REPORTS_ALL");
            var date = D.IsDate(ctx.Request.Q("date")) ? ctx.Request.Q("date")! : D.TodayStr();
            var rep = await ReportService.Daily(db, date, Flt(ctx.Request));
            var fmt = ctx.Request.Q("format") ?? "pdf";
            await Audit.Write(db, ctx, "REPORT", entityRef: $"DAILY:{date}", action: $"EXPORT_{fmt.ToUpperInvariant()}");
            if (fmt == "xlsx") return Xl.Send(await Xl.Daily(db, rep), $"Daily_Task_Report_{date}.xlsx");
            if (fmt == "csv")
                return Csv.Send(Csv.Build(new Csv.Col<Obj>[]
                {
                    new("Task ID", t => t["code"]), new("Employee Name", t => t["employees"]), new("Task Description", t => t["title"]), new("Status", t => t["status"]),
                    new("Planned End Date", t => t["plannedEndDate"]), new("Actual Completion Date", t => t["actualCompletionDate"]), new("Today's Progress", t => t["todayProgress"]),
                    new("Completion %", t => t["progress"]), new("Hours Spent Today", t => t["hoursToday"]), new("Delay (Days)", t => t["delayDays"]), new("Remarks", t => t["remarks"]),
                }, L(rep["tasks"])), $"Daily_Task_Report_{date}.csv");
            var pdf = await DailyPdf(db, rep, me.Name);
            return pdf.Send($"Daily_Task_Report_{date}.pdf");
        });

        r.MapGet("/period", async (HttpContext ctx, AppDb db) =>
        {
            Perms.Require(ctx.U(), "REPORTS_ALL");
            var (from, to) = PeriodFrom(ctx.Request);
            return HttpExt.Ok(await ReportService.Period(db, from, to, Flt(ctx.Request)));
        });
        r.MapGet("/period/export", async (HttpContext ctx, AppDb db) =>
        {
            Perms.Require(ctx.U(), "REPORTS_ALL");
            var q = ctx.Request;
            var (from, to) = PeriodFrom(q);
            var rep = await ReportService.Period(db, from, to, Flt(q));
            var kind = q.Q("type") == "week" ? "Weekly" : q.Q("type") == "month" || q.Q("month") != null ? "Monthly" : "Period";
            var title = $"{kind} Performance Report"; var fn = $"{kind}_Report_{from}_to_{to}";
            var fmt = q.Q("format") ?? "xlsx";
            await Audit.Write(db, ctx, "REPORT", entityRef: $"{kind.ToUpperInvariant()}:{from}:{to}", action: $"EXPORT_{fmt.ToUpperInvariant()}");
            if (fmt == "xlsx") return Xl.Send(await Xl.Period(db, rep, title), $"{fn}.xlsx");
            if (fmt == "csv")
                return Csv.Send(Csv.Build(new Csv.Col<Obj>[]
                {
                    new("Employee", e => e["name"]), new("Department", e => e["department"]), new("Assigned", e => e["assigned"]), new("Completed", e => e["completed"]), new("In Progress", e => e["inProgress"]), new("Under Review", e => e["underReview"]), new("Testing Pending", e => e["testingPending"]), new("Hosting Pending", e => e["hostingPending"]), new("Pending", e => e["pending"]),
                    new("Overdue", e => e["overdue"]), new("On-time %", e => e["onTimeRate"]), new("Completion Rate %", e => e["completionRate"]), new("Schedule Adherence %", e => e["scheduleAdherence"]),
                    new("Est Hours", e => e["estimatedHours"]), new("Actual Hours", e => e["actualHours"]), new("Effort Variance %", e => e["effortVariancePct"]), new("Hours Logged", e => e["hoursLogged"]),
                }, L(rep["employees"])), $"{fn}.csv");
            var pdf = await Pdf.For(db, title, $"{D.Short(from)} – {D.Short(to)}");
            var m = (Obj)rep["summary"]!;
            pdf.Section("Summary");
            pdf.Kpis(new List<Kpi>
            {
                new("Assigned", m["assigned"]), new("Completed", m["completed"], "#059669"), new("Pending (end)", m["pending"], "#D97706"), new("Overdue (end)", m["overdue"], "#DC2626"),
                new("On-time Completion", Pct(m["onTimeRate"])), new("Task Completion Rate", Pct(m["completionRate"])), new("Schedule Adherence", Pct(m["scheduleAdherence"])),
                new("Effort Variance", m["effortVariancePct"] == null ? "—" : $"{(Dbl(m["effortVariancePct"]) > 0 ? "+" : "")}{Math.Round(Dbl(m["effortVariancePct"]), MidpointRounding.AwayFromZero)}%"),
                new("Hours Logged", Hrs(m["hoursLogged"])), new("Avg Completion (days)", m["avgCompletionDays"] ?? "—"), new("Completed Late", m["delayedCompletions"]), new("Active Tasks", m["activeInPeriod"]),
                new("In Progress (end)", m["inProgress"]), new("Under Review (end)", m["underReview"]), new("Testing Pending (end)", m["testingPending"], "#7C3AED"), new("Hosting Pending (end)", m["hostingPending"], "#C026D3"),
            });
            pdf.Section("Employee Performance");
            pdf.Table(new List<PCol>
            {
                new("Employee", e => e["name"], 1.6, Bold: true), new("Assigned", e => e["assigned"], 1.15, "center"), new("Completed", e => e["completed"], 1.2, "center"), new("Review", e => e["underReview"], 0.9, "center"), new("Testing", e => e["testingPending"], 1, "center"), new("Hosting", e => e["hostingPending"], 1, "center"), new("Pending", e => e["pending"], 1, "center"),
                new("Overdue", e => e["overdue"], 1, "center"), new("Cancelled", e => e["cancelled"], 1.2, "center"), new("On-time %", e => Pct(e["onTimeRate"]), 1, "center"),
                new("Completion Rate", e => Pct(e["completionRate"]), 1.25, "center"), new("Schedule Adh.", e => Pct(e["scheduleAdherence"]), 1.15, "center"), new("Est. h", e => Hrs(e["estimatedHours"]), 0.8, "center"),
                new("Actual h", e => Hrs(e["actualHours"]), 0.95, "center"), new("Effort Var.", e => e["effortVariancePct"] == null ? "—" : $"{Math.Round(Dbl(e["effortVariancePct"]), MidpointRounding.AwayFromZero)}%", 1, "center"),
                new("Logged h", e => Hrs(e["hoursLogged"]), 1, "center"), new("Avg days", e => e["avgCompletionDays"] ?? "—", 0.8, "center"),
            }, L(rep["employees"]));
            pdf.Section("Project-wise Performance");
            pdf.Table(new List<PCol> { new("Project", e => e["name"], 2, Bold: true), new("Active", e => e["activeInPeriod"], 1, "center"), new("Completed", e => e["completed"], 1, "center"), new("Review", e => e["underReview"], 1, "center"), new("Testing", e => e["testingPending"], 1, "center"), new("Hosting", e => e["hostingPending"], 1, "center"), new("Pending", e => e["pending"], 1, "center"), new("Overdue", e => e["overdue"], 1, "center"), new("On-time %", e => Pct(e["onTimeRate"]), 1, "center"), new("Hours Logged", e => Hrs(e["hoursLogged"]), 1, "center") }, L(rep["projects"]));
            pdf.Section("Task Register");
            pdf.Table(new List<PCol>
            {
                new("Task ID", t => t["code"], 1, Bold: true), new("Employee", t => t["employees"], 1.3), new("Task", t => t["title"], 2.8), new("Status", t => t["status"], 1),
                new("Start", t => FD(t["startDate"]), 0.8), new("Planned End", t => FD(t["plannedEndDate"]), 0.8), new("Closed", t => FD(t["actualCompletionDate"]), 0.8),
                new("Est h", t => Hrs(t["estimatedHours"]), 0.5, "center"), new("Act h", t => Hrs(t["actualHours"]), 0.5, "center"), new("Delay", t => I(t["delayDays"]) > 0 ? t["delayDays"] : "", 0.45, "center"),
            }, L(rep["tasks"]), 7.2);
            return pdf.Send($"{fn}.pdf");
        });

        r.MapGet("/employee/{id}", async (string id, HttpContext ctx, AppDb db) =>
        {
            var me = ctx.U(); var uid = HttpExt.IntId(id);
            if (uid != me.Id && !Perms.Can(me, "REPORTS_ALL")) throw ApiException.Forbidden("You can only view your own performance report");
            var (from, to) = PeriodFrom(ctx.Request);
            var rep = await ReportService.Employee(db, uid, from, to) ?? throw ApiException.Bad("User not found");
            var u = (Obj)rep["user"]!; var fmt = ctx.Request.Q("format");
            if (fmt == "xlsx") return Xl.Send(await Xl.Employee(db, rep), $"Employee_Report_{u["employeeId"]}_{from}_{to}.xlsx");
            if (fmt == "pdf")
            {
                var pdf = await Pdf.For(db, "Employee Performance Report", $"{u["name"]} · {D.Short(from)} – {D.Short(to)}");
                var m = (Obj)rep["metrics"]!;
                object Z(string k) => m.GetValueOrDefault(k) ?? 0;
                pdf.Para($"{u["name"]} ({u["employeeId"]}) · {u["designation"] ?? ""} · {u["department"] ?? ""}{(u["manager"] != null ? $" · Reports to {u["manager"]}" : "")}", 10, true);
                pdf.Y += 6;
                pdf.Kpis(new List<Kpi>
                {
                    new("Assigned", Z("assigned")), new("Completed", Z("completed"), "#059669"), new("Under Review", Z("underReview")), new("Testing Pending", Z("testingPending"), "#7C3AED"), new("Hosting Pending", Z("hostingPending"), "#C026D3"), new("Pending", Z("pending")), new("Overdue", Z("overdue"), "#DC2626"), new("Cancelled", Z("cancelled")),
                    new("On-time Rate", Pct(m.GetValueOrDefault("onTimeRate"))), new("Completion Rate", Pct(m.GetValueOrDefault("completionRate"))), new("Schedule Adherence", Pct(m.GetValueOrDefault("scheduleAdherence"))),
                    new("Avg Completion", m.GetValueOrDefault("avgCompletionDays") is { } ad ? $"{ad} d" : "—"), new("Est. Hours", Hrs(m.GetValueOrDefault("estimatedHours"))),
                    new("Actual Hours", Hrs(m.GetValueOrDefault("actualHours"))), new("Effort Variance", m.GetValueOrDefault("effortVariancePct") is { } ev ? $"{Math.Round(Dbl(ev), MidpointRounding.AwayFromZero)}%" : "—"),
                });
                pdf.Section("Monthly Productivity Trend");
                pdf.Table(new List<PCol> { new("Month", x => x["month"]), new("Completed", x => x["completed"], 1, "center"), new("On-time %", x => Pct(x["onTimeRate"]), 1, "center"), new("Completion Rate", x => Pct(x["completionRate"]), 1, "center"), new("Hours Logged", x => Hrs(x["hours"]), 1, "center") }, L(rep["trend"]));
                pdf.Section("Daily Work History");
                pdf.Table(new List<PCol> { new("Date", x => FD(x["date"]), 0.8), new("Task", x => $"{x["taskCode"]} {x["taskTitle"]}", 2), new("Summary", x => x["summary"], 3.4), new("%", x => $"{x["progress"]}%", 0.4, "center"), new("Hrs", x => Hrs(x["hours"]), 0.4, "center"), new("Status", x => x["status"], 0.9), new("Blockers", x => x["blockers"], 1.5) }, L(rep["history"]));
                return pdf.Send($"Employee_Report_{u["employeeId"]}.pdf");
            }
            return HttpExt.Ok(rep);
        });

        r.MapGet("/delay", async (HttpContext ctx, AppDb db) =>
        {
            Perms.Require(ctx.U(), "REPORTS_ALL");
            var (from, to) = PeriodFrom(ctx.Request);
            var rep = await ReportService.Delay(db, from, to, Flt(ctx.Request));
            var fmt = ctx.Request.Q("format");
            if (fmt == "xlsx") return Xl.Send(await Xl.Delay(db, rep), $"Delay_Analysis_{from}_{to}.xlsx");
            if (fmt == "csv")
                return Csv.Send(Csv.Build(new Csv.Col<Obj>[]
                {
                    new("Task ID", t => t["code"]), new("Task", t => t["title"]), new("Type", t => t["kind"]), new("Responsible", t => t["responsible"]), new("Planned", t => t["plannedEndDate"]),
                    new("Revised", t => t["revisedEndDate"]), new("Actual Closing", t => t["actualCompletionDate"]), new("Delay Days", t => t["delayDays"]), new("Reason", t => t["reason"]), new("External Dependencies", t => t["externalDependencies"]),
                }, L(rep["tasks"])), $"Delay_Analysis_{from}_{to}.csv");
            if (fmt == "pdf")
            {
                var s = (Obj)rep["summary"]!;
                var pdf = await Pdf.For(db, "Delay Analysis Report", $"{D.Short(from)} – {D.Short(to)}");
                pdf.Kpis(new List<Kpi> { new("Delayed Tasks", s["total"], "#DC2626"), new("Completed Late", s["completedLate"]), new("Open & Overdue", s["openOverdue"]), new("Avg Delay (days)", s["avgDelay"]), new("External Dependency", s["external"]) });
                pdf.Section("Delayed Tasks");
                pdf.Table(new List<PCol>
                {
                    new("Task ID", t => t["code"], 0.9, Bold: true), new("Task", t => t["title"], 2.2), new("Type", t => t["kind"], 0.9), new("Responsible", t => t["responsible"], 1.2),
                    new("Planned", t => FD(t["plannedEndDate"]), 0.8), new("Revised", t => FD(t["revisedEndDate"]), 0.8), new("Closed", t => FD(t["actualCompletionDate"]), 0.8),
                    new("Delay", t => $"{t["delayDays"]}d", 0.5, "center", Color: _ => "#DC2626"), new("Reason", t => t["reason"], 2), new("External", t => t["externalDependencies"], 1.2),
                }, L(rep["tasks"]));
                return pdf.Send($"Delay_Analysis_{from}_{to}.pdf");
            }
            return HttpExt.Ok(rep);
        });

        r.MapGet("/tasks/export", async (HttpContext ctx, AppDb db) =>
        {
            var me = ctx.U();
            var f = TaskQuery.FromQuery(ctx.Request);
            var list = await TaskQuery.Run(db, me, f);
            var fmt = ctx.Request.Q("format") ?? "xlsx"; var stamp = D.TodayStr();
            await Audit.Write(db, ctx, "REPORT", entityRef: "TASKS", action: $"EXPORT_{fmt.ToUpperInvariant()}", newValue: new { count = list.Count, filters = f });
            var title = ctx.Request.Q("title") ?? "Task Register";
            if (title.Length > 120) title = title[..120];
            if (fmt == "xlsx") return Xl.Send(await Xl.Tasks(db, list, title), $"Tasks_{stamp}.xlsx");
            string Remark(Obj t) => t.GetValueOrDefault("latestRemark") as string ?? t["remarks"] as string ?? "";
            if (fmt == "csv")
                return Csv.Send(Csv.Build(new Csv.Col<Obj>[]
                {
                    new("Task ID", t => t["code"]), new("Legacy ID", t => t["legacyTaskId"]), new("Developer Name", Xl.EmployeeNames), new("Task Name / Description", t => t["title"]),
                    new("Project", t => (t["project"] as Obj)?["name"] ?? ""), new("Priority", t => t["priority"]), new("Status", t => t["statusLabel"]),
                    new("Start Date", t => D.Ymd(t["startDate"] as DateOnly?)), new("Planned End Date", t => D.Ymd(t["plannedEndDate"] as DateOnly?)), new("Estimated Hours", t => t["estimatedHours"]),
                    new("Revised Date", t => D.Ymd(t["revisedEndDate"] as DateOnly?)), new("Actual Closing Date", t => D.Ymd(t["actualCompletionDate"] as DateOnly?)), new("Actual Hours Spent", t => t["actualHours"]),
                    new("Delay (Days)", t => t["delayDays"]), new("Effort Variance %", t => t["effortVariancePct"]), new("Completion %", t => t["progress"]), new("Remarks", Remark), new("Tester", t => (t["tester"] as Obj)?["name"] ?? ""), new("Test Result", t => t["testResult"]),
                }, list), $"Tasks_{stamp}.csv");
            var pdf = await Pdf.For(db, title, $"{list.Count} tasks");
            pdf.Kpis(new List<Kpi>
            {
                new("Tasks", list.Count), new("Completed", list.Count(t => (string)t["statusCategory"]! == "DONE"), "#059669"), new("Open", list.Count(t => Statuses.IsOpen((string)t["statusCategory"]!))), new("Under Review", list.Count(t => (string)t["statusCategory"]! == "REVIEW")), new("Testing Pending", list.Count(t => (string)t["statusCategory"]! == "TESTING"), "#7C3AED"), new("Hosting Pending", list.Count(t => (string)t["statusCategory"]! == "HOSTING"), "#C026D3"),
                new("Overdue", list.Count(t => t["isOverdue"] is true), "#DC2626"), new("Est. Hours", Hrs(list.Sum(t => Dbl(t["estimatedHours"])))), new("Actual Hours", Hrs(list.Sum(t => Dbl(t["actualHours"])))),
            });
            pdf.Table(new List<PCol>
            {
                new("Task ID", t => t["code"], 0.95, Bold: true), new("Employee", t => (t["assignee"] as Obj)?["name"] ?? t["legacyAssigneeName"] ?? "", 1.1), new("Task", t => t["title"], 2.4),
                new("Project", t => (t["project"] as Obj)?["name"] ?? "", 0.9), new("Priority", t => t["priority"], 0.6), new("Status", t => ((string)t["statusCategory"]! == "TESTING" || (string?)t["hostingFromCategory"] == "TESTING") && t["tester"] is Obj tr ? $"{t["statusLabel"]} ({tr["name"]})" : t["statusLabel"], 0.95),
                new("Start", t => FD(t["startDate"]), 0.75), new("Planned", t => FD(t["plannedEndDate"]), 0.75), new("Revised", t => FD(t["revisedEndDate"]), 0.75),
                new("Est", t => Hrs(t["estimatedHours"]), 0.4, "center"), new("Act", t => Hrs(t["actualHours"]), 0.4, "center"),
                new("Delay", t => I(t["delayDays"]) > 0 ? t["delayDays"] : "", 0.42, "center", Color: t => Red(t, "delayDays")), new("%", t => $"{t["progress"]}%", 0.42, "center"),
                new("Remarks", Remark, 1.6),
            }, list, 7);
            return pdf.Send($"Tasks_{stamp}.pdf");
        });

        r.MapGet("/configs", async (HttpContext ctx, AppDb db) =>
        {
            var me = ctx.U(); Perms.Require(me, "REPORTS_ALL");
            var rows = await db.ReportConfigurations.AsNoTracking().Where(c => c.CreatedById == me.Id || c.CreatedById == null).OrderByDescending(c => c.CreatedAt).ToListAsync();
            return HttpExt.Ok(rows.Select(c => new { c.Id, c.Name, c.Type, config = Json.Node(c.Config), c.CreatedById, c.CreatedAt }));
        });
        r.MapPost("/configs", async (HttpContext ctx, AppDb db) =>
        {
            var me = ctx.U(); Perms.Require(me, "REPORTS_ALL");
            var b = await Body.Read(ctx.Request);
            var name = b.Str("name"); var type = b.Str("type");
            if (name == null || type == null) throw ApiException.Bad("Name and type are required");
            var c = new ReportConfiguration { Name = name.Length > 100 ? name[..100] : name, Type = type.Length > 40 ? type[..40] : type, Config = b.Raw("config")?.ToJsonString() ?? "{}", CreatedById = me.Id };
            db.ReportConfigurations.Add(c); await db.SaveChangesAsync();
            return HttpExt.Created(new { c.Id, c.Name, c.Type, config = Json.Node(c.Config), c.CreatedById, c.CreatedAt });
        });
    }
}
