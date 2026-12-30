using System.Globalization;
using ClosedXML.Excel;
using PdfSharp.Drawing;
using PdfSharp.Pdf;

namespace ProHorizon.TaskPortal.Services;

// ============================================================ EXCEL ============================================================
public record XCol(string Header, string Key, double Width = 16, string? Type = null);

public static class Xl
{
    const string Brand = "1E293B", Light = "EEF2FF";
    public const string XlsxMime = "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet";

    public static async Task<(XLWorkbook Wb, PortalSettings S)> New(AppDb db)
    {
        var s = await Cfg.Get(db);
        var wb = new XLWorkbook();
        wb.Author = s.CompanyName;
        wb.FullCalculationOnLoad = true;
        return (wb, s);
    }
    public static IResult Send(XLWorkbook wb, string filename)
    {
        using var ms = new MemoryStream();
        wb.SaveAs(ms);
        wb.Dispose();
        return Results.File(ms.ToArray(), XlsxMime, filename);
    }

    static void StyleHeader(IXLRow row, int cols)
    {
        for (var c = 1; c <= cols; c++)
        {
            var cell = row.Cell(c);
            cell.Style.Font.Bold = true; cell.Style.Font.FontColor = XLColor.White;
            cell.Style.Fill.BackgroundColor = XLColor.FromHtml("#" + Brand);
            cell.Style.Alignment.Vertical = XLAlignmentVerticalValues.Center; cell.Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center; cell.Style.Alignment.WrapText = true;
            cell.Style.Border.OutsideBorder = XLBorderStyleValues.Thin;
        }
        row.Height = 30;
    }
    static void Title(IXLWorksheet ws, string title, string subtitle, int span)
    {
        ws.Range(1, 1, 1, span).Merge(); ws.Cell(1, 1).Value = title;
        ws.Cell(1, 1).Style.Font.Bold = true; ws.Cell(1, 1).Style.Font.FontSize = 14; ws.Cell(1, 1).Style.Font.FontColor = XLColor.FromHtml("#" + Brand);
        ws.Range(2, 1, 2, span).Merge(); ws.Cell(2, 1).Value = subtitle;
        ws.Cell(2, 1).Style.Font.Italic = true; ws.Cell(2, 1).Style.Font.FontSize = 10; ws.Cell(2, 1).Style.Font.FontColor = XLColor.FromHtml("#64748B");
    }
    public static void Set(IXLCell cell, object? v, string? type = null)
    {
        if (v is JsonNode jn) v = jn.ToJsonString();
        if (type == "date") { var d = v is DateOnly dd ? dd : D.Parse(v?.ToString()); if (d != null) { cell.Value = d.Value.ToDateTime(TimeOnly.MinValue); cell.Style.DateFormat.Format = "dd-mmm-yyyy"; } return; }
        double? num = v switch { int i => i, long l => l, double x => x, decimal m => (double)m, float f => f, _ => null };
        if (type == "pct" && num != null) num /= 100;
        if (num != null) { cell.Value = num.Value; return; }
        switch (v)
        {
            case null: return;
            case bool b: cell.Value = b; return;
            case string s: cell.Value = s.Length > 32000 ? s[..32000] : s; return;
            case DateTime dt: cell.Value = TimeZoneInfo.ConvertTimeFromUtc(DateTime.SpecifyKind(dt, DateTimeKind.Utc), AppConfig.Tz); cell.Style.DateFormat.Format = "dd-mmm-yyyy hh:mm"; return;
            default: cell.Value = v.ToString(); return;
        }
    }

