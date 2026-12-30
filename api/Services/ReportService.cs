using System.Text.RegularExpressions;

namespace ProHorizon.TaskPortal.Services;

/// <summary>
/// Activity-based reporting. Status "as of" a date is reconstructed from the audit trail so historical reports
/// reflect what actually happened on that day, not the task's current state.
/// </summary>
public static class ReportService
{
    public record Filter(int? DepartmentId = null, int? ProjectId = null, int? UserId = null);
    record UserLite(int Id, string Name, string EmployeeId, string? Designation, int? DepartmentId, string Role, string Status, string? Department);

    static async Task<List<TaskItem>> Universe(AppDb db, Filter f)
    {
        var q = db.Tasks.AsNoTracking().Where(t => t.DeletedAt == null);
        if (f.DepartmentId is int d) q = q.Where(t => t.DepartmentId == d);
        if (f.ProjectId is int p) q = q.Where(t => t.ProjectId == p);
        return await q.AsSplitQuery().Include(t => t.Assignments).Include(t => t.Assignee).Include(t => t.Project).Include(t => t.Department).ToListAsync();
    }
    static async Task<List<UserLite>> Users(AppDb db, bool activeOnly) =>
        await db.Users.AsNoTracking().Where(u => !activeOnly || u.Status == "ACTIVE").OrderBy(u => u.Name)
            .Select(u => new UserLite(u.Id, u.Name, u.EmployeeId, u.Designation, u.DepartmentId, u.Role, u.Status, u.Department == null ? null : u.Department.Name)).ToListAsync();

    sealed record Change(DateTime At, string? Old, string? New);

    /// <summary>Returns statusAt(task, day) using the audit history of the status field.</summary>
    static async Task<Func<TaskItem, DateOnly, string?>> StatusResolver(AppDb db, List<TaskItem> tasks, StatusSet st)
    {
        var ids = tasks.Select(t => t.Id).ToList();
        var byTask = new Dictionary<int, List<Change>>();
        foreach (var chunk in ids.Chunk(1500))
        {
            var c = chunk.Select(x => (int?)x).ToList();
            var logs = await db.AuditLogs.AsNoTracking().Where(l => l.EntityType == "TASK" && l.Field == "status" && c.Contains(l.EntityId))
                .Select(l => new { l.EntityId, l.OldValue, l.NewValue, l.CreatedAt, l.Id }).ToListAsync();
            foreach (var l in logs.OrderBy(l => l.CreatedAt).ThenBy(l => l.Id))
            {
                if (!byTask.TryGetValue(l.EntityId!.Value, out var list)) byTask[l.EntityId.Value] = list = new();
                list.Add(new Change(l.CreatedAt, Str(l.OldValue), Str(l.NewValue)));
            }
        }
        return (t, day) =>
        {
            var end = D.DayRange(day).End;
            var imported = t.SourceSheet != null;
            var born = imported ? (t.StartDate == null || t.StartDate <= day) : t.CreatedAt < end;
            if (!born) return null;
            var ch = byTask.GetValueOrDefault(t.Id) ?? new();
            var before = ch.LastOrDefault(c => c.At < end);
            if (before != null) return before.New;
            var after = ch.FirstOrDefault(c => c.At >= end);
            if (after != null && !(imported && t.CreatedAt >= end)) return after.Old;
            if (imported && t.CreatedAt >= end)
            {
                // imported tasks (no history before import): derive from dates
                if (st.CatOrNull(t.Status) == "DONE") return t.ActualCompletionDate != null && t.ActualCompletionDate <= day ? t.Status : "IN_PROGRESS";
                return t.Status;
            }
            return t.Status;
        };
    }
    /// <summary>Returns testerAt(task, day): who the task was with for testing at the end of that day.</summary>
    static async Task<Func<TaskItem, DateOnly, int?>> TesterResolver(AppDb db)
    {
        var logs = (await db.AuditLogs.AsNoTracking().Where(l => l.EntityType == "TASK" && l.Field == "testerId")
            .Select(l => new { l.EntityId, l.NewValue, l.CreatedAt, l.Id }).ToListAsync()).OrderBy(l => l.CreatedAt).ThenBy(l => l.Id).ToLookup(l => l.EntityId);
        return (t, day) =>
        {
            var end = D.DayRange(day).End;
            return int.TryParse(Str(logs[t.Id].LastOrDefault(l => l.CreatedAt < end)?.NewValue), out var id) ? id : t.TesterId;
        };
    }
    /// <summary>Review/testing step as text for the reports, e.g. "Forwarded to testing – To Zia (by Ganesh)".</summary>
    static string? Movement(string action, string by, string? comment)
    {
        var c = string.IsNullOrWhiteSpace(comment) ? "" : $" – {TrimDot(comment)}";
        return action switch
        {
            "SUBMITTED" => $"Submitted for review by {by}",
            "FORWARDED_TESTING" => $"Forwarded to testing{c} (by {by})",
            "TEST_PASSED" => $"Testing passed{c} ({by})", "TEST_FAILED" => $"Testing failed{c} ({by})",
            "TESTING_RECALLED" => $"Taken back from testing (by {by})",
            "HOSTING_PENDING" => $"Moved to Hosting Pending{c} (by {by})", "HOSTING_DONE" => $"Hosting completed{c} (by {by})",
            "APPROVED_DIRECT" => $"Approved directly, without testing (by {by})", "APPROVED" => $"Approved (by {by})",
            "CHANGES_REQUESTED" => $"Changes requested{c} (by {by})", "REOPENED" => $"Reopened{c} (by {by})",
            _ => null,
        };
    }
    static string? Str(string? json) { var n = Json.Node(json); return n is JsonValue v && v.TryGetValue<string>(out var s) ? s : n?.ToJsonString(); }

