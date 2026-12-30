namespace ProHorizon.TaskPortal.Services;

public static class TaskLogic
{
    public static DateOnly? DeadlineOf(TaskItem t) => t.RevisedEndDate ?? t.PlannedEndDate;

    /// <summary>Delay per spec: completed → days from planned end to actual completion (min 0); open → days past the current deadline.</summary>
    public static int DelayDays(TaskItem t, string category, DateOnly? asOf = null)
    {
        var today = asOf ?? D.Today();
        if (category == "DONE")
        {
            if (t.ActualCompletionDate.HasValue && t.PlannedEndDate.HasValue) return Math.Max(0, D.Diff(t.ActualCompletionDate.Value, t.PlannedEndDate.Value));
            return t.LegacyDelayDays ?? 0;
        }
        if (category == "CLOSED") return 0;
        var dl = DeadlineOf(t);
        return dl == null ? 0 : Math.Max(0, D.Diff(today, dl.Value));
    }
    public static bool IsOverdue(TaskItem t, string category, DateOnly? asOf = null) =>
        Statuses.IsOpen(category) && category != "HOSTING" /* waits for hosting: listed only in its own queue */ && DeadlineOf(t) is { } dl && dl < (asOf ?? D.Today());

    /// <summary>Approved tracked hours per task.</summary>
    public static async Task<Dictionary<int, double>> HoursByTask(AppDb db, ICollection<int> ids)
    {
        if (ids.Count == 0) return new();
        var rows = new List<(int TaskId, int Mins)>();
        foreach (var chunk in ids.Chunk(1500))
            rows.AddRange((await db.TimeEntries.Where(e => chunk.Contains(e.TaskId) && e.Approval == "APPROVED")
                .GroupBy(e => e.TaskId).Select(g => new { g.Key, M = g.Sum(x => x.Minutes) }).ToListAsync()).Select(x => (x.Key, x.M)));
        return rows.ToDictionary(r => r.TaskId, r => r.Mins / 60.0);
    }

    static object? Brief(User? u) => u == null ? null : new Obj { ["id"] = u.Id, ["name"] = u.Name, ["employeeId"] = u.EmployeeId, ["designation"] = u.Designation, ["departmentId"] = u.DepartmentId };

    /// <summary>Task as JSON with computed fields (status label/colour, delay, hours, overdue, effort variance).</summary>
    public static Obj Serialize(TaskItem t, StatusSet st, Dictionary<int, double> hours)
    {
        st.Map.TryGetValue(t.Status, out var s);
        var cat = s?.Category ?? "OPEN";
        hours.TryGetValue(t.Id, out var tracked);
        var legacy = (double)(t.LegacyActualHours ?? 0);
        var actual = Num.R2(tracked + legacy);
        var est = Num.D(t.EstimatedHours);
        return new Obj
        {
            ["id"] = t.Id, ["code"] = t.Code, ["legacyTaskId"] = t.LegacyTaskId, ["sourceSheet"] = t.SourceSheet, ["title"] = t.Title, ["description"] = t.Description,
            ["projectId"] = t.ProjectId, ["departmentId"] = t.DepartmentId, ["categoryId"] = t.CategoryId, ["assigneeId"] = t.AssigneeId,
            ["legacyAssigneeName"] = t.LegacyAssigneeName, ["createdById"] = t.CreatedById,
            ["startDate"] = t.StartDate, ["plannedEndDate"] = t.PlannedEndDate, ["revisedEndDate"] = t.RevisedEndDate, ["actualCompletionDate"] = t.ActualCompletionDate,
            ["priority"] = t.Priority, ["estimatedHours"] = est, ["legacyActualHours"] = Num.D(t.LegacyActualHours), ["legacyDelayDays"] = t.LegacyDelayDays,
            ["legacyProductivity"] = Num.D(t.LegacyProductivity), ["status"] = t.Status, ["progress"] = t.Progress, ["remarks"] = t.Remarks, ["tags"] = t.Tags,
            ["acceptedAt"] = t.AcceptedAt, ["submittedAt"] = t.SubmittedAt, ["testerId"] = t.TesterId, ["sentToTestingAt"] = t.SentToTestingAt, ["testResult"] = t.TestResult, ["hostingFromCategory"] = cat == "HOSTING" ? st.CatOrNull(t.HostingFrom) : null, ["lastActivityAt"] = t.LastActivityAt, ["isArchived"] = t.IsArchived,
            ["deletedAt"] = t.DeletedAt, ["deletedById"] = t.DeletedById, ["recurringTaskId"] = t.RecurringTaskId, ["createdAt"] = t.CreatedAt, ["updatedAt"] = t.UpdatedAt,
            ["assignee"] = Brief(t.Assignee), ["tester"] = Brief(t.Tester),
            ["project"] = t.Project == null ? null : new Obj { ["id"] = t.Project.Id, ["name"] = t.Project.Name, ["client"] = t.Project.Client },
            ["department"] = t.Department == null ? null : new Obj { ["id"] = t.Department.Id, ["name"] = t.Department.Name },
            ["category"] = t.Category == null ? null : new Obj { ["id"] = t.Category.Id, ["name"] = t.Category.Name },
            ["createdBy"] = t.CreatedBy == null ? null : new Obj { ["id"] = t.CreatedBy.Id, ["name"] = t.CreatedBy.Name },
            ["statusLabel"] = s?.Label ?? t.Status, ["statusColor"] = s?.Color ?? "#64748b", ["statusCategory"] = cat,
            ["deadline"] = DeadlineOf(t), ["trackedHours"] = Num.R2(tracked), ["actualHours"] = actual,
            ["delayDays"] = DelayDays(t, cat), ["isOverdue"] = IsOverdue(t, cat),
            ["effortVariancePct"] = est is > 0 && actual != 0 ? Num.R2((actual - est.Value) / est.Value * 100) : null,
        };
    }