    /// <summary>Formatted data sheet with optional title rows and a totals row.</summary>
    public static IXLWorksheet Table(XLWorkbook wb, string name, IList<XCol> cols, IList<Obj> rows, string? title = null, string? subtitle = null, Dictionary<string, string>? totals = null)
    {
        var ws = wb.Worksheets.Add(name.Length > 31 ? name[..31] : name);
        var start = 1;
        if (title != null) { Title(ws, title, subtitle ?? "", cols.Count); start = 4; }
        for (var i = 0; i < cols.Count; i++) ws.Column(i + 1).Width = cols[i].Width;
        var hdr = ws.Row(start);
        for (var i = 0; i < cols.Count; i++) hdr.Cell(i + 1).Value = cols[i].Header;
        StyleHeader(hdr, cols.Count);
        for (var r = 0; r < rows.Count; r++)
        {
            var row = ws.Row(start + 1 + r);
            for (var c = 0; c < cols.Count; c++)
            {
                var col = cols[c]; var cell = row.Cell(c + 1);
                Set(cell, rows[r].GetValueOrDefault(col.Key), col.Type);
                if (col.Type == "hours") cell.Style.NumberFormat.Format = "0.00";
                if (col.Type == "pct") cell.Style.NumberFormat.Format = "0.0%";
                var isText = col.Type is null or "text";
                cell.Style.Alignment.Vertical = XLAlignmentVerticalValues.Top; cell.Style.Alignment.WrapText = isText;
                cell.Style.Alignment.Horizontal = isText ? XLAlignmentHorizontalValues.Left : XLAlignmentHorizontalValues.Center;
                cell.Style.Border.BottomBorder = XLBorderStyleValues.Hair; cell.Style.Border.BottomBorderColor = XLColor.FromHtml("#CBD5E1");
                if (r % 2 == 1) cell.Style.Fill.BackgroundColor = XLColor.FromHtml("#F8FAFC");
            }
        }
        ws.SheetView.FreezeRows(start);
        if (rows.Count > 0) ws.Range(start, 1, start + rows.Count, cols.Count).SetAutoFilter();
        if (totals != null && rows.Count > 0)
        {
            var tr = ws.Row(start + rows.Count + 1);
            for (var c = 0; c < cols.Count; c++)
            {
                var L = XLHelper.GetColumnLetterFromNumber(c + 1); var rng = $"{L}{start + 1}:{L}{start + rows.Count}";
                var cell = tr.Cell(c + 1);
                if (c == 0) cell.Value = "TOTAL / AVERAGE";
                else if (totals.TryGetValue(cols[c].Key, out var kind))
                    cell.FormulaA1 = kind switch { "sum" => $"SUBTOTAL(9,{rng})", "avg" => $"IFERROR(SUBTOTAL(1,{rng}),\"\")", _ => $"SUBTOTAL(3,{rng})" };
                if (cols[c].Type == "hours") cell.Style.NumberFormat.Format = "0.00";
                if (cols[c].Type == "pct") cell.Style.NumberFormat.Format = "0.0%";
                cell.Style.Font.Bold = true; cell.Style.Fill.BackgroundColor = XLColor.FromHtml("#" + Light);
            }
        }
        return ws;
    }

    public static IXLWorksheet KeyValue(XLWorkbook wb, string name, string title, string subtitle, IList<(string K, object? V, string? Fmt)> pairs)
    {
        var ws = wb.Worksheets.Add(name);
        Title(ws, title, subtitle, 2);
        ws.Column(1).Width = 38; ws.Column(2).Width = 22;
        ws.Cell(4, 1).Value = "Metric"; ws.Cell(4, 2).Value = "Value"; StyleHeader(ws.Row(4), 2);
        for (var i = 0; i < pairs.Count; i++)
        {
            var (k, v, f) = pairs[i];
            ws.Cell(5 + i, 1).Value = k; ws.Cell(5 + i, 1).Style.Font.Bold = true;
            var cell = ws.Cell(5 + i, 2);
            if (v is string formula && formula.StartsWith("=")) cell.FormulaA1 = formula[1..]; else Set(cell, v);
            cell.Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;
            if (f != null) cell.Style.NumberFormat.Format = f;
        }
        return ws;
    }

    static double Dbl(object? v) => v switch { null => 0, int i => i, double d => d, decimal m => (double)m, _ => double.TryParse(v.ToString(), NumberStyles.Float, CultureInfo.InvariantCulture, out var x) ? x : 0 };
    static object Pct(object? v) => v == null ? "n/a" : Dbl(v) / 100;

    public static string EmployeeNames(Obj t)
    {
        var names = new List<string?> { (t["assignee"] as Obj)?["name"] as string ?? t["legacyAssigneeName"] as string };
        if (t.GetValueOrDefault("members") is System.Collections.IEnumerable ms)
            foreach (var m in ms) names.Add(m.GetType().GetProperty("name")?.GetValue(m) as string);
        return string.Join(" / ", names.Where(n => !string.IsNullOrEmpty(n)));
    }

