using System.Globalization;
using System.Text.RegularExpressions;
using ClosedXML.Excel;

namespace ProHorizon.TaskPortal.Services;

public class ImportRow
{
    public int RowNum { get; set; }
    public string? LegacyTaskId { get; set; }
    public string? DeveloperRaw { get; set; }
    public string? TitleRaw { get; set; }
    public string? StatusRaw { get; set; }
    public string? StartDate { get; set; }
    public string? PlannedEndDate { get; set; }
    public double? EstimatedHours { get; set; }
    public string? RevisedEndDate { get; set; }
    public string? ActualCompletionDate { get; set; }
    public double? ActualHours { get; set; }
    public double? DelayDays { get; set; }
    public double? Productivity { get; set; }
    public string? Remarks { get; set; }
    public List<string> Names { get; set; } = new();
    public string Status { get; set; } = "TBD";
    public bool Duplicate { get; set; }
    public string Title { get; set; } = "";
    public string? Description { get; set; }
    public int? ProjectId { get; set; }
    public string? ProjectName { get; set; }
    public string? Code { get; set; }
    public List<string> Issues { get; set; } = new();
    public List<string> Warnings { get; set; } = new();
}
public class ImportSheet
{
    public string Name { get; set; } = "";
    public string Key { get; set; } = "";
    public string Prefix { get; set; } = "";
    public string Label { get; set; } = "";
    public int Total { get; set; }
    public int Duplicates { get; set; }
    public List<ImportRow> Rows { get; set; } = new();
}
public class ImportName
{
    public string Raw { get; set; } = "";
    public int Count { get; set; }
    public int? UserId { get; set; }
    public string Match { get; set; } = "none";
}
public class ImportPreview
{
    public List<ImportSheet> Sheets { get; set; } = new();
    public List<ImportName> Names { get; set; } = new();
}

/// <summary>Excel migration of "Developer_Task_Report.xlsx" style workbooks (one sheet per month).</summary>
public static class ImportService
{
    static readonly Dictionary<string, string[]> Headers = new()
    {
        ["taskId"] = new[] { "task id" }, ["developer"] = new[] { "developer name", "developer", "employee name", "assigned to" },
        ["title"] = new[] { "task name / description", "task name", "task description", "description" }, ["status"] = new[] { "status" },
        ["startDate"] = new[] { "start date" }, ["plannedEndDate"] = new[] { "planned end date", "planned end" }, ["estimatedHours"] = new[] { "estimated hours", "estimated hrs" },
        ["revisedEndDate"] = new[] { "revised date", "revised end date" }, ["actualCompletionDate"] = new[] { "actual closing date", "actual completion date" },
        ["actualHours"] = new[] { "actual hours spent", "actual hours" }, ["delayDays"] = new[] { "delay (days)", "delay days", "delay" },
        ["productivity"] = new[] { "productivity %", "productivity" }, ["remarks"] = new[] { "remarks", "remark", "comments" },
    };
    static readonly string[] Months = { "jan", "feb", "mar", "apr", "may", "jun", "jul", "aug", "sep", "oct", "nov", "dec" };
    static readonly Dictionary<string, string> StatusMap = new()
    {
        ["completed"] = "COMPLETED", ["complete"] = "COMPLETED", ["done"] = "COMPLETED", ["closed"] = "COMPLETED",
        ["in progress"] = "IN_PROGRESS", ["inprogress"] = "IN_PROGRESS", ["wip"] = "IN_PROGRESS", ["work in progress"] = "IN_PROGRESS",
        ["pending"] = "PENDING", ["on hold"] = "ON_HOLD", ["hold"] = "ON_HOLD",
        ["pending with bank"] = "PENDING_CLIENT", ["pending with client"] = "PENDING_CLIENT", ["pending with client / bank"] = "PENDING_CLIENT", ["pending with client/bank"] = "PENDING_CLIENT",
        ["pending with internal team"] = "PENDING_INTERNAL", ["pending internal"] = "PENDING_INTERNAL",
        ["under review"] = "UNDER_REVIEW", ["review"] = "UNDER_REVIEW", ["cancelled"] = "CANCELLED", ["canceled"] = "CANCELLED",
        ["not required"] = "NOT_REQUIRED", ["not in scope"] = "NOT_IN_SCOPE", ["tbd"] = "TBD", ["not started"] = "NOT_STARTED",
    };

