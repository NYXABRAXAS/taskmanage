namespace ProHorizon.TaskPortal.Services;

/// <summary>Task list filters (from the query string). Computed filters (overdue/delayed) run in memory.</summary>
public static class TaskQuery
{
    static List<string> Csv(string? v) => string.IsNullOrEmpty(v) ? new() : v.Split(',', StringSplitOptions.RemoveEmptyEntries).ToList();
    static List<int> Ids(string? v) => Csv(v).Select(x => int.TryParse(x, out var n) ? n : 0).Where(n => n > 0).ToList();

    public static Dictionary<string, string?> FromQuery(HttpRequest r) => r.Query.ToDictionary(k => k.Key, k => (string?)k.Value.ToString());

    public static async Task<List<Obj>> Run(AppDb db, User user, IDictionary<string, string?> f)
    {
        string? F(string k) => f.TryGetValue(k, out var v) && !string.IsNullOrEmpty(v) ? v : null;
        var st = await Statuses.Get(db);
        var archived = F("archived"); var deleted = F("deleted");
        var q = TaskLogic.Visible(db, user, archived is "1" or "all", deleted == "1");
        if (archived == "1") q = q.Where(t => t.IsArchived);
        if (deleted == "1") q = q.Where(t => t.DeletedAt != null);
        var aids = Ids(F("assigneeId"));
        // the testing queue lists tasks under the tester's name; elsewhere a person's tasks also include those waiting for their testing
        var testKeys = st.KeysIn("TESTING"); var testingView = F("view") == "testing";
        // Hosting Pending: listed under the tester when the task was waiting for testing, otherwise under its own team
        var hostKeys = st.KeysIn("HOSTING"); var hostingView = F("view") == "hosting";
        IQueryable<TaskItem> For(IQueryable<TaskItem> src, List<int> who) => hostingView
            ? src.Where(t => t.HostingFrom != null && testKeys.Contains(t.HostingFrom) ? t.TesterId != null && who.Contains(t.TesterId.Value)
                : (t.AssigneeId != null && who.Contains(t.AssigneeId.Value)) || t.Assignments.Any(a => who.Contains(a.UserId) && a.Active))
            : src.Where(t => (t.TesterId != null && who.Contains(t.TesterId.Value) && (testKeys.Contains(t.Status) || (hostKeys.Contains(t.Status) && t.HostingFrom != null && testKeys.Contains(t.HostingFrom))))
                || (t.AssigneeId != null && who.Contains(t.AssigneeId.Value)) || t.Assignments.Any(a => who.Contains(a.UserId) && a.Active));
        if (aids.Count > 0 && testingView) q = q.Where(t => t.TesterId != null && aids.Contains(t.TesterId.Value));
        else if (aids.Count > 0) q = For(q, aids);
        if (F("mine") == "1" && testingView) q = q.Where(t => t.TesterId == user.Id);
        else if (F("mine") == "1") q = For(q, new List<int> { user.Id });
        var deps = Ids(F("departmentId")); if (deps.Count > 0) q = q.Where(t => t.DepartmentId != null && deps.Contains(t.DepartmentId.Value));
        var prj = Ids(F("projectId")); if (prj.Count > 0) q = q.Where(t => t.ProjectId != null && prj.Contains(t.ProjectId.Value));
        var idl = Ids(F("ids")); if (idl.Count > 0) q = q.Where(t => idl.Contains(t.Id));
        var pri = Csv(F("priority")); if (pri.Count > 0) q = q.Where(t => pri.Contains(t.Priority));
        if (F("tag") is { } tag) q = q.Where(t => t.Tags.Contains(tag));
        var src = F("source");
        if (src == "imported") q = q.Where(t => t.SourceSheet != null);
        else if (src == "native") q = q.Where(t => t.SourceSheet == null);
        else if (src != null) q = q.Where(t => t.SourceSheet == src);

        var view = F("view");
        var statusKeys = Csv(F("status"));
        var cats = Csv(F("statusCategory"));
        string[]? viewCats = view switch
        {
            "completed" => new[] { "DONE" }, "pending" => new[] { "WAITING", "OPEN" }, "active" => new[] { "OPEN", "ACTIVE", "WAITING" } /* under review, testing and hosting pending have their own lists */,
            "review" => new[] { "REVIEW" }, "testing" => new[] { "TESTING" }, "hosting" => new[] { "HOSTING" }, "inprogress" => new[] { "ACTIVE" }, "closed" => new[] { "CLOSED" }, "overdue" => new[] { "OPEN", "ACTIVE", "WAITING", "REVIEW", "TESTING" }, _ => null,
        };
        var allCats = cats.Concat(viewCats ?? Array.Empty<string>()).ToList();
        if (allCats.Count > 0)
        {
            var k = st.List.Where(x => allCats.Contains(x.Category)).Select(x => x.Key).ToList();
            statusKeys = statusKeys.Count > 0 ? statusKeys.Where(k.Contains).ToList() : k;
        }
        if (view == "onhold") statusKeys = new() { "ON_HOLD" };
        if (statusKeys.Count > 0 || allCats.Count > 0 || view == "onhold") q = q.Where(t => statusKeys.Contains(t.Status));

        DateOnly? Dt(string k) => D.Parse(F(k));
        if (Dt("startFrom") is { } sf) q = q.Where(t => t.StartDate >= sf);
        if (Dt("startTo") is { } stt) q = q.Where(t => t.StartDate <= stt);
        if (Dt("plannedFrom") is { } pf) q = q.Where(t => t.PlannedEndDate >= pf);
        if (Dt("plannedTo") is { } pt) q = q.Where(t => t.PlannedEndDate <= pt);
        if (Dt("completedFrom") is { } cf) q = q.Where(t => t.ActualCompletionDate >= cf);
        if (Dt("completedTo") is { } ct) q = q.Where(t => t.ActualCompletionDate <= ct);
        var cFrom = Dt("createdFrom"); var cTo = Dt("createdTo");
        if (cFrom != null || cTo != null)
        {
            // "assigned on": native tasks use createdAt; imported Excel tasks use their original start date
            var a = cFrom != null ? D.DayRange(cFrom.Value).Start : DateTime.MinValue;
            var b = cTo != null ? D.DayRange(cTo.Value).End : DateTime.MaxValue;
            var da = cFrom ?? DateOnly.MinValue; var dbb = cTo ?? DateOnly.MaxValue;
            q = q.Where(t => (t.SourceSheet == null && t.CreatedAt >= a && t.CreatedAt < b) || (t.SourceSheet != null && t.StartDate >= da && t.StartDate <= dbb));
        }

        // Plain row reads + in-memory joins with the small lookup tables: no server-side sort, so no query memory grant
        // (a grant can stall ~25 s on a memory-starved SQL Server Express). Ordering happens in memory below.
        var rows = await q.AsNoTracking().ToListAsync();
        var ids = rows.Select(r => r.Id).ToList();
        var users = await db.Users.AsNoTracking().ToDictionaryAsync(u => u.Id);
        var projects = await db.Projects.AsNoTracking().ToDictionaryAsync(p => p.Id);
        var departments = await db.Departments.AsNoTracking().ToDictionaryAsync(d => d.Id);
        var categories = await db.TaskCategories.AsNoTracking().ToDictionaryAsync(c => c.Id);
        var assignments = new List<TaskAssignment>();
        foreach (var chunk in ids.Chunk(1500))
            assignments.AddRange(await db.TaskAssignments.AsNoTracking().Where(a => a.Active && chunk.Contains(a.TaskId)).ToListAsync());
        var byTask = assignments.GroupBy(a => a.TaskId).ToDictionary(g => g.Key, g => g.OrderBy(a => a.Id).ToList());
        static T? Pick<T>(Dictionary<int, T> d, int? id) where T : class => id is int i && d.TryGetValue(i, out var v) ? v : null;
        foreach (var r in rows)
        {
            r.Assignee = Pick(users, r.AssigneeId); r.CreatedBy = Pick(users, r.CreatedById); r.Tester = Pick(users, r.TesterId);
            r.Project = Pick(projects, r.ProjectId); r.Department = Pick(departments, r.DepartmentId); r.Category = Pick(categories, r.CategoryId);
            r.Assignments = byTask.TryGetValue(r.Id, out var al) ? al : new();
            foreach (var a in r.Assignments) a.User = Pick(users, a.UserId);
        }
        if (F("q") is { } s)
        {
            // text search in memory (case-insensitive like SQL Server's default collation)
            bool Has(string? v) => v != null && v.Contains(s, StringComparison.OrdinalIgnoreCase);
            rows = rows.Where(t => Has(t.Code) || Has(t.Title) || Has(t.Description) || Has(t.LegacyTaskId) || Has(t.Remarks)
                || t.Tags.Any(x => string.Equals(x, s, StringComparison.OrdinalIgnoreCase)) || Has(t.Assignee?.Name) || Has(t.Project?.Name)).ToList();
            ids = rows.Select(r => r.Id).ToList();
        }
        rows = rows.OrderByDescending(r => r.Id).ToList();
        var hours = await TaskLogic.HoursByTask(db, ids);
        var latest = await LatestUpdates(db, ids);

        IEnumerable<Obj> list = rows.Select(r =>
        {
            var o = TaskLogic.Serialize(r, st, hours);
            latest.TryGetValue(r.Id, out var lu);
            o["latestRemark"] = lu.Summary ?? r.Remarks;
            o["lastUpdatedAt"] = lu.Summary != null ? lu.CreatedAt : null;
            o["members"] = r.Assignments.Where(a => a.Role == "MEMBER" && a.User != null).Select(a => new { id = a.User!.Id, name = a.User.Name }).ToList();
            return o;
        });
        if (view == "overdue" || F("overdue") == "1") list = list.Where(t => (bool)t["isOverdue"]!);
        if (F("delayed") == "1") list = list.Where(t => (int)t["delayDays"]! > 0);

        var sortKey = F("sort") ?? "id"; var asc = F("dir") == "asc";
        string[] pr = { "CRITICAL", "HIGH", "MEDIUM", "LOW" };
        object? Get(Obj t) => sortKey switch
        {
            "assignee" => (t["assignee"] as Obj)?["name"] ?? "",
            "tester" => (t["tester"] as Obj)?["name"] ?? "",
            "project" => (t["project"] as Obj)?["name"] ?? "",
            "priority" => Array.IndexOf(pr, t["priority"]),
            "status" => t["statusLabel"],
            "code" => t["id"],
            _ => t.TryGetValue(sortKey, out var v) ? v ?? "" : "",
        };
        var cmp = Comparer<object?>.Create(Compare);
        var sorted = asc ? list.OrderBy(Get, cmp) : list.OrderByDescending(Get, cmp);
        return sorted.ToList();
    }