    /// <summary>Task register in the original Excel layout. Delay and effort variance are live formulas, like the source file.</summary>
    public static async Task<XLWorkbook> Tasks(AppDb db, List<Obj> tasks, string title = "Task Report", string subtitle = "")
    {
        var (wb, s) = await New(db);
        var cols = new List<XCol>
        {
            new("Task ID", "code", 16), new("Legacy ID", "legacyTaskId", 12), new("Developer Name", "employee", 24), new("Task Name / Description", "title", 48),
            new("Project", "projectName", 18), new("Priority", "priority", 11, "center"), new("Status", "statusLabel", 18),
            new("Start Date", "startDate", 13, "date"), new("Planned End Date", "plannedEndDate", 13, "date"), new("Estimated Hours", "estimatedHours", 11, "hours"),
            new("Revised Date", "revisedEndDate", 13, "date"), new("Actual Closing Date", "actualCompletionDate", 13, "date"), new("Actual Hours Spent", "actualHours", 11, "hours"),
            new("Delay (Days)", "delayDays", 9, "number"), new("Effort Variance %", "effortVariancePct", 11, "pct"), new("Completion %", "progress", 11, "pct"), new("Remarks", "remarksText", 48), new("Tester", "testerName", 24), new("Test Result", "testResult", 12, "center"),   // at the end: formulas below use fixed columns
        };
        var rows = tasks.Select(t => new Obj(t)
        {
            ["employee"] = EmployeeNames(t), ["testerName"] = (t.GetValueOrDefault("tester") as Obj)?["name"] ?? "", ["projectName"] = (t["project"] as Obj)?["name"] ?? "",
            ["remarksText"] = (t.GetValueOrDefault("latestRemark") as string) ?? (t["remarks"] as string) ?? "",
        }).ToList();
        var ws = Table(wb, "Tasks", cols, rows, $"{s.CompanyName} – {title}", subtitle != "" ? subtitle : $"Generated {D.NowDisplay()}",
            new() { ["estimatedHours"] = "sum", ["actualHours"] = "sum", ["delayDays"] = "avg", ["code"] = "count" });
        for (var i = 0; i < rows.Count; i++)
        {
            var r = rows[i]; var rn = 5 + i;
            if (r["actualCompletionDate"] != null && r["plannedEndDate"] != null) ws.Cell($"N{rn}").FormulaA1 = $"IF(OR(I{rn}=\"\",L{rn}=\"\"),\"\",MAX(0,L{rn}-I{rn}))";
            if (r["estimatedHours"] is double e && e != 0 && Dbl(r["actualHours"]) != 0) ws.Cell($"O{rn}").FormulaA1 = $"IF(OR(J{rn}=\"\",J{rn}=0,M{rn}=\"\"),\"\",(M{rn}-J{rn})/J{rn})";
        }
        // Summary sheet with formulas over the Tasks sheet
        var n = rows.Count; string Rng(string col) => $"Tasks!${col}$5:${col}${4 + Math.Max(n, 1)}";
        var lines = new List<(string, object?, string?)> { ("Total Tasks", $"=COUNTA({Rng("A")})", null) };
        foreach (var l in rows.Select(r => r["statusLabel"] as string).Distinct()) lines.Add(($"Status: {l}", $"=COUNTIF({Rng("G")},\"{l?.Replace("\"", "\"\"")}\")", null));
        lines.Add(("Overdue (open, past deadline)", rows.Count(r => r["isOverdue"] is true), null));
        lines.Add(("Total Estimated Hours", $"=SUM({Rng("J")})", "0.00"));
        lines.Add(("Total Actual Hours", $"=SUM({Rng("M")})", "0.00"));
        lines.Add(("Average Delay (Days)", $"=IFERROR(AVERAGE({Rng("N")}),0)", "0.0"));
        lines.Add(("Hours per working day (setting)", s.HoursPerDay, null));
        KeyValue(wb, "Summary", $"{title} – Summary", $"{n} tasks", lines);
        // By employee
        var emp = rows.GroupBy(r => (r["assignee"] as Obj)?["name"] as string ?? r["legacyAssigneeName"] as string ?? "Unassigned").Select(g => new Obj
        {
            ["name"] = g.Key, ["total"] = g.Count(), ["completed"] = g.Count(r => (string?)r["statusCategory"] == "DONE"),
            ["open"] = g.Count(r => (string?)r["statusCategory"] is not ("DONE" or "CLOSED")), ["overdue"] = g.Count(r => r["isOverdue"] is true),
            ["est"] = g.Sum(r => Dbl(r["estimatedHours"])), ["act"] = g.Sum(r => Dbl(r["actualHours"])),
        }).ToList();
        Table(wb, "By Employee", new List<XCol> { new("Employee", "name", 26), new("Total", "total", 16, "number"), new("Completed", "completed", 16, "number"), new("Open", "open", 16, "number"), new("Overdue", "overdue", 16, "number"), new("Est. Hours", "est", 16, "hours"), new("Actual Hours", "act", 16, "hours") },
            emp, totals: new() { ["total"] = "sum", ["completed"] = "sum", ["open"] = "sum", ["overdue"] = "sum", ["est"] = "sum", ["act"] = "sum" });
        return wb;
    }

    static List<Obj> L(object? o) => o as List<Obj> ?? new();

    public static async Task<XLWorkbook> Daily(AppDb db, Obj rep)
    {
        var (wb, s) = await New(db);
        var sub = $"Report date: {rep["prettyDate"]} · Generated {D.NowDisplay()}";
        var m = (Obj)rep["summary"]!;
        KeyValue(wb, "Management Summary", $"{s.CompanyName} – Daily Task Report", sub, new List<(string, object?, string?)>
        {
            ("Total Active Employees", m["totalActiveEmployees"], null), ("Employees who submitted updates", m["employeesReported"], null), ("Tasks Assigned Today", m["totalTasksAssigned"], null),
            ("Tasks Completed Today", m["completedToday"], null), ("Tasks In Progress", m["inProgress"], null), ("Tasks Under Review", m["underReview"], null), ("Testing Pending", m["testingPending"], null), ("Hosting Pending", m["hostingPending"], null), ("Pending Tasks", m["pending"], null),
            ("On Hold", m["onHold"], null), ("Overdue Tasks", m["overdue"], null), ("Total Working Hours", m["totalHours"], "0.00"),
            ("Overall Completion % (avg progress of active tasks)", Dbl(m["overallCompletionPct"]) / 100, "0%"),
        });
        var emps = L(rep["employees"]).Select(e => new Obj(e)
        {
            ["summaryText"] = L(e["workSummary"]).Count > 0 ? string.Join("\n", L(e["workSummary"]).Select(w => $"{w["taskCode"]}: {w["summary"]} ({w["progress"]}%, {Dbl(w["hours"]).ToString(CultureInfo.InvariantCulture)}h)")) : ((int)e["totalAssigned"]! > 0 ? "No update submitted" : ""),
            ["blockerText"] = string.Join("\n", L(e["blockers"]).Select(b => $"{b["taskCode"]}: {b["blocker"]}")),
            ["nextText"] = string.Join("\n", L(e["nextDay"]).Select(x => $"{x["taskCode"]}: {x["plan"]}")),
        }).ToList();
        Table(wb, "Employee-wise", new List<XCol>
        {
            new("Employee Name", "name", 24), new("Designation", "designation", 18), new("Total Assigned", "totalAssigned", 10, "number"), new("Completed Today", "completedToday", 10, "number"),
            new("In Progress", "inProgress", 10, "number"), new("Under Review", "underReview", 10, "number"), new("Testing Pending", "testingPending", 9, "number"), new("Hosting Pending", "hostingPending", 9, "number"), new("Pending", "pending", 10, "number"), new("On Hold", "onHold", 9, "number"),
            new("Overdue", "overdue", 9, "number"), new("Hours Spent", "hours", 9, "hours"), new("Daily Work Summary", "summaryText", 60), new("Blockers / Dependencies", "blockerText", 40), new("Next-Day Plan", "nextText", 40),
        }, emps, "Employee-wise Report", sub, new() { ["totalAssigned"] = "sum", ["completedToday"] = "sum", ["inProgress"] = "sum", ["underReview"] = "sum", ["testingPending"] = "sum", ["hostingPending"] = "sum", ["pending"] = "sum", ["onHold"] = "sum", ["overdue"] = "sum", ["hours"] = "sum" });
        Table(wb, "Task-wise", new List<XCol>
        {
            new("Task ID", "code", 14), new("Employee Name", "employees", 24), new("Task Description", "title", 44), new("Status", "status", 16), new("Planned End Date", "plannedEndDate", 13, "date"),
            new("Revised Date", "revisedEndDate", 13, "date"), new("Actual Completion Date", "actualCompletionDate", 13, "date"), new("Today's Progress", "todayProgress", 50),
            new("Completion %", "progress", 10, "pct"), new("Hours Spent Today", "hoursToday", 10, "hours"), new("Delay (Days)", "delayDays", 9, "number"), new("Remarks", "remarks", 40),
        }, L(rep["tasks"]), "Task-wise Report", sub, new() { ["hoursToday"] = "sum", ["code"] = "count" });
        Table(wb, "Testing Pending", new List<XCol> { new("Task ID", "code", 14), new("Task", "title", 44), new("Tester", "tester", 24), new("Developer", "employees", 24), new("Deadline", "deadline", 13, "date") },
            L(rep["testingPending"]), "Testing Pending", sub);
        Table(wb, "Hosting Pending", new List<XCol> { new("Task ID", "code", 14), new("Task", "title", 44), new("Tester", "tester", 24), new("Developer", "employees", 24), new("Deadline", "deadline", 13, "date") },
            L(rep["hostingPending"]), "Hosting Pending", sub);
        Table(wb, "Pending & Blockers", new List<XCol> { new("Task ID", "code", 14), new("Task", "title", 44), new("Employee", "employees", 24), new("Status", "status", 18), new("Deadline", "deadline", 13, "date"), new("Reason / Blocker", "reason", 50) },
            L(rep["pending"]), "Pending Tasks & Reasons", sub);
        Table(wb, "Delayed", new List<XCol> { new("Task ID", "code", 14), new("Task", "title", 44), new("Employee", "employees", 24), new("Status", "status", 18), new("Deadline", "deadline", 13, "date"), new("Delay (Days)", "delayDays", 10, "number") },
            L(rep["delayed"]), "Delayed Tasks", sub);
        Table(wb, "Tomorrow's Plan", new List<XCol> { new("Employee", "employee", 24), new("Task ID", "taskCode", 14), new("Planned Activity", "plan", 70) }, L(rep["tomorrow"]), "Tomorrow's Planned Activities", sub);
        return wb;
    }

    static readonly List<XCol> EmpCols = new()
    {
        new("Employee", "name", 24), new("Department", "department", 16), new("Assigned", "assigned", 9, "number"), new("Active in Period", "activeInPeriod", 9, "number"),
        new("Completed", "completed", 10, "number"), new("In Progress", "inProgress", 9, "number"), new("Under Review", "underReview", 9, "number"), new("Testing Pending", "testingPending", 9, "number"), new("Hosting Pending", "hostingPending", 9, "number"), new("Pending", "pending", 9, "number"), new("Overdue", "overdue", 9, "number"),
        new("Cancelled", "cancelled", 9, "number"), new("On-time Completion %", "onTimeRate", 11, "pct"), new("Task Completion Rate %", "completionRate", 11, "pct"),
        new("Schedule Adherence %", "scheduleAdherence", 11, "pct"), new("Avg Completion (days)", "avgCompletionDays", 11, "hours"), new("Est. Hours (completed)", "estimatedHours", 11, "hours"),
        new("Actual Hours (completed)", "actualHours", 11, "hours"), new("Effort Variance %", "effortVariancePct", 11, "pct"), new("Hours Logged in Period", "hoursLogged", 11, "hours"),
    };
    static readonly List<XCol> PeriodTaskCols = new()
    {
        new("Task ID", "code", 16), new("Legacy ID", "legacyTaskId", 11), new("Employee", "employees", 24), new("Task", "title", 44), new("Project", "project", 16), new("Status", "status", 16),
        new("Start Date", "startDate", 13, "date"), new("Planned End", "plannedEndDate", 13, "date"), new("Revised Date", "revisedEndDate", 13, "date"), new("Actual Closing", "actualCompletionDate", 13, "date"),
        new("Est. Hours", "estimatedHours", 10, "hours"), new("Actual Hours", "actualHours", 10, "hours"), new("Delay (Days)", "delayDays", 9, "number"), new("Remarks", "remarks", 40),
    };

    public static async Task<XLWorkbook> Period(AppDb db, Obj rep, string title)
    {
        var (wb, s) = await New(db);
        var sub = $"Period: {D.Short((string)rep["from"]!)} – {D.Short((string)rep["to"]!)}";
        var m = (Obj)rep["summary"]!;
        KeyValue(wb, "Summary", $"{s.CompanyName} – {title}", sub, new List<(string, object?, string?)>
        {
            ("Tasks assigned in period", m["assigned"], null), ("Tasks active in period", m["activeInPeriod"], null), ("Completed", m["completed"], null), ("In progress (end of period)", m["inProgress"], null), ("Under review (end of period)", m["underReview"], null), ("Testing pending (end of period)", m["testingPending"], null), ("Hosting pending (end of period)", m["hostingPending"], null),
            ("Pending (end of period)", m["pending"], null), ("Overdue (end of period)", m["overdue"], null), ("Completed late", m["delayedCompletions"], null),
            ("On-time completion rate", Pct(m["onTimeRate"]), "0.0%"), ("Task completion rate", Pct(m["completionRate"]), "0.0%"), ("Schedule adherence", Pct(m["scheduleAdherence"]), "0.0%"),
            ("Effort variance (completed tasks)", Pct(m["effortVariancePct"]), "0.0%"), ("Estimated hours (completed tasks)", m["estimatedHours"], "0.00"),
            ("Actual hours (completed tasks)", m["actualHours"], "0.00"), ("Hours logged in period", m["hoursLogged"], "0.00"), ("Average completion time (days)", m["avgCompletionDays"] ?? "n/a", "0.0"),
        });
        Table(wb, "Employee Performance", EmpCols, L(rep["employees"]), "Employee Performance", sub, new() { ["assigned"] = "sum", ["activeInPeriod"] = "sum", ["completed"] = "sum", ["inProgress"] = "sum", ["underReview"] = "sum", ["testingPending"] = "sum", ["hostingPending"] = "sum", ["pending"] = "sum", ["overdue"] = "sum", ["cancelled"] = "sum", ["estimatedHours"] = "sum", ["actualHours"] = "sum", ["hoursLogged"] = "sum", ["onTimeRate"] = "avg" });
        Table(wb, "Projects", new List<XCol> { new("Project", "name", 26) }.Concat(EmpCols.Skip(2)).ToList(), L(rep["projects"]), "Project-wise Performance", sub);
        Table(wb, "Daily Trend", new List<XCol> { new("Date", "date", 14, "date"), new("Assigned", "assigned", 16, "number"), new("Completed", "completed", 16, "number"), new("Hours Logged", "hours", 16, "hours") }, L(rep["trend"]), "Daily Trend", sub, new() { ["assigned"] = "sum", ["completed"] = "sum", ["hours"] = "sum" });
        Table(wb, "Tasks", PeriodTaskCols, L(rep["tasks"]), "Task Register", sub, new() { ["estimatedHours"] = "sum", ["actualHours"] = "sum", ["code"] = "count" });
        return wb;
    }

    public static async Task<XLWorkbook> Delay(AppDb db, Obj rep)
    {
        var (wb, s) = await New(db);
        Table(wb, "Delay Analysis", new List<XCol>
        {
            new("Task ID", "code", 16), new("Task", "title", 42), new("Project", "project", 16), new("Type", "kind", 15), new("Responsible Employee", "responsible", 24), new("Status", "status", 16),
            new("Original Planned Date", "plannedEndDate", 13, "date"), new("Revised Date", "revisedEndDate", 13, "date"), new("Actual Closing Date", "actualCompletionDate", 13, "date"),
            new("Delay (Days)", "delayDays", 9, "number"), new("Reason for Delay", "reason", 44), new("External Dependencies", "externalDependencies", 30),
        }, L(rep["tasks"]), $"{s.CompanyName} – Delay Analysis", $"Period: {D.Short((string)rep["from"]!)} – {D.Short((string)rep["to"]!)}", new() { ["delayDays"] = "avg", ["code"] = "count" });
        return wb;
    }

    public static async Task<XLWorkbook> Employee(AppDb db, Obj rep)
    {
        var (wb, s) = await New(db);
        var u = (Obj)rep["user"]!;
        var sub = $"{u["name"]} · {D.Short((string)rep["from"]!)} – {D.Short((string)rep["to"]!)}";
        var m = (Obj)rep["metrics"]!;
        object Z(string k) => m.GetValueOrDefault(k) ?? 0;
        KeyValue(wb, "Performance", $"{s.CompanyName} – Employee Performance", sub, new List<(string, object?, string?)>
        {
            ("Employee", u["name"], null), ("Employee ID", u["employeeId"], null), ("Department", u["department"] ?? "", null), ("Designation", u["designation"] ?? "", null),
            ("Total tasks assigned", Z("assigned"), null), ("Active in period", Z("activeInPeriod"), null), ("Total completed", Z("completed"), null), ("Under review", Z("underReview"), null), ("Testing pending (to be tested by this employee)", Z("testingPending"), null), ("Hosting pending", Z("hostingPending"), null), ("Total pending", Z("pending"), null),
            ("Total overdue", Z("overdue"), null), ("Total cancelled", Z("cancelled"), null), ("On-time completion rate", Pct(m.GetValueOrDefault("onTimeRate")), "0.0%"),
            ("Task completion rate", Pct(m.GetValueOrDefault("completionRate")), "0.0%"), ("Schedule adherence", Pct(m.GetValueOrDefault("scheduleAdherence")), "0.0%"),
            ("Average completion time (days)", m.GetValueOrDefault("avgCompletionDays") ?? "n/a", null), ("Estimated hours (completed)", Z("estimatedHours"), "0.00"),
            ("Actual hours (completed)", Z("actualHours"), "0.00"), ("Effort variance", Pct(m.GetValueOrDefault("effortVariancePct")), "0.0%"), ("Hours logged in period", Z("hoursLogged"), "0.00"),
        });
        Table(wb, "Daily Work History", new List<XCol>
        {
            new("Date", "date", 13, "date"), new("Task ID", "taskCode", 14), new("Task", "taskTitle", 36), new("Summary", "summary", 50), new("Progress %", "progress", 10, "pct"),
            new("Hours", "hours", 9, "hours"), new("Status", "status", 16), new("Blockers", "blockers", 30), new("Next-day plan", "nextDayPlan", 30),
        }, L(rep["history"]), "Daily Work History", sub, new() { ["hours"] = "sum" });
        Table(wb, "Monthly Trend", new List<XCol> { new("Month", "month", 12), new("Completed", "completed", 16, "number"), new("On-time %", "onTimeRate", 16, "pct"), new("Completion Rate %", "completionRate", 16, "pct"), new("Hours Logged", "hours", 16, "hours") }, L(rep["trend"]), "Monthly Productivity Trend", sub);
        Table(wb, "Tasks", PeriodTaskCols, L(rep["tasks"]), "Tasks", sub);
        return wb;
    }
}