    /// <summary>Team member ids as of the end of `day`.</summary>
    static List<int> MembersAt(TaskItem t, DateOnly day)
    {
        var end = D.DayRange(day).End;
        if (t.SourceSheet != null && t.CreatedAt >= end) return t.Assignments.Where(a => a.Active).Select(a => a.UserId).ToList();
        return t.Assignments.Where(a => a.AssignedAt < end && (a.UnassignedAt == null || a.UnassignedAt >= end)).Select(a => a.UserId).Distinct().ToList();
    }
    static DateOnly? AssignedDay(TaskItem t) => t.SourceSheet != null ? t.StartDate : D.DayOf(t.CreatedAt);
    static string Join(IEnumerable<string?> xs, string sep = ", ") => string.Join(sep, xs.Where(x => !string.IsNullOrEmpty(x)));

    // ===================================================== DAILY REPORT =====================================================
    sealed class DayRow
    {
        public TaskItem T = null!; public string Status = ""; public string? Cat; public bool CompletedToday, Overdue, AssignedToday, HasActivity;
        public List<TaskUpdate> Updates = new(); public int Minutes; public List<int> Members = new(); public int DelayDays; public int Progress; public int? Tester; public List<string> Moves = new();
    }

    public static async Task<Obj> Daily(AppDb db, string? date, Filter? filter = null)
    {
        filter ??= new();
        var dayS = date ?? D.TodayStr(); var day = D.Parse(dayS)!.Value;
        var st = await Statuses.Get(db);
        var tasks = await Universe(db, filter);
        var statusAt = await StatusResolver(db, tasks, st);
        var testerAt = await TesterResolver(db);
        var (dayStart, dayEnd) = D.DayRange(day);
        var moves = (await db.TaskApprovals.AsNoTracking().Where(a => a.CreatedAt >= dayStart && a.CreatedAt < dayEnd).OrderBy(a => a.CreatedAt).ThenBy(a => a.Id)
                .Select(a => new { a.TaskId, a.Action, By = a.User!.Name, a.Comment }).ToListAsync())
            .Select(a => (a.TaskId, Text: Movement(a.Action, a.By, a.Comment))).Where(a => a.Text != null).ToLookup(a => a.TaskId, a => a.Text!);
        var updates = await db.TaskUpdates.AsNoTracking().Include(u => u.User).Where(u => u.UpdateDate == day && u.Task!.DeletedAt == null).OrderBy(u => u.CreatedAt).ThenBy(u => u.Id).ToListAsync();
        var entries = await db.TimeEntries.AsNoTracking().Where(e => e.EntryDate == day && e.Approval == "APPROVED" && e.Task!.DeletedAt == null).ToListAsync();
        var users = await Users(db, true);
        var taskById = tasks.ToDictionary(t => t.Id);
        bool InScope(int id) => taskById.ContainsKey(id);

        // progress as of day: latest update <= day
        var progAt = (await db.TaskUpdates.AsNoTracking().Where(u => u.UpdateDate <= day && u.Task!.DeletedAt == null)
                .Select(u => new { u.TaskId, u.Progress, u.Blockers, u.Summary, u.UpdateDate, u.CreatedAt, u.Id }).ToListAsync())
            .GroupBy(u => u.TaskId).ToDictionary(g => g.Key, g => g.OrderByDescending(x => x.UpdateDate).ThenByDescending(x => x.CreatedAt).ThenByDescending(x => x.Id).First());

        var rows = new List<DayRow>();
        foreach (var t in tasks)
        {
            var s = statusAt(t, day);
            if (s == null) continue;
            var c = st.CatOrNull(s);
            var dl = TaskLogic.DeadlineOf(t);
            var completedToday = c == "DONE" && t.ActualCompletionDate == day;
            var overdue = Statuses.IsOpen(c) && c != "HOSTING" && dl != null && dl < day;
            var tUpd = updates.Where(u => u.TaskId == t.Id).ToList();
            var tMins = entries.Where(e => e.TaskId == t.Id).Sum(e => e.Minutes);
            var assignedToday = AssignedDay(t) == day;
            rows.Add(new DayRow
            {
                T = t, Status = s, Cat = c, CompletedToday = completedToday, Overdue = overdue, AssignedToday = assignedToday,
                HasActivity = tUpd.Count > 0 || tMins > 0 || completedToday || assignedToday || moves[t.Id].Any(), Moves = moves[t.Id].ToList(), Tester = TaskLogic.WithTester(t, c, st) ? testerAt(t, day) : null, Updates = tUpd, Minutes = tMins, Members = MembersAt(t, day),
                DelayDays = overdue ? D.Diff(day, dl!.Value) : completedToday && t.PlannedEndDate != null ? Math.Max(0, D.Diff(day, t.PlannedEndDate.Value)) : 0,
                Progress = c == "DONE" ? 100 : progAt.TryGetValue(t.Id, out var pa) ? pa.Progress : (t.SourceSheet != null ? t.Progress : 0),
            });
        }
        var live = rows.Where(r => Statuses.IsOpen(r.Cat) || r.CompletedToday).ToList();

        var actorIds = updates.Select(u => u.UserId).Concat(entries.Select(e => e.UserId)).ToHashSet();
        var employees = users.Where(u => u.Role != Roles.SuperAdmin || actorIds.Contains(u.Id) || live.Any(r => r.Members.Contains(u.Id) || r.Tester == u.Id)).ToList();
        var emp = employees.Select(u =>
        {
            var mine = live.Where(r => r.Members.Contains(u.Id)).ToList();
            var myUpd = updates.Where(x => x.UserId == u.Id && InScope(x.TaskId)).ToList();
            var mins = entries.Where(e => e.UserId == u.Id && InScope(e.TaskId)).Sum(e => e.Minutes);
            return new Obj
            {
                ["userId"] = u.Id, ["name"] = u.Name, ["employeeId"] = u.EmployeeId, ["designation"] = u.Designation, ["department"] = u.Department,
                ["totalAssigned"] = mine.Count, ["assignedToday"] = mine.Count(r => r.AssignedToday), ["completedToday"] = mine.Count(r => r.CompletedToday),
                ["inProgress"] = mine.Count(r => r.Cat == "ACTIVE"), ["underReview"] = mine.Count(r => r.Cat == "REVIEW"), ["testingPending"] = live.Count(r => r.Cat == "TESTING" && r.Tester == u.Id),
                ["hostingPending"] = live.Count(r => r.Cat == "HOSTING" && (r.Tester != null ? r.Tester == u.Id : r.Members.Contains(u.Id))),   // under the waiting tester, else the developer
                ["pending"] = mine.Count(r => (r.Cat == "WAITING" && r.Status != "ON_HOLD") || r.Cat == "OPEN"), ["onHold"] = mine.Count(r => r.Status == "ON_HOLD"),
                ["overdue"] = mine.Count(r => r.Overdue), ["hours"] = Num.R2(mins / 60.0), ["updatedTasks"] = myUpd.Select(x => x.TaskId).Distinct().Count(),
                ["workSummary"] = myUpd.Select(x => new Obj { ["taskCode"] = taskById[x.TaskId].Code, ["taskTitle"] = taskById[x.TaskId].Title, ["summary"] = x.Summary, ["workCompleted"] = x.WorkCompleted, ["progress"] = x.Progress, ["hours"] = (double)x.HoursSpent, ["status"] = st.Label(x.Status) }).ToList(),
                ["completedTasks"] = mine.Where(r => r.CompletedToday).Select(r => new Obj { ["code"] = r.T.Code, ["title"] = r.T.Title }).ToList(),
                ["blockers"] = myUpd.Where(x => x.Blockers != null).Select(x => new Obj { ["taskCode"] = taskById[x.TaskId].Code, ["blocker"] = x.Blockers, ["type"] = x.BlockerType }).ToList(),
                ["nextDay"] = myUpd.Where(x => x.NextDayPlan != null).Select(x => new Obj { ["taskCode"] = taskById[x.TaskId].Code, ["plan"] = x.NextDayPlan }).ToList(),
                ["noUpdate"] = mine.Count > 0 && myUpd.Count == 0,
            };
        }).ToList();

        var userName = (await db.Users.AsNoTracking().Select(u => new { u.Id, u.Name }).ToListAsync()).ToDictionary(u => u.Id, u => u.Name);
        string Emps(DayRow r) { var s = Join(r.Members.Select(m => userName.GetValueOrDefault(m))); return s != "" ? s : r.T.LegacyAssigneeName ?? "—"; }
        // "Testing Pending (Zia Ur Rehman)": the queue is always shown with the tester's name
        string Stat(DayRow r) => r.Tester is int tr && userName.TryGetValue(tr, out var tn) ? $"{st.Label(r.Status)} ({tn})" : st.Label(r.Status);
        string? Blk(DayRow r)
        {
            var s = Join(r.Updates.Select(u => u.Blockers), " | ");
            if (s != "") return s;
            return progAt.TryGetValue(r.T.Id, out var p) && !string.IsNullOrEmpty(p.Blockers) ? p.Blockers : r.T.Remarks;
        }
        var taskRows = live.Where(r => r.HasActivity || r.Overdue)
            .OrderByDescending(r => r.CompletedToday).ThenByDescending(r => r.Minutes).ThenBy(r => r.T.Code, StringComparer.Create(System.Globalization.CultureInfo.InvariantCulture, false))
            .Select(r =>
            {
                var tp = Join(r.Updates.Select(u => u.Summary).Concat(r.Moves), " | ");
                return new Obj
                {
                    ["taskId"] = r.T.Id, ["code"] = r.T.Code, ["legacyTaskId"] = r.T.LegacyTaskId, ["title"] = r.T.Title, ["description"] = r.T.Description,
                    ["employees"] = Emps(r), ["project"] = r.T.Project?.Name, ["status"] = Stat(r), ["statusCategory"] = r.Cat,
                    ["plannedEndDate"] = D.Ymd(r.T.PlannedEndDate), ["revisedEndDate"] = D.Ymd(r.T.RevisedEndDate), ["actualCompletionDate"] = r.CompletedToday ? dayS : null,
                    ["todayProgress"] = tp != "" ? tp : r.CompletedToday ? "Completed" : r.AssignedToday ? "Newly assigned" : "",
                    ["progress"] = r.Progress, ["hoursToday"] = Num.R2(r.Minutes / 60.0), ["delayDays"] = r.DelayDays, ["overdue"] = r.Overdue,
                    ["assignedToday"] = r.AssignedToday, ["completedToday"] = r.CompletedToday, ["remarks"] = Blk(r) ?? "",
                };
            }).ToList();

        var pendingRows = live.Where(r => r.Cat is "WAITING" or "OPEN").ToList();
        var totalMins = entries.Where(e => InScope(e.TaskId)).Sum(e => e.Minutes);
        var summary = new Obj
        {
            ["totalActiveEmployees"] = users.Count(u => u.Role != Roles.SuperAdmin),
            ["employeesReported"] = updates.Select(u => u.UserId).Distinct().Count(),
            ["totalTasksAssigned"] = live.Count(r => r.AssignedToday),
            ["totalActiveTasks"] = live.Count,
            ["completedToday"] = live.Count(r => r.CompletedToday),
            ["inProgress"] = live.Count(r => r.Cat == "ACTIVE"),
            ["underReview"] = live.Count(r => r.Cat == "REVIEW"),
            ["testingPending"] = live.Count(r => r.Cat == "TESTING"),
            ["hostingPending"] = live.Count(r => r.Cat == "HOSTING"),
            ["pending"] = pendingRows.Count(r => r.Status != "ON_HOLD"),
            ["onHold"] = live.Count(r => r.Status == "ON_HOLD"),
            ["overdue"] = live.Count(r => r.Overdue),
            ["totalHours"] = Num.R2(totalMins / 60.0),
            ["overallCompletionPct"] = live.Count > 0 ? (int)Math.Round(live.Sum(r => r.Progress) / (double)live.Count, MidpointRounding.AwayFromZero) : 0,
            ["updatesSubmitted"] = updates.Count,
        };
        Obj Brief(DayRow r) => new()
        {
            ["taskId"] = r.T.Id, ["code"] = r.T.Code, ["title"] = r.T.Title, ["employees"] = Emps(r), ["status"] = Stat(r), ["tester"] = r.Tester is int tr ? userName.GetValueOrDefault(tr) : null,
            ["plannedEndDate"] = D.Ymd(r.T.PlannedEndDate), ["deadline"] = D.Ymd(TaskLogic.DeadlineOf(r.T)), ["delayDays"] = r.DelayDays, ["progress"] = r.Progress,
        };
        return new Obj
        {
            ["date"] = dayS, ["prettyDate"] = D.Pretty(dayS), ["generatedAt"] = DateTime.UtcNow,
            ["summary"] = summary, ["employees"] = emp, ["tasks"] = taskRows,
            ["assignedToday"] = live.Where(r => r.AssignedToday).Select(Brief).ToList(),
            ["completedToday"] = live.Where(r => r.CompletedToday).Select(Brief).ToList(),
            ["inProgress"] = live.Where(r => r.Cat == "ACTIVE").Select(Brief).ToList(),
            ["underReview"] = live.Where(r => r.Cat == "REVIEW").Select(Brief).ToList(),
            ["testingPending"] = live.Where(r => r.Cat == "TESTING").Select(Brief).ToList(),
            ["hostingPending"] = live.Where(r => r.Cat == "HOSTING").Select(Brief).ToList(),
            ["pending"] = pendingRows.Select(r => { var o = Brief(r); var b = Blk(r); o["reason"] = string.IsNullOrEmpty(b) ? st.Label(r.Status) : b; return o; }).ToList(),
            ["delayed"] = live.Where(r => r.Overdue).Select(Brief).OrderByDescending(o => (int)o["delayDays"]!).ToList(),
            ["blockers"] = emp.SelectMany(e => ((List<Obj>)e["blockers"]!).Select(b => new Obj(b) { ["employee"] = e["name"] })).ToList(),
            ["tomorrow"] = emp.SelectMany(e => ((List<Obj>)e["nextDay"]!).Select(n => new Obj(n) { ["employee"] = e["name"] })).ToList(),
            ["previousDay"] = D.AddDays(dayS, -1),
        };
    }