    static XLCellValue? Val(IXLCell c)
    {
        try
        {
            var v = c.HasFormula ? c.CachedValue : c.Value;
            return v.IsBlank || v.IsError ? (XLCellValue?)null : v;
        }
        catch { return null; }
    }
    static string? Str(IXLCell? c)
    {
        if (c == null) return null;
        var v = Val(c); if (v == null) return null;
        var s = v.Value.IsDateTime ? D.Ymd(DateOnly.FromDateTime(v.Value.GetDateTime())) : v.Value.IsNumber ? v.Value.GetNumber().ToString(CultureInfo.InvariantCulture) : v.Value.ToString(CultureInfo.InvariantCulture);
        s = s.Trim();
        return s == "" ? null : s;
    }
    static double? Num(IXLCell? c)
    {
        if (c == null) return null;
        var v = Val(c); if (v == null) return null;
        if (v.Value.IsNumber) return v.Value.GetNumber();
        return double.TryParse(v.Value.ToString(CultureInfo.InvariantCulture).Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out var n) ? n : null;
    }
    static string? Dt(IXLCell? c)
    {
        if (c == null) return null;
        var v = Val(c); if (v == null) return null;
        if (v.Value.IsDateTime) return D.Ymd(DateOnly.FromDateTime(v.Value.GetDateTime()));
        if (v.Value.IsNumber) { try { return D.Ymd(DateOnly.FromDateTime(DateTime.FromOADate(v.Value.GetNumber()))); } catch { return null; } }
        var s = v.Value.ToString(CultureInfo.InvariantCulture).Trim();
        var m = Regex.Match(s, @"^(\d{1,2})[-/.](\d{1,2})[-/.](\d{4})$");
        if (m.Success) { var r = $"{m.Groups[3].Value}-{m.Groups[2].Value.PadLeft(2, '0')}-{m.Groups[1].Value.PadLeft(2, '0')}"; return D.IsDate(r) ? r : null; }
        var iso = Regex.Match(s, @"^(\d{4})-(\d{2})-(\d{2})");
        return iso.Success && D.IsDate(iso.Value) ? iso.Value : null;
    }