// ============================================================ PDF ============================================================
public record PCol(string Header, Func<Obj, object?> Value, double Width = 1, string Align = "left", bool Bold = false, Func<Obj, string>? Color = null);
public record Kpi(string Label, object? Value, string? Color = null);

/// <summary>Branded A4 landscape report (dark header, KPI boxes, zebra tables, "Page X of Y" footer).</summary>
public sealed class Pdf
{
    const string Brand = "#1E293B", Accent = "#4F46E5";
    readonly PdfDocument doc = new();
    PdfPage page = null!;
    XGraphics g = null!;
    readonly string title, subtitle, company;
    public double Y;
    const double Ml = 36, Mr = 36, Mb = 50;
    double W => page.Width.Point - Ml - Mr;
    double H => page.Height.Point;

    public static async Task<Pdf> For(AppDb db, string title, string subtitle) => new(title, subtitle, (await Cfg.Get(db)).CompanyName);

    Pdf(string title, string subtitle, string company)
    {
        PdfFonts.EnsureConfigured();
        this.title = title; this.subtitle = subtitle; this.company = company;
        doc.Info.Title = title; doc.Info.Author = company;
        AddPage();
    }

    static XColor C(string hex) => XColor.FromArgb(int.Parse("FF" + hex.TrimStart('#'), NumberStyles.HexNumber));
    static XFont F(double size, bool bold = false, bool italic = false) => new("Arial", size, bold ? XFontStyleEx.Bold : italic ? XFontStyleEx.Italic : XFontStyleEx.Regular);

