namespace ProHorizon.TaskPortal.Services;

public class NewTask
{
    public string Title = "";
    public string? Description, Status, Remarks, StartDate, PlannedEndDate, RevisedEndDate;
    public int? ProjectId, DepartmentId, CategoryId, AssigneeId, RecurringTaskId, CreatedById, Progress;
    public string Priority = "MEDIUM";
    public decimal? EstimatedHours;
    public List<int> MemberIds = new(), DependencyIds = new();
    public List<string> Tags = new();
}

public static class TaskService
{
    public const string NeedsTester = "To send a task to testing, open it under review and use “Forward to testing” to choose the tester.";
    public static string Link(TaskItem t) => $"/tasks/{t.Id}";

    /// <summary>Create a task with assignments, audit and notifications. ctx/actor may be null (scheduler).</summary>
    public static async Task<TaskItem> Create(AppDb db, HttpContext? ctx, User? actor, NewTask d, bool notifyUsers = true)
    {
        var st = await Statuses.Get(db);
        if (d.Status != null && st.CatOrNull(d.Status) == "TESTING") throw ApiException.Bad(NeedsTester);
        var status = d.Status != null && st.Map.ContainsKey(d.Status) ? d.Status : "NOT_STARTED";
        var members = d.MemberIds.Where(x => x > 0 && x != d.AssigneeId).Distinct().ToList();
        TaskItem t;
        await using (var tx = await db.Database.BeginTransactionAsync())
        {
            var code = await TaskLogic.NextCode(db);
            t = new TaskItem
            {
                Code = code, Title = d.Title, Description = d.Description, ProjectId = d.ProjectId, DepartmentId = d.DepartmentId, CategoryId = d.CategoryId,
                AssigneeId = d.AssigneeId, CreatedById = actor?.Id ?? d.CreatedById,
                StartDate = D.Parse(d.StartDate), PlannedEndDate = D.Parse(d.PlannedEndDate), RevisedEndDate = D.Parse(d.RevisedEndDate),
                Priority = d.Priority, EstimatedHours = d.EstimatedHours, Status = status, Progress = d.Progress ?? 0, Remarks = d.Remarks, Tags = d.Tags,
                RecurringTaskId = d.RecurringTaskId, ActualCompletionDate = st.Cat(status) == "DONE" ? D.Today() : null,
            };
            db.Tasks.Add(t);
            await db.SaveChangesAsync();
            if (d.AssigneeId is int a) db.TaskAssignments.Add(new TaskAssignment { TaskId = t.Id, UserId = a, Role = "PRIMARY", AssignedById = actor?.Id });
            foreach (var m in members) db.TaskAssignments.Add(new TaskAssignment { TaskId = t.Id, UserId = m, Role = "MEMBER", AssignedById = actor?.Id });
            foreach (var dep in d.DependencyIds.Distinct()) db.TaskDependencies.Add(new TaskDependency { TaskId = t.Id, DependsOnId = dep });
            await db.SaveChangesAsync();
            await Audit.Write(db, ctx, "TASK", t.Id, code, "CREATE", newValue: new { title = t.Title, assigneeId = t.AssigneeId, status, plannedEndDate = d.PlannedEndDate, priority = t.Priority, memberIds = members }, actor: actor);
            await tx.CommitAsync();
        }
        if (notifyUsers)
            await Notify.Send(db, new int?[] { d.AssigneeId }.Concat(members.Select(x => (int?)x)), "TASK_ASSIGNED", $"New task assigned: {t.Code}", t.Title, Link(t), t.Id, actor?.Id);
        return t;
    }