    public static string NormName(string? s)
    {
        var x = (s ?? "").ToLowerInvariant();
        x = Regex.Replace(x, @"\b(sir|mr|ms|mrs|madam)\b", "");
        x = Regex.Replace(x, "[^a-z]", "");
        return x.Replace("reheman", "rehman").Replace("fiaz", "faiz");
    }
    static int Lev(string a, string b)
    {
        var d = new int[a.Length + 1, b.Length + 1];
        for (var i = 0; i <= a.Length; i++) d[i, 0] = i;
        for (var j = 0; j <= b.Length; j++) d[0, j] = j;
        for (var i = 1; i <= a.Length; i++)
            for (var j = 1; j <= b.Length; j++)
                d[i, j] = Math.Min(Math.Min(d[i - 1, j] + 1, d[i, j - 1] + 1), d[i - 1, j - 1] + (a[i - 1] == b[j - 1] ? 0 : 1));
        return d[a.Length, b.Length];
    }
    public static (int? UserId, string Match) MatchUser(string raw, List<User> users)
    {
        var n = NormName(raw);
        if (n == "") return (null, "none");
        var exact = users.FirstOrDefault(u => NormName(u.Name) == n || u.Aliases.Any(a => NormName(a) == n));
        if (exact != null) return (exact.Id, "exact");
        User? best = null; var bestD = 99;
        foreach (var u in users) { var dd = Lev(NormName(u.Name), n); if (dd < bestD) { bestD = dd; best = u; } }
        if (best != null && bestD <= 2) return (best.Id, "fuzzy");
        // first-name match (e.g. "Shiv Prohorizon" -> "Shiv Pratap") is only a suggestion
        var firstRaw = NormName(raw.Trim().Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries).FirstOrDefault());
        var first = users.Where(u => NormName(u.Name.Split(' ')[0]) == firstRaw).ToList();
        if (first.Count == 1) return (first[0].Id, "suggested");
        return (null, "none");
    }

    static (string Key, string Prefix, string Label) SheetKey(string name, List<string> dates)
    {
        var lower = name.ToLowerInvariant();
        var mi = Array.FindIndex(Months, m => lower.Contains(m));
        var year = dates.Select(d => d[..4]).GroupBy(y => y).OrderByDescending(g => g.Count()).Select(g => g.Key).FirstOrDefault() ?? DateTime.Now.Year.ToString();
        int? month = mi >= 0 ? mi : dates.Count > 0 ? int.Parse(dates[0].Substring(5, 2)) - 1 : null;
        if (month == null)
        {
            var px = Regex.Replace(name, "[^A-Za-z0-9]", "");
            return (name.Length > 40 ? name[..40] : name, (px.Length > 6 ? px[..6] : px).ToUpperInvariant(), name);
        }
        var mm = Months[month.Value].ToUpperInvariant();
        return ($"{year}-{month + 1:D2}", $"{mm}{year[2..]}", $"{name} ({mm} {year})");
    }

    /// <summary>Parse a workbook into a preview (nothing is written to tasks).</summary>
    public static async Task<ImportPreview> Parse(AppDb db, Stream file)
    {
        using var wb = new XLWorkbook(file);
        var users = await db.Users.AsNoTracking().ToListAsync();
        var projects = await db.Projects.AsNoTracking().ToListAsync();
        var st = await Statuses.Get(db);
        var preview = new ImportPreview();
        var names = new Dictionary<string, ImportName>();

        foreach (var ws in wb.Worksheets)
        {
            var lastCol = ws.LastColumnUsed()?.ColumnNumber() ?? 0;
            var lastRow = ws.LastRowUsed()?.RowNumber() ?? 0;
            int? hdrRow = null; var colMap = new Dictionary<string, int>();
            for (var i = 1; i <= Math.Min(10, lastRow); i++)
            {
                var vals = Enumerable.Range(1, lastCol).ToDictionary(c => c, c => (Str(ws.Cell(i, c)) ?? "").ToLowerInvariant());
                if (!vals.Values.Contains("task id")) continue;
                foreach (var (k, aliases) in Headers)
                {
                    var hit = vals.FirstOrDefault(kv => aliases.Contains(kv.Value));
                    if (hit.Key > 0) colMap[k] = hit.Key;
                }
                hdrRow = i; break;
            }
            if (hdrRow == null) continue;
            IXLCell? G(int rn, string k) => colMap.TryGetValue(k, out var c) ? ws.Cell(rn, c) : null;
            var rows = new List<ImportRow>();
            for (var rn = hdrRow.Value + 1; rn <= lastRow; rn++)
            {
                var taskId = Str(G(rn, "taskId")); var dev = Str(G(rn, "developer")); var titleRaw = Str(G(rn, "title"));
                if (dev == null && titleRaw == null) continue;   // empty template row
                if (taskId != null && Regex.IsMatch(taskId, "total", RegexOptions.IgnoreCase)) continue;
                rows.Add(new ImportRow
                {
                    RowNum = rn, LegacyTaskId = taskId, DeveloperRaw = dev, TitleRaw = titleRaw, StatusRaw = Str(G(rn, "status")),
                    StartDate = Dt(G(rn, "startDate")), PlannedEndDate = Dt(G(rn, "plannedEndDate")), EstimatedHours = Num(G(rn, "estimatedHours")),
                    RevisedEndDate = Dt(G(rn, "revisedEndDate")), ActualCompletionDate = Dt(G(rn, "actualCompletionDate")), ActualHours = Num(G(rn, "actualHours")),
                    DelayDays = Num(G(rn, "delayDays")), Productivity = Num(G(rn, "productivity")), Remarks = Str(G(rn, "remarks")),
                });
            }
            var dates = rows.Select(r => r.StartDate ?? r.PlannedEndDate).Where(x => x != null).Select(x => x!).ToList();
            var sk = SheetKey(ws.Name, dates);
            var existingIds = (await db.Tasks.Where(t => t.SourceSheet == sk.Key).Select(t => t.LegacyTaskId).ToListAsync()).ToHashSet();
            var seen = new HashSet<string>();
            foreach (var r in rows)
            {
                r.Names = Regex.Split(r.DeveloperRaw ?? "", @"\s*[/,&]\s*|\s+and\s+", RegexOptions.IgnoreCase).Select(s => s.Trim()).Where(s => s != "").ToList();
                foreach (var n in r.Names)
                {
                    if (!names.TryGetValue(n, out var nm)) { var m = MatchUser(n, users); names[n] = nm = new ImportName { Raw = n, UserId = m.UserId, Match = m.Match }; }
                    nm.Count++;
                }
                if (r.Names.Count == 0) r.Issues.Add("No developer name");
                if (r.LegacyTaskId == null) r.Warnings.Add("No Task ID in sheet; a new ID will be generated");
                string? statusKey = null;
                if (r.StatusRaw != null)
                {
                    var sl = r.StatusRaw.ToLowerInvariant().Trim();
                    statusKey = StatusMap.GetValueOrDefault(sl) ?? st.List.FirstOrDefault(s => s.Label.ToLowerInvariant() == sl)?.Key;
                }
                else statusKey = "NOT_STARTED";
                r.Status = statusKey ?? "TBD";
                if (r.StatusRaw != null && statusKey == null) r.Warnings.Add($"Unknown status \"{r.StatusRaw}\" → TBD");
                if (r.StatusRaw == null) r.Warnings.Add("No status → Not Started");
                if (r.ActualCompletionDate != null && r.StatusRaw != null && statusKey != null && st.CatOrNull(statusKey) != "DONE") r.Warnings.Add($"Closing date present but status is \"{r.StatusRaw}\"");
                if (r.StartDate != null && r.PlannedEndDate != null && string.CompareOrdinal(r.PlannedEndDate, r.StartDate) < 0) r.Warnings.Add("Planned end is before start date");
                if (r.DelayDays == null && r.ActualCompletionDate != null && r.PlannedEndDate != null) r.DelayDays = Math.Max(0, D.Diff(D.Parse(r.ActualCompletionDate)!.Value, D.Parse(r.PlannedEndDate)!.Value));
                var dup = r.LegacyTaskId;
                r.Duplicate = dup != null && existingIds.Contains(dup);
                if (dup != null && seen.Contains(dup)) { r.Duplicate = true; r.Warnings.Add("Duplicate Task ID within the sheet"); }
                if (dup != null) seen.Add(dup);
                if (r.Duplicate && dup != null && existingIds.Contains(dup)) r.Warnings.Add("Already imported – will be skipped");
                var t = r.TitleRaw ?? "(untitled)";
                r.Title = t.Length > 180 ? $"{t[..177].Trim()}…" : Regex.Replace(t, @"\s+", " ").Trim();
                r.Description = t.Length > 180 || t.Contains('\n') ? t : null;
                var proj = projects.FirstOrDefault(p => t.ToLowerInvariant().Contains(p.Name.ToLowerInvariant()));
                r.ProjectId = proj?.Id; r.ProjectName = proj?.Name;
                r.Code = r.LegacyTaskId != null ? $"{sk.Prefix}-{r.LegacyTaskId}" : null;
            }
            preview.Sheets.Add(new ImportSheet { Name = ws.Name, Key = sk.Key, Prefix = sk.Prefix, Label = sk.Label, Total = rows.Count, Duplicates = rows.Count(r => r.Duplicate), Rows = rows });
        }
        if (preview.Sheets.Count == 0) throw new InvalidOperationException("No sheet with a \"Task ID\" header was found in this workbook");
        preview.Names = names.Values.OrderByDescending(n => n.Count).ToList();
        return preview;
    }

    public class CommitResult
    {
        public int Created { get; set; }
        public int SkippedDuplicates { get; set; }
        public int SkippedUnmapped { get; set; }
        public int UnmappedImported { get; set; }
        public List<object> Errors { get; set; } = new();
        public Dictionary<string, Dictionary<string, int>> PerSheet { get; set; } = new();
    }

    /// <summary>Commit a preview. mapping: raw developer name → user id (null = leave unassigned).</summary>
    public static async Task<CommitResult> Commit(AppDb db, HttpContext? ctx, User actor, ImportPreview preview, Dictionary<string, int?> mapping, List<string>? sheetKeys, bool skipUnmapped, int? departmentId)
    {
        var res = new CommitResult();
        var valid = (await db.Users.Select(u => u.Id).ToListAsync()).ToHashSet();
        var st = await Statuses.Get(db);
        foreach (var sh in preview.Sheets)
        {
            if (sheetKeys != null && !sheetKeys.Contains(sh.Key)) continue;
            var ps = res.PerSheet[sh.Label] = new() { ["created"] = 0, ["skipped"] = 0 };
            foreach (var r in sh.Rows)
            {
                try
                {
                    if (r.Issues.Count > 0 && r.Names.Count == 0 && r.TitleRaw == null) { ps["skipped"]++; continue; }
                    if (r.LegacyTaskId != null && await db.Tasks.AnyAsync(t => t.SourceSheet == sh.Key && t.LegacyTaskId == r.LegacyTaskId)) { res.SkippedDuplicates++; ps["skipped"]++; continue; }
                    var ids = r.Names.Select(n => mapping.TryGetValue(n, out var m) ? m : preview.Names.FirstOrDefault(x => x.Raw == n)?.UserId).ToList();
                    var mapped = ids.Where(x => x != null && valid.Contains(x.Value)).Select(x => x!.Value).Distinct().ToList();
                    if (mapped.Count == 0 && skipUnmapped) { res.SkippedUnmapped++; ps["skipped"]++; continue; }
                    if (mapped.Count == 0) res.UnmappedImported++;
                    var code = r.Code;
                    if (code == null || await db.Tasks.AnyAsync(t => t.Code == code)) code = await TaskLogic.NextCode(db);
                    var start = D.Parse(r.StartDate);
                    var t = new TaskItem
                    {
                        Code = code, LegacyTaskId = r.LegacyTaskId, SourceSheet = sh.Key, Title = r.Title.Length > 300 ? r.Title[..300] : r.Title, Description = r.Description,
                        ProjectId = r.ProjectId, DepartmentId = departmentId, AssigneeId = mapped.Count > 0 ? mapped[0] : null,
                        LegacyAssigneeName = r.DeveloperRaw?.Length > 300 ? r.DeveloperRaw[..300] : r.DeveloperRaw, CreatedById = actor.Id,
                        StartDate = start, PlannedEndDate = D.Parse(r.PlannedEndDate), RevisedEndDate = D.Parse(r.RevisedEndDate), ActualCompletionDate = D.Parse(r.ActualCompletionDate),
                        EstimatedHours = (decimal?)r.EstimatedHours, LegacyActualHours = (decimal?)r.ActualHours, LegacyDelayDays = r.DelayDays != null ? (int)Math.Round(r.DelayDays.Value, MidpointRounding.AwayFromZero) : null,
                        LegacyProductivity = (decimal?)r.Productivity, Status = r.Status, Progress = st.CatOrNull(r.Status) == "DONE" ? 100 : 0, Remarks = r.Remarks, Priority = "MEDIUM",
                        Tags = new() { "imported", sh.Prefix.ToLowerInvariant() },
                        AcceptedAt = start != null ? D.DayRange(start.Value).Start : null,
                    };
                    db.Tasks.Add(t);
                    await db.SaveChangesAsync();
                    for (var i = 0; i < mapped.Count; i++)
                        db.TaskAssignments.Add(new TaskAssignment { TaskId = t.Id, UserId = mapped[i], Role = i == 0 ? "PRIMARY" : "MEMBER", AssignedById = actor.Id, AssignedAt = start != null ? D.DayRange(start.Value).Start : DateTime.UtcNow });
                    await db.SaveChangesAsync();
                    await Audit.Write(db, ctx, "TASK", t.Id, code, "IMPORT", newValue: new { sheet = sh.Name, row = r.RowNum, legacyTaskId = r.LegacyTaskId, developer = r.DeveloperRaw, status = r.StatusRaw }, actor: actor);
                    res.Created++; ps["created"]++;
                }
                catch (Exception e) when (e is DbUpdateException or InvalidOperationException or OverflowException)
                {
                    db.ChangeTracker.Clear();
                    res.Errors.Add(new { sheet = sh.Name, row = r.RowNum, error = e.InnerException?.Message ?? e.Message });
                }
            }
        }
        await AppDb.RefreshStatistics(db);
        return res;
    }

    /// <summary>Command-line import: dotnet run -- import "file.xlsx" [username]. Uses the automatic name matching.</summary>
    public static async Task<int> Cli(AppDb db, string path, string username)
    {
        if (!File.Exists(path)) { Console.Error.WriteLine($"File not found: {path}"); return 1; }
        var actor = await db.Users.FirstOrDefaultAsync(u => u.Username == username);
        if (actor == null) { Console.Error.WriteLine($"User '{username}' not found"); return 1; }
        await using var fs = File.OpenRead(path);
        var preview = await Parse(db, fs);
        foreach (var n in preview.Names) Console.WriteLine($"  {n.Raw,-32} x{n.Count,-4} -> {(n.UserId is int id ? (await db.Users.FindAsync(id))!.Name : "(unassigned)")} [{n.Match}]");
        var res = await Commit(db, null, actor, preview, new(), null, false, null);
        Console.WriteLine($"Imported {res.Created} tasks; skipped {res.SkippedDuplicates} duplicates; {res.UnmappedImported} without a mapped user; {res.Errors.Count} errors.");
        foreach (var e in res.Errors) Console.WriteLine($"  error: {Json.Ser(e)}");
        return res.Errors.Count == 0 ? 0 : 2;
    }
}