    void AddPage()
    {
        g?.Dispose();
        page = doc.AddPage();
        page.Size = PdfSharp.PageSize.A4;
        page.Orientation = PdfSharp.PageOrientation.Landscape;
        g = XGraphics.FromPdfPage(page);
        Header();
    }
    void Header()
    {
        g.DrawRectangle(new XSolidBrush(C(Brand)), 0, 0, page.Width.Point, 64);
        Text(company, F(15, true), C("#FFFFFF"), Ml, 14, W * 0.6);
        Text(title, F(10), C("#C7D2FE"), Ml, 36, W * 0.6);
        Text($"Generated: {D.NowDisplay()}", F(8), C("#CBD5E1"), Ml, 18, W, "right");
        if (!string.IsNullOrEmpty(subtitle)) Text(subtitle, F(9), C("#FFFFFF"), Ml, 34, W, "right");
        Y = 80;
    }
    void Ensure(double h) { if (Y + h > H - Mb) AddPage(); }

    /// <summary>Word-wrap text to the width; honours line breaks.</summary>
    List<string> Wrap(string text, XFont font, double width)
    {
        var lines = new List<string>();
        foreach (var para in (text ?? "").Replace("\r", "").Split('\n'))
        {
            var words = para.Split(' ');
            var cur = "";
            foreach (var w0 in words)
            {
                var w = w0;
                var trial = cur.Length == 0 ? w : cur + " " + w;
                if (g.MeasureString(trial, font).Width <= width) { cur = trial; continue; }
                if (cur.Length > 0) { lines.Add(cur); cur = ""; }
                while (g.MeasureString(w, font).Width > width && w.Length > 1)  // break very long words
                {
                    var n = w.Length - 1;
                    while (n > 1 && g.MeasureString(w[..n], font).Width > width) n--;
                    lines.Add(w[..n]); w = w[n..];
                }
                cur = w;
            }
            lines.Add(cur);
        }
        return lines;
    }
    double LineH(XFont f) => f.Size * 1.18;
    double TextHeight(string text, XFont f, double width) => Wrap(text, f, width).Count * LineH(f);
    void Text(string text, XFont f, XColor color, double x, double y, double width, string align = "left")
    {
        var brush = new XSolidBrush(color);
        foreach (var line in Wrap(text, f, width))
        {
            var lw = g.MeasureString(line, f).Width;
            var lx = align == "right" ? x + width - lw : align == "center" ? x + (width - lw) / 2 : x;
            g.DrawString(line, f, brush, lx, y + f.Size, XStringFormats.BaseLineLeft);
            y += LineH(f);
        }
    }