    /// <summary>
    /// Central status transition with workflow side effects. Employees cannot set DONE/CLOSED; REVIEW = submit for review;
    /// leaving DONE requires a reason (reopen). TESTING needs a tester (Forward to testing); testResult returns it to review.
    /// HOSTING remembers where the task came from; hostingDone brings it back there unchanged.
    /// </summary>
    public static async Task<TaskItem> ChangeStatus(AppDb db, HttpContext ctx, TaskItem task, string newStatus, string? reason = null, string? comment = null, int? progress = null,
        int? testerId = null, string? testResult = null, bool hostingDone = false)
    {
        var me = ctx.U();
        var st = await Statuses.Get(db);
        if (!st.Map.TryGetValue(newStatus, out var to) || !to.Active) throw ApiException.Bad("Unknown status");
        var fromCat = st.Cat(task.Status); var toCat = to.Category;
        var mgr = Perms.IsManager(me);
        var oldTester = task.TesterId;
        var origin = fromCat == "HOSTING" ? st.CatOrNull(task.HostingFrom) : null;   // stage the task waits to return to
        var retarget = toCat == "TESTING" && fromCat == "TESTING" && testerId != null && testerId != oldTester;   // another tester
        if (task.Status == newStatus && !retarget) return task;
        if (toCat == "TESTING" && testerId == null && !(hostingDone && task.TesterId != null)) throw ApiException.Bad(NeedsTester);
        if (!mgr)
        {
            if (toCat == "DONE") throw ApiException.Forbidden("Submit the task for review; a manager will mark it completed.");
            if (toCat == "CLOSED") throw ApiException.Forbidden("Only a manager can cancel or close a task.");
            if (fromCat is "DONE" or "CLOSED") throw ApiException.Forbidden("This task is closed. Ask a manager to reopen it.");
            if (fromCat == "REVIEW" && toCat != "REVIEW") throw ApiException.Forbidden("This task is under review. Wait for the manager's decision.");
            if (fromCat == "TESTING" && testResult == null && !(toCat == "HOSTING" && task.TesterId == me.Id)) throw ApiException.Forbidden("This task is in testing. Wait for the test result.");
            if (origin is "TESTING" or "REVIEW" && !hostingDone) throw ApiException.Forbidden("This task is waiting for hosting. It continues once hosting is completed.");
        }
        if (fromCat == "DONE" && toCat != "DONE" && string.IsNullOrEmpty(reason)) throw ApiException.Bad("A reason is required to reopen a completed task");

        var t = await db.Tasks.FirstAsync(x => x.Id == task.Id);
        var oldStatus = t.Status;
        string? action = null;
        t.Status = newStatus; t.LastActivityAt = DateTime.UtcNow;
        if (toCat == "DONE") { t.ActualCompletionDate ??= D.Today(); t.Progress = 100; action = fromCat == "REVIEW" && t.TestResult == null ? "APPROVED_DIRECT" : "APPROVED"; }
        if (fromCat == "DONE" && toCat != "DONE") { t.ActualCompletionDate = null; action = "REOPENED"; }
        if (hostingDone) action = "HOSTING_DONE";   // same tester, same test result as before the wait
        else if (toCat == "REVIEW" && (fromCat == "TESTING" || origin == "TESTING")) { t.TestResult = testResult; action = testResult switch { "PASSED" => "TEST_PASSED", "FAILED" => "TEST_FAILED", _ => "TESTING_RECALLED" }; }
        else if (toCat == "REVIEW") { t.SubmittedAt = DateTime.UtcNow; t.TestResult = null; action = "SUBMITTED"; if (progress.HasValue) t.Progress = progress.Value; }
        if (toCat == "TESTING" && !hostingDone) { t.TesterId = testerId; t.SentToTestingAt = DateTime.UtcNow; t.TestResult = null; action = "FORWARDED_TESTING"; }
        if (toCat is "OPEN" or "ACTIVE" or "WAITING") t.TestResult = null;
        if (toCat == "ACTIVE" && fromCat == "OPEN" && !hostingDone) { action = "STARTED"; t.AcceptedAt ??= DateTime.UtcNow; }
        if (toCat == "HOSTING" && fromCat != "HOSTING") { t.HostingFrom = oldStatus; action ??= "HOSTING_PENDING"; }
        if (!hostingDone && (fromCat is "REVIEW" or "TESTING" || origin is "REVIEW" or "TESTING") && toCat is "ACTIVE" or "WAITING" or "OPEN" && mgr) action = "CHANGES_REQUESTED";

        var testerName = toCat == "TESTING" && !hostingDone ? await db.Users.Where(u => u.Id == testerId).Select(u => u.Name).FirstAsync() : null;
        var note = reason ?? comment;
        if (testerName != null) note = $"To {testerName}{(string.IsNullOrEmpty(note) ? "" : $": {note}")}";
        await using (var tx = await db.Database.BeginTransactionAsync())
        {
            await db.SaveChangesAsync();
            if (toCat == "TESTING" && !hostingDone) await Audit.Write(db, ctx, "TASK", t.Id, t.Code, "FORWARD_TESTING", "testerId", oldTester, testerId, note);
            if (oldStatus != newStatus) await Audit.Write(db, ctx, "TASK", t.Id, t.Code, action == "REOPENED" ? "REOPEN" : "STATUS_CHANGE", "status", oldStatus, newStatus, note);
            if (action != null) { db.TaskApprovals.Add(new TaskApproval { TaskId = t.Id, UserId = me.Id, Action = action, Comment = note }); await db.SaveChangesAsync(); }
            await tx.CommitAsync();
        }

        var team = await TaskLogic.Team(db, t.Id);
        var link = Link(t);
        switch (action)
        {
            case "SUBMITTED": await Notify.Send(db, await Notify.ManagersFor(db, t), "TASK_SUBMITTED", $"{t.Code} submitted for review", $"{me.Name}: {t.Title}", link, t.Id, me.Id); break;
            case "APPROVED": case "APPROVED_DIRECT": await Notify.Send(db, team, "TASK_APPROVED", $"{t.Code} approved & completed", comment ?? t.Title, link, t.Id, me.Id); break;
            case "CHANGES_REQUESTED": await Notify.Send(db, team, "TASK_REJECTED", $"Changes requested on {t.Code}", comment ?? reason ?? t.Title, link, t.Id, me.Id); break;
            case "FORWARDED_TESTING":
                await Notify.Send(db, testerId, "TESTING_ASSIGNED", $"{t.Code} is waiting for your testing", $"{me.Name}: {(string.IsNullOrEmpty(comment) ? t.Title : comment)}", link, t.Id, me.Id);
                await Notify.Send(db, team.Where(x => x != testerId), "STATUS_CHANGED", $"{t.Code} sent for testing", $"{testerName} will test it", link, t.Id, me.Id);
                if (retarget) await Notify.Send(db, oldTester, "STATUS_CHANGED", $"{t.Code} no longer needs your testing", $"{testerName} will test it", link, t.Id, me.Id);
                break;
            case "TEST_PASSED": case "TEST_FAILED":
                // the reviewer who forwarded it decides next; the team is told the result
                var by = await db.TaskApprovals.Where(a => a.TaskId == t.Id && a.Action == "FORWARDED_TESTING").OrderByDescending(a => a.Id).Select(a => (int?)a.UserId).FirstOrDefaultAsync();
                await Notify.Send(db, (await Notify.ManagersFor(db, t)).Append(by).Concat(team), "TEST_RESULT", $"Testing {(action == "TEST_PASSED" ? "passed" : "failed")}: {t.Code}", $"{me.Name}: {(string.IsNullOrEmpty(comment) ? t.Title : comment)}", link, t.Id, me.Id);
                break;
            case "TESTING_RECALLED": await Notify.Send(db, t.TesterId, "STATUS_CHANGED", $"{t.Code} no longer needs your testing", $"{me.Name} moved it back to review", link, t.Id, me.Id); break;
            case "HOSTING_PENDING":
                await Notify.Send(db, (await Notify.ManagersFor(db, t)).Concat(team).Append(fromCat == "TESTING" ? t.TesterId : null), "STATUS_CHANGED", $"{t.Code} is waiting for hosting", $"{me.Name}: {(string.IsNullOrEmpty(comment) ? t.Title : comment)}", link, t.Id, me.Id);
                break;
            case "HOSTING_DONE":
                if (toCat == "TESTING") await Notify.Send(db, t.TesterId, "TESTING_ASSIGNED", $"Hosting completed: {t.Code} is ready for your testing", $"{me.Name}: {(string.IsNullOrEmpty(comment) ? t.Title : comment)}", link, t.Id, me.Id);
                await Notify.Send(db, (toCat == "REVIEW" ? await Notify.ManagersFor(db, t) : new List<int?>()).Concat(team).Where(x => toCat != "TESTING" || x != t.TesterId), "STATUS_CHANGED", $"Hosting completed: {t.Code} → {to.Label}", t.Title, link, t.Id, me.Id);
                break;
            case "REOPENED": await Notify.Send(db, team, "TASK_REOPENED", $"{t.Code} reopened", reason, link, t.Id, me.Id); break;
            default:
                if (!mgr) await Notify.Send(db, await Notify.ManagersFor(db, t), "STATUS_CHANGED", $"{t.Code} → {to.Label}", $"{me.Name} changed the status", link, t.Id, me.Id);
                else await Notify.Send(db, team, "STATUS_CHANGED", $"{t.Code} → {to.Label}", $"{me.Name} changed the status", link, t.Id, me.Id);
                break;
        }
        return t;
    }