    /// <summary>Tasks the user may see (managers / REPORTS_ALL: all; others: own).</summary>
    public static IQueryable<TaskItem> Visible(AppDb db, User u, bool includeArchived = false, bool includeDeleted = false)
    {
        IQueryable<TaskItem> q = db.Tasks;
        if (!includeDeleted) q = q.Where(t => t.DeletedAt == null);
        if (!includeArchived) q = q.Where(t => !t.IsArchived);
        if (!Perms.SeesAll(u)) q = q.Where(t => t.AssigneeId == u.Id || t.TesterId == u.Id || t.Assignments.Any(a => a.UserId == u.Id && a.Active));
        return q;
    }
    public static async Task<bool> CanView(AppDb db, User u, TaskItem t)
    {
        if (Perms.SeesAll(u) || t.AssigneeId == u.Id || t.TesterId == u.Id) return true;
        return await IsMember(db, u.Id, t.Id);
    }
    public static Task<bool> IsMember(AppDb db, int userId, int taskId) => db.TaskAssignments.AnyAsync(a => a.TaskId == taskId && a.UserId == userId && a.Active);
    /// <summary>True while the task waits for this user's testing (the tester may log time, add files and record the result).</summary>
    public static bool IsTester(TaskItem t, int userId, StatusSet st) => t.TesterId == userId && st.CatOrNull(t.Status) == "TESTING";
    /// <summary>True when the task is with its tester: in testing, or waiting for hosting before the tester can start.</summary>
    public static bool WithTester(TaskItem t, string? cat, StatusSet st) => cat == "TESTING" || cat == "HOSTING" && st.CatOrNull(t.HostingFrom) == "TESTING";
    /// <summary>Who may say that hosting is completed: managers, the waiting tester, or the team when they set it during development.</summary>
    public static bool CanCompleteHosting(TaskItem t, User u, bool isMember, StatusSet st) => st.CatOrNull(t.Status) == "HOSTING"
        && (Perms.IsManager(u) || (st.CatOrNull(t.HostingFrom) switch { "TESTING" => t.TesterId == u.Id, "REVIEW" => false, _ => isMember }));
    public static async Task<List<int?>> Team(AppDb db, int taskId) =>
        (await db.TaskAssignments.Where(a => a.TaskId == taskId && a.Active).Select(a => a.UserId).ToListAsync()).Select(x => (int?)x).ToList();

    /// <summary>Next native task code TASK-001, TASK-002 … (atomic in SQL Server).</summary>
    public static async Task<string> NextCode(AppDb db)
    {
        var v = await db.Database.SqlQueryRaw<int>(
            "MERGE counters WITH (HOLDLOCK) AS t USING (SELECT N'task' AS Name) AS s ON t.Name = s.Name " +
            "WHEN MATCHED THEN UPDATE SET Value = t.Value + 1 WHEN NOT MATCHED THEN INSERT (Name, Value) VALUES (N'task', 1) OUTPUT inserted.Value AS [Value];").ToListAsync();
        return $"TASK-{v[0]:D3}";
    }
}