    public void Section(string t)
    {
        Ensure(40);
        Y += 5;
        var f = F(11.5, true);
        Text(t, f, C(Accent), Ml, Y, W);
        Y += LineH(f) + 2;
        g.DrawLine(new XPen(C("#C7D2FE"), 0.6), Ml, Y, Ml + W, Y);
        Y += 8;
    }
    public void Para(string t, double size = 9, bool bold = false, string color = "#334155")
    {
        Ensure(20);
        var f = F(size, bold);
        Text(t, f, C(color), Ml, Y, W);
        Y += TextHeight(t, f, W) + 4;
    }
    public void Kpis(IList<Kpi> items)
    {
        var per = Math.Min(items.Count, 6); const double gap = 8, h = 46;
        var w = (W - gap * (per - 1)) / per;
        for (var i = 0; i < items.Count; i += per)
        {
            Ensure(h + 10);
            var y = Y;
            foreach (var (k, j) in items.Skip(i).Take(per).Select((k, j) => (k, j)))
            {
                var x = Ml + j * (w + gap);
                g.DrawRoundedRectangle(new XPen(C("#E2E8F0"), 0.8), new XSolidBrush(C("#F8FAFC")), x, y, w, h, 10, 10);
                Text(k.Label.ToUpperInvariant(), F(7.5), C("#64748B"), x + 8, y + 7, w - 16);
                Text(Fmt(k.Value) is var v && v != "" ? v : "—", F(16, true), C(k.Color ?? "#0F172A"), x + 8, y + 21, w - 16);
            }
            Y = y + h + 10;
        }
    }
    static string Fmt(object? v) => v switch
    {
        null => "",
        double d => d.ToString("0.##", CultureInfo.InvariantCulture),
        decimal m => m.ToString("0.##", CultureInfo.InvariantCulture),
        DateOnly d => D.Short(D.Ymd(d)),
        bool b => b ? "Yes" : "No",
        _ => v.ToString() ?? "",
    };