    // ===================================================== WHATSAPP TEXT =====================================================
    static string FmtH(object? h) { var d = Convert.ToDouble(h ?? 0); return d == Math.Floor(d) ? ((long)d).ToString() : d.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture); }
    static string TrimDot(string? s) => Regex.Replace(Regex.Replace((s ?? "").Trim(), @"\s+", " "), @"\.$", "");
    static string TypeLabel(string? t) => t switch { "CLIENT" => "Client", "BANK" => "Bank", "INTERNAL" => "Internal", "TECHNICAL" => "Technical", "OTHER" => "Other", _ => t ?? "" };

    public static async Task<string> WhatsAppText(AppDb db, Obj report, string generatedBy, bool includeZero = false)
    {
        var s = await Cfg.Get(db);
        var L = new List<string>();
        string B(string x) => $"*{x}*";
        var sum = (Obj)report["summary"]!;
        int I(Obj o, string k) => Convert.ToInt32(o[k] ?? 0);
        L.Add(B($"{s.CompanyShortName} – DAILY TASK REPORT"));
        L.Add($"Date: {report["prettyDate"]}");
        L.Add("");
        L.Add(B("Overall Summary"));
        L.Add($"Total Employees: {sum["totalActiveEmployees"]}");
        L.Add($"Tasks Assigned: {sum["totalTasksAssigned"]}");
        L.Add($"Completed Today: {sum["completedToday"]}");
        L.Add($"In Progress: {sum["inProgress"]}");
        if (I(sum, "underReview") > 0) L.Add($"Under Review: {sum["underReview"]}");
        if (I(sum, "testingPending") > 0) L.Add($"Testing Pending: {sum["testingPending"]}");
        if (I(sum, "hostingPending") > 0) L.Add($"Hosting Pending: {sum["hostingPending"]}");
        L.Add($"Pending: {sum["pending"]}");
        if (I(sum, "onHold") > 0) L.Add($"On Hold: {sum["onHold"]}");
        L.Add($"Overdue: {sum["overdue"]}");
        L.Add($"Total Hours Spent: {FmtH(sum["totalHours"])}");
        L.Add("");
        L.Add(B("Employee-wise Updates"));
        var list = ((List<Obj>)report["employees"]!).Where(e => includeZero || I(e, "totalAssigned") > 0 || I(e, "testingPending") > 0 || I(e, "hostingPending") > 0 || Convert.ToDouble(e["hours"] ?? 0) > 0 || ((List<Obj>)e["workSummary"]!).Count > 0).ToList();
        for (var i = 0; i < list.Count; i++)
        {
            var e = list[i];
            L.Add("");
            L.Add(B($"{i + 1}. {e["name"]}"));
            L.Add($"Completed: {e["completedToday"]}");
            L.Add($"In Progress: {e["inProgress"]}");
            if (I(e, "underReview") > 0) L.Add($"Under Review: {e["underReview"]}");
            if (I(e, "testingPending") > 0) L.Add($"Testing Pending: {e["testingPending"]}");
            if (I(e, "hostingPending") > 0) L.Add($"Hosting Pending: {e["hostingPending"]}");
            L.Add($"Pending: {I(e, "pending") + I(e, "onHold")}");
            if (I(e, "overdue") > 0) L.Add($"Overdue: {e["overdue"]}");
            L.Add($"Hours Spent: {FmtH(e["hours"])}");
            var lines = new List<string>();
            var completed = (List<Obj>)e["completedTasks"]!;
            foreach (var c in completed) lines.Add($"Completed {c["title"]} ({c["code"]}).");
            foreach (var w in (List<Obj>)e["workSummary"]!)
                if (!completed.Any(c => (string?)c["code"] == (string?)w["taskCode"])) lines.Add($"{w["taskCode"]}: {TrimDot((string?)w["summary"])} ({w["progress"]}%)");
            if (lines.Count > 0) { L.Add("Work Summary:"); foreach (var x in lines.Distinct()) L.Add($"• {x}"); }
            else if (I(e, "totalAssigned") > 0) L.Add("Work Summary: _No update submitted_");
        }
        var blockers = (List<Obj>)report["blockers"]!;
        var pendingReasons = ((List<Obj>)report["pending"]!).Where(p => !string.IsNullOrEmpty((string?)p["reason"]) && (string?)p["reason"] != (string?)p["status"] && !blockers.Any(x => (string?)x["taskCode"] == (string?)p["code"])).Take(10).ToList();
        if (blockers.Count > 0 || pendingReasons.Count > 0)
        {
            L.Add("");
            L.Add(B("Pending / Blockers"));
            foreach (var x in blockers)
            {
                var pre = x["type"] != null ? $"{TypeLabel((string?)x["type"])} dependency: " : "";
                var txt = TrimDot((string?)x["blocker"]);
                var usePre = pre != "" && !txt.ToLowerInvariant().StartsWith(pre.ToLowerInvariant()[..^2]);
                L.Add($"• {(usePre ? pre : "")}{txt} ({x["taskCode"]} – {x["employee"]})");
            }
            foreach (var p in pendingReasons) L.Add($"• {p["code"]} {p["title"]}: {TrimDot((string?)p["reason"])}");
        }
        var delayed = (List<Obj>)report["delayed"]!;
        if (delayed.Count > 0)
        {
            L.Add("");
            L.Add(B("Delayed Tasks"));
            foreach (var d in delayed.Take(10)) { var n = I(d, "delayDays"); L.Add($"• {d["code"]} {d["title"]} – {d["employees"]} ({n} day{(n == 1 ? "" : "s")} late)"); }
            if (delayed.Count > 10) L.Add($"• …and {delayed.Count - 10} more");
        }
        var tomorrow = (List<Obj>)report["tomorrow"]!;
        if (tomorrow.Count > 0)
        {
            L.Add("");
            L.Add(B("Tomorrow's Planned Activities"));
            foreach (var x in tomorrow.Select(t => $"{TrimDot((string?)t["plan"])} ({t["employee"]})").Distinct()) L.Add($"• {x}");
        }
        L.Add("");
        L.Add($"Report Generated By: {generatedBy}");
        return string.Join("\n", L);
    }

    // ===================================================== PERIOD REPORT =====================================================
    sealed class PRow
    {
        public TaskItem T = null!; public string? StEnd, CEnd; public bool CompletedIn, AssignedIn, ActiveIn, OverdueEnd, CancelledIn;
        public int Delay; public double Actual, Est; public List<int> Members = new(); public DateOnly? Comp; public int? Tester;
    }
    record Entry(int TaskId, int UserId, int Minutes, DateOnly EntryDate);

    public static async Task<Obj> Period(AppDb db, string fromS, string toS, Filter? filter = null)
    {
        filter ??= new();
        var from = D.Parse(fromS)!.Value; var to = D.Parse(toS)!.Value;
        var st = await Statuses.Get(db);
        var tasks = await Universe(db, filter);
        var statusAt = await StatusResolver(db, tasks, st);
        var testerAt = await TesterResolver(db);
        var entries = await db.TimeEntries.AsNoTracking().Where(e => e.EntryDate >= from && e.EntryDate <= to && e.Approval == "APPROVED" && e.Task!.DeletedAt == null)
            .Select(e => new Entry(e.TaskId, e.UserId, e.Minutes, e.EntryDate)).ToListAsync();
        var totalByTask = await db.TimeEntries.Where(e => e.Approval == "APPROVED").GroupBy(e => e.TaskId).Select(g => new { g.Key, M = g.Sum(x => x.Minutes) }).ToDictionaryAsync(x => x.Key, x => x.M / 60.0);
        var users = await Users(db, false);

        var rows = tasks.Select(t =>
        {
            var stEnd = statusAt(t, to);
            var cEnd = stEnd == null ? null : st.CatOrNull(stEnd);
            var comp = t.ActualCompletionDate;
            var completedIn = cEnd == "DONE" && comp != null && comp >= from && comp <= to;
            var doneBefore = cEnd == "DONE" && comp != null && comp < from;
            var assignedOn = AssignedDay(t);
            var assignedIn = assignedOn != null && assignedOn >= from && assignedOn <= to;
            var activeIn = stEnd != null && !doneBefore && cEnd != "CLOSED" && (assignedOn == null || assignedOn <= to);
            var dl = TaskLogic.DeadlineOf(t);
            var overdueEnd = Statuses.IsOpen(cEnd) && dl != null && dl < to;
            var delay = completedIn ? (t.PlannedEndDate != null ? Math.Max(0, D.Diff(comp!.Value, t.PlannedEndDate.Value)) : t.LegacyDelayDays ?? 0) : overdueEnd ? D.Diff(to, dl!.Value) : 0;
            return new PRow
            {
                T = t, StEnd = stEnd, CEnd = cEnd, CompletedIn = completedIn, AssignedIn = assignedIn, ActiveIn = activeIn, OverdueEnd = overdueEnd, Delay = delay,
                Actual = totalByTask.GetValueOrDefault(t.Id) + (double)(t.LegacyActualHours ?? 0), Est = (double)(t.EstimatedHours ?? 0),
                Members = MembersAt(t, to), CancelledIn = cEnd == "CLOSED", Comp = comp, Tester = TaskLogic.WithTester(t, cEnd, st) ? testerAt(t, to) : null,
            };
        }).Where(r => r.StEnd != null).ToList();

        Obj Metrics(List<PRow> subset, int? uid = null)
        {
            var completed = subset.Where(r => r.CompletedIn).ToList();
            var onTime = completed.Where(r => r.Delay == 0).ToList();
            var active = subset.Where(r => r.ActiveIn).ToList();
            var openEnd = subset.Where(r => Statuses.IsOpen(r.CEnd)).ToList();
            var overdue = subset.Count(r => r.OverdueEnd && r.CEnd != "HOSTING");   // schedule adherence below still sees the missed date
            var estC = completed.Sum(r => r.Est); var actC = completed.Sum(r => r.Actual);
            var ids = subset.Select(r => r.T.Id).ToHashSet();
            var logged = entries.Where(e => (uid == null || e.UserId == uid) && ids.Contains(e.TaskId)).Sum(e => e.Minutes) / 60.0;
            var durations = completed.Where(r => r.T.StartDate != null).Select(r => D.Diff(r.Comp!.Value, r.T.StartDate!.Value) + 1).ToList();
            var onSchedule = onTime.Count + openEnd.Count(r => !r.OverdueEnd && r.ActiveIn);
            return new Obj
            {
                ["assigned"] = subset.Count(r => r.AssignedIn), ["activeInPeriod"] = active.Count, ["completed"] = completed.Count,
                ["pending"] = openEnd.Count(r => r.CEnd is not ("ACTIVE" or "REVIEW" or "TESTING" or "HOSTING")), ["inProgress"] = openEnd.Count(r => r.CEnd == "ACTIVE"),
                ["underReview"] = openEnd.Count(r => r.CEnd == "REVIEW"), ["testingPending"] = openEnd.Count(r => r.CEnd == "TESTING"), ["hostingPending"] = openEnd.Count(r => r.CEnd == "HOSTING"),
                ["overdue"] = overdue, ["cancelled"] = subset.Count(r => r.CancelledIn && r.AssignedIn), ["delayedCompletions"] = completed.Count - onTime.Count,
                ["onTimeRate"] = completed.Count > 0 ? Num.R2(onTime.Count * 100.0 / completed.Count) : null,
                ["completionRate"] = active.Count > 0 ? Num.R2(completed.Count * 100.0 / active.Count) : null,
                ["scheduleAdherence"] = active.Count > 0 ? Num.R2(onSchedule * 100.0 / active.Count) : null,
                ["avgCompletionDays"] = durations.Count > 0 ? Num.R2(durations.Average()) : null,
                ["avgDelayDays"] = completed.Count > 0 ? Num.R2(completed.Average(r => (double)r.Delay)) : null,
                ["estimatedHours"] = Num.R2(estC), ["actualHours"] = Num.R2(actC),
                ["effortVariancePct"] = estC != 0 ? Num.R2((actC - estC) / estC * 100) : null,
                ["hoursLogged"] = Num.R2(logged),
            };
        }

        var relevant = rows.Where(r => r.ActiveIn || r.CompletedIn || r.AssignedIn).ToList();
        var empList = users.Where(u => filter.UserId != null ? u.Id == filter.UserId : u.Role != Roles.SuperAdmin || relevant.Any(r => r.Members.Contains(u.Id) || r.Tester == u.Id))
            .Select(u =>
            {
                var subset = relevant.Where(r => r.Members.Contains(u.Id)).ToList();
                var o = new Obj { ["userId"] = u.Id, ["name"] = u.Name, ["employeeId"] = u.EmployeeId, ["designation"] = u.Designation, ["department"] = u.Department, ["status"] = u.Status };
                foreach (var kv in Metrics(subset, u.Id)) o[kv.Key] = kv.Value;
                o["testingPending"] = relevant.Count(r => r.CEnd == "TESTING" && r.Tester == u.Id);   // counted under the tester, not the developer
                o["hostingPending"] = relevant.Count(r => r.CEnd == "HOSTING" && (r.Tester != null ? r.Tester == u.Id : r.Members.Contains(u.Id)));
                o["hoursLogged"] = Num.R2(entries.Where(e => e.UserId == u.Id).Sum(e => e.Minutes) / 60.0);
                return o;
            })
            .Where(e => (string)e["status"]! == "ACTIVE" || (int)e["activeInPeriod"]! > 0 || (int)e["completed"]! > 0 || (double)e["hoursLogged"]! > 0).ToList();

        var trend = D.EachDay(fromS, toS).Take(92).Select(dS =>
        {
            var d = D.Parse(dS)!.Value;
            return new Obj
            {
                ["date"] = dS, ["completed"] = relevant.Count(r => r.CompletedIn && r.Comp == d),
                ["assigned"] = relevant.Count(r => r.AssignedIn && AssignedDay(r.T) == d),
                ["hours"] = Num.R2(entries.Where(e => e.EntryDate == d).Sum(e => e.Minutes) / 60.0),
            };
        }).ToList();

        Obj Named(string name, List<PRow> list) { var o = new Obj { ["name"] = name }; foreach (var kv in Metrics(list)) o[kv.Key] = kv.Value; return o; }
        var projects = relevant.GroupBy(r => r.T.Project?.Name ?? "Unassigned").Select(g => Named(g.Key, g.ToList())).OrderByDescending(o => (int)o["activeInPeriod"]!).ToList();
        var departments = relevant.GroupBy(r => r.T.Department?.Name ?? "Unassigned").Select(g => Named(g.Key, g.ToList())).ToList();

        var userName = users.ToDictionary(u => u.Id, u => u.Name);
        var taskRows = relevant.Select(r =>
        {
            var emps = Join(r.Members.Select(m => userName.GetValueOrDefault(m)));
            return new Obj
            {
                ["taskId"] = r.T.Id, ["code"] = r.T.Code, ["legacyTaskId"] = r.T.LegacyTaskId, ["title"] = r.T.Title, ["project"] = r.T.Project?.Name ?? "",
                ["employees"] = emps != "" ? emps : r.T.LegacyAssigneeName ?? "", ["status"] = r.Tester is int tr && userName.TryGetValue(tr, out var tn) ? $"{st.Label(r.StEnd)} ({tn})" : st.Label(r.StEnd),
                ["tester"] = r.Tester is int tr2 ? userName.GetValueOrDefault(tr2) : null, ["startDate"] = D.Ymd(r.T.StartDate),
                ["plannedEndDate"] = D.Ymd(r.T.PlannedEndDate), ["revisedEndDate"] = D.Ymd(r.T.RevisedEndDate), ["actualCompletionDate"] = D.Ymd(r.Comp),
                ["estimatedHours"] = r.Est != 0 ? r.Est : null, ["actualHours"] = Num.R2(r.Actual) is double a && a != 0 ? a : null, ["delayDays"] = r.Delay,
                ["remarks"] = r.T.Remarks ?? "", ["priority"] = r.T.Priority,
            };
        }).OrderBy(o => (string)o["code"]!, NaturalComparer.Instance).ToList();

        return new Obj { ["from"] = fromS, ["to"] = toS, ["summary"] = Metrics(relevant), ["employees"] = empList, ["trend"] = trend, ["projects"] = projects, ["departments"] = departments, ["tasks"] = taskRows };
    }

    /// <summary>Detailed single-employee performance report.</summary>
    public static async Task<Obj?> Employee(AppDb db, int userId, string from, string to)
    {
        var user = await db.Users.AsNoTracking().Include(u => u.Department).Include(u => u.Manager).FirstOrDefaultAsync(u => u.Id == userId);
        if (user == null) return null;
        var period = await Period(db, from, to, new Filter(UserId: userId));
        var me = ((List<Obj>)period["employees"]!).FirstOrDefault(e => (int)e["userId"]! == userId) ?? new Obj();
        var f = D.Parse(from)!.Value; var t = D.Parse(to)!.Value;
        var st = await Statuses.Get(db);
        var updates = await db.TaskUpdates.AsNoTracking().Include(u => u.Task).Where(u => u.UserId == userId && u.UpdateDate >= f && u.UpdateDate <= t)
            .OrderByDescending(u => u.UpdateDate).ThenByDescending(u => u.CreatedAt).ToListAsync();
        var trend = new List<Obj>();
        var first = D.Parse(to[..8] + "01")!.Value;
        for (var i = 5; i >= 0; i--)
        {
            var m = D.Ymd(first.AddMonths(-i))[..7];
            var b = D.MonthBounds(m);
            var p = await Period(db, b.From, b.To, new Filter(UserId: userId));
            var e = ((List<Obj>)p["employees"]!).FirstOrDefault(x => (int)x["userId"]! == userId);
            trend.Add(new Obj { ["month"] = m, ["completed"] = e?["completed"] ?? 0, ["onTimeRate"] = e?["onTimeRate"], ["hours"] = e?["hoursLogged"] ?? 0.0, ["completionRate"] = e?["completionRate"] });
        }
        var myTasks = ((List<Obj>)period["tasks"]!).Where(x => ((string)x["employees"]!).Split(", ").Contains(user.Name) || (string?)x["tester"] == user.Name).ToList();
        return new Obj
        {
            ["user"] = new Obj
            {
                ["id"] = user.Id, ["name"] = user.Name, ["employeeId"] = user.EmployeeId, ["designation"] = user.Designation, ["departmentId"] = user.DepartmentId,
                ["role"] = user.Role, ["status"] = user.Status, ["department"] = user.Department?.Name, ["manager"] = user.Manager?.Name,
                ["dateOfJoining"] = D.Ymd(user.DateOfJoining), ["email"] = user.Email,
            },
            ["from"] = from, ["to"] = to, ["metrics"] = me, ["trend"] = trend,
            ["history"] = updates.Select(u => new Obj
            {
                ["date"] = D.Ymd(u.UpdateDate), ["taskCode"] = u.Task!.Code, ["taskTitle"] = u.Task.Title, ["summary"] = u.Summary, ["workCompleted"] = u.WorkCompleted,
                ["progress"] = u.Progress, ["hours"] = (double)u.HoursSpent, ["status"] = st.Label(u.Status), ["blockers"] = u.Blockers, ["nextDayPlan"] = u.NextDayPlan,
            }).ToList(),
            ["tasks"] = myTasks, ["daily"] = period["trend"],
        };
    }

    /// <summary>Delay analysis: tasks completed late in the period, or open and overdue at the end of the period.</summary>
    public static async Task<Obj> Delay(AppDb db, string fromS, string toS, Filter? filter = null)
    {
        filter ??= new();
        var from = D.Parse(fromS)!.Value; var to = D.Parse(toS)!.Value;
        var st = await Statuses.Get(db);
        var tasks = await Universe(db, filter);
        var statusAt = await StatusResolver(db, tasks, st);
        var testerAt = await TesterResolver(db);
        var ups = await db.TaskUpdates.AsNoTracking().Where(u => u.Blockers != null || u.BlockerType != null).OrderByDescending(u => u.CreatedAt)
            .Select(u => new { u.TaskId, u.Blockers, u.BlockerType }).ToListAsync();
        var deadlineLogs = await db.AuditLogs.AsNoTracking().Where(l => l.EntityType == "TASK" && (l.Field == "revisedEndDate" || l.Field == "plannedEndDate") && l.Reason != null)
            .OrderByDescending(l => l.CreatedAt).Select(l => new { l.EntityId, l.Reason }).ToListAsync();
        var un = await db.Users.AsNoTracking().ToDictionaryAsync(u => u.Id, u => u.Name);
        var outRows = new List<Obj>();
        foreach (var t in tasks)
        {
            var s = statusAt(t, to);
            if (s == null) continue;
            var c = st.CatOrNull(s);
            var comp = t.ActualCompletionDate;
            int delay = 0; string? kind = null;
            var dl = TaskLogic.DeadlineOf(t);
            if (c == "DONE" && comp != null && comp >= from && comp <= to)
            {
                delay = t.PlannedEndDate != null ? Math.Max(0, D.Diff(comp.Value, t.PlannedEndDate.Value)) : t.LegacyDelayDays ?? 0;
                kind = "Completed late";
            }
            else if (Statuses.IsOpen(c) && dl != null && dl < to) { delay = D.Diff(to, dl.Value); kind = "Open & overdue"; }
            if (kind == null || delay <= 0) continue;
            var blk = ups.Where(u => u.TaskId == t.Id).ToList();
            var ext = blk.Where(b => b.BlockerType is "CLIENT" or "BANK").Select(b => b.Blockers).ToList();
            if (s == "PENDING_CLIENT") ext.Add(st.Label(s));
            var reason = deadlineLogs.FirstOrDefault(l => l.EntityId == t.Id)?.Reason ?? blk.FirstOrDefault()?.Blockers ?? t.Remarks ?? "";
            var resp = Join(MembersAt(t, to).Select(m => un.GetValueOrDefault(m)));
            outRows.Add(new Obj
            {
                ["taskId"] = t.Id, ["code"] = t.Code, ["legacyTaskId"] = t.LegacyTaskId, ["title"] = t.Title, ["project"] = t.Project?.Name ?? "", ["kind"] = kind,
                ["responsible"] = resp != "" ? resp : t.LegacyAssigneeName ?? "", ["status"] = TaskLogic.WithTester(t, c, st) && testerAt(t, to) is int tr ? $"{st.Label(s)} ({un.GetValueOrDefault(tr)})" : st.Label(s), ["startDate"] = D.Ymd(t.StartDate),
                ["plannedEndDate"] = D.Ymd(t.PlannedEndDate), ["revisedEndDate"] = D.Ymd(t.RevisedEndDate), ["actualCompletionDate"] = c == "DONE" ? D.Ymd(comp) : null,
                ["delayDays"] = delay, ["reason"] = reason, ["externalDependencies"] = string.Join(" | ", ext.Where(x => !string.IsNullOrEmpty(x)).Distinct()),
            });
        }
        outRows = outRows.OrderByDescending(o => (int)o["delayDays"]!).ToList();
        var byEmployee = new Dictionary<string, (int Count, int Days)>();
        foreach (var o in outRows)
            foreach (var n in ((string)o["responsible"]!).Split(", ", StringSplitOptions.RemoveEmptyEntries))
            {
                var cur = byEmployee.GetValueOrDefault(n);
                byEmployee[n] = (cur.Count + 1, cur.Days + (int)o["delayDays"]!);
            }
        return new Obj
        {
            ["from"] = fromS, ["to"] = toS, ["tasks"] = outRows,
            ["summary"] = new Obj
            {
                ["total"] = outRows.Count, ["completedLate"] = outRows.Count(o => (string)o["kind"]! == "Completed late"),
                ["openOverdue"] = outRows.Count(o => (string)o["kind"]! != "Completed late"),
                ["avgDelay"] = outRows.Count > 0 ? Num.R2(outRows.Average(o => (double)(int)o["delayDays"]!)) : 0.0,
                ["external"] = outRows.Count(o => !string.IsNullOrEmpty((string?)o["externalDependencies"])),
            },
            ["byEmployee"] = byEmployee.Select(kv => new Obj { ["name"] = kv.Key, ["count"] = kv.Value.Count, ["days"] = kv.Value.Days }).OrderByDescending(o => (int)o["days"]!).ToList(),
        };
    }
}

/// <summary>Sorts "TASK-2" before "TASK-10" (like localeCompare with numeric:true).</summary>
public sealed class NaturalComparer : IComparer<string>
{
    public static readonly NaturalComparer Instance = new();
    public int Compare(string? a, string? b)
    {
        a ??= ""; b ??= "";
        int i = 0, j = 0;
        while (i < a.Length && j < b.Length)
        {
            if (char.IsDigit(a[i]) && char.IsDigit(b[j]))
            {
                int si = i, sj = j;
                while (i < a.Length && char.IsDigit(a[i])) i++;
                while (j < b.Length && char.IsDigit(b[j])) j++;
                var na = a[si..i].TrimStart('0'); var nb = b[sj..j].TrimStart('0');
                if (na.Length != nb.Length) return na.Length.CompareTo(nb.Length);
                var c = string.CompareOrdinal(na, nb); if (c != 0) return c;
            }
            else
            {
                var c = char.ToLowerInvariant(a[i]).CompareTo(char.ToLowerInvariant(b[j]));
                if (c != 0) return c;
                i++; j++;
            }
        }
        return (a.Length - i).CompareTo(b.Length - j);
    }
}