    /// <summary>Plain task row (as returned by create/status endpoints).</summary>
    public static Obj Row(TaskItem t) => new()
    {
        ["id"] = t.Id, ["code"] = t.Code, ["legacyTaskId"] = t.LegacyTaskId, ["sourceSheet"] = t.SourceSheet, ["title"] = t.Title, ["description"] = t.Description,
        ["projectId"] = t.ProjectId, ["departmentId"] = t.DepartmentId, ["categoryId"] = t.CategoryId, ["assigneeId"] = t.AssigneeId, ["createdById"] = t.CreatedById,
        ["startDate"] = t.StartDate, ["plannedEndDate"] = t.PlannedEndDate, ["revisedEndDate"] = t.RevisedEndDate, ["actualCompletionDate"] = t.ActualCompletionDate,
        ["priority"] = t.Priority, ["estimatedHours"] = Num.D(t.EstimatedHours), ["status"] = t.Status, ["progress"] = t.Progress, ["remarks"] = t.Remarks, ["tags"] = t.Tags,
        ["acceptedAt"] = t.AcceptedAt, ["submittedAt"] = t.SubmittedAt, ["isArchived"] = t.IsArchived, ["createdAt"] = t.CreatedAt, ["updatedAt"] = t.UpdatedAt,
    };
}