    public void Table(IList<PCol> cols, IList<Obj> rows, double fontSize = 7.8, bool zebra = true)
    {
        var total = cols.Sum(c => c.Width);
        var ws = cols.Select(c => c.Width / total * W).ToArray();
        const double pad = 4;
        var hf = F(fontSize, true);
        void Head()
        {
            var hh = cols.Select((c, i) => TextHeight(c.Header, hf, ws[i] - pad * 2)).Max() + pad * 2;
            Ensure(hh + 16);
            g.DrawRectangle(new XSolidBrush(C(Brand)), Ml, Y, W, hh);
            var x = Ml;
            for (var i = 0; i < cols.Count; i++) { Text(cols[i].Header, hf, C("#FFFFFF"), x + pad, Y + pad, ws[i] - pad * 2, cols[i].Align); x += ws[i]; }
            Y += hh;
        }
        Head();
        if (rows.Count == 0) { Text("No records.", F(8.5, italic: true), C("#64748B"), Ml + pad, Y + 4, W); Y += 16; return; }
        for (var ri = 0; ri < rows.Count; ri++)
        {
            var r = rows[ri];
            var vals = cols.Select(c => Fmt(c.Value(r))).ToArray();
            var fonts = cols.Select(c => F(fontSize, c.Bold)).ToArray();
            var rh = vals.Select((v, i) => TextHeight(v, fonts[i], ws[i] - pad * 2)).Max() + pad * 2;
            if (Y + rh > H - Mb) { AddPage(); Head(); }
            if (zebra && ri % 2 == 1) g.DrawRectangle(new XSolidBrush(C("#F1F5F9")), Ml, Y, W, rh);
            var x = Ml;
            for (var i = 0; i < cols.Count; i++) { Text(vals[i], fonts[i], C(cols[i].Color?.Invoke(r) ?? "#1E293B"), x + pad, Y + pad, ws[i] - pad * 2, cols[i].Align); x += ws[i]; }
            g.DrawLine(new XPen(C("#E2E8F0"), 0.3), Ml, Y + rh, Ml + W, Y + rh);
            Y += rh;
        }
        Y += 6;
    }

    public IResult Send(string filename) => Results.File(Bytes(), "application/pdf", filename);

    /// <summary>Finishes the document (page footers) and returns the PDF file content.</summary>
    public byte[] Bytes()
    {
        g.Dispose();
        var count = doc.PageCount;
        for (var i = 0; i < count; i++)
        {
            page = doc.Pages[i];
            using var pg = XGraphics.FromPdfPage(page, XGraphicsPdfPageOptions.Append);
            g = pg;
            var y = H - 32; var f = F(7.5);
            Text($"{company} · {title} · Confidential – internal use only", f, C("#94A3B8"), Ml, y, W * 0.75);
            Text($"Page {i + 1} of {count}", f, C("#94A3B8"), Ml, y, W, "right");
        }
        using var ms = new MemoryStream();
        doc.Save(ms, false);
        doc.Dispose();
        return ms.ToArray();
    }
}