    static int Compare(object? x, object? y)
    {
        static object? N(object? v) => v switch { DateOnly d => D.Ymd(d), DateTime dt => dt.ToString("O"), decimal m => (double)m, int i => (double)i, _ => v };
        x = N(x); y = N(y);
        if (x is double a && y is double b) return a.CompareTo(b);
        if (x is double) return 1; if (y is double) return -1;   // numbers sort after '' like JS mixed compare
        return string.CompareOrdinal(x?.ToString() ?? "", y?.ToString() ?? "");
    }

    /// <summary>Latest daily update (summary, createdAt) per task.</summary>
    public static async Task<Dictionary<int, (string? Summary, DateTime? CreatedAt)>> LatestUpdates(AppDb db, List<int> ids)
    {
        var res = new Dictionary<int, (string?, DateTime?)>();
        if (ids.Count == 0) return res;
        foreach (var chunk in ids.Chunk(1500))
        {
            var maxIds = await db.TaskUpdates.Where(u => chunk.Contains(u.TaskId)).GroupBy(u => u.TaskId).Select(g => g.Max(x => x.Id)).ToListAsync();
            foreach (var c2 in maxIds.Chunk(1500))
                foreach (var u in await db.TaskUpdates.Where(u => c2.Contains(u.Id)).Select(u => new { u.TaskId, u.Summary, u.CreatedAt }).ToListAsync())
                    res[u.TaskId] = (u.Summary, u.CreatedAt);
        }
        return res;
    }

    public static object Paginate(List<Obj> list, string? page, string? pageSize)
    {
        var p = Math.Max(1, int.TryParse(page, out var a) ? a : 1);
        var ps = Math.Min(500, Math.Max(1, int.TryParse(pageSize, out var b) ? b : 25));
        return new { items = list.Skip((p - 1) * ps).Take(ps), total = list.Count, page = p, pageSize = ps };
    }
}
