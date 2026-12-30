namespace ProHorizon.TaskPortal.Endpoints;

public static class TaskEndpoints
{
    static readonly string[] Priorities = { "CRITICAL", "HIGH", "MEDIUM", "LOW" };
    static readonly string[] EditFields = { "title", "description", "projectId", "departmentId", "categoryId", "startDate", "plannedEndDate", "revisedEndDate", "priority", "estimatedHours", "progress", "remarks", "tags" };

    public static async Task<TaskItem> Load(AppDb db, int id, User u)
    {
        var t = await db.Tasks.FirstOrDefaultAsync(x => x.Id == id);
        if (t == null || (t.DeletedAt != null && !Perms.Can(u, "TASK_DELETE"))) throw ApiException.NotFound("Task not found");
        if (!await TaskLogic.CanView(db, u, t)) throw ApiException.Forbidden("You do not have access to this task");
        return t;
    }

    public static Obj AuditRow(AuditLog x) => new()
    {
        ["id"] = x.Id, ["actorId"] = x.ActorId, ["entityType"] = x.EntityType, ["entityId"] = x.EntityId, ["entityRef"] = x.EntityRef, ["action"] = x.Action, ["field"] = x.Field,
        ["oldValue"] = Json.Node(x.OldValue), ["newValue"] = Json.Node(x.NewValue), ["reason"] = x.Reason, ["ip"] = x.Ip, ["createdAt"] = x.CreatedAt,
        ["actor"] = x.Actor == null ? null : new { id = x.Actor.Id, name = x.Actor.Name },
    };

    /// <summary>Fields of the create/edit form.</summary>
    sealed class TaskForm
    {
        public HashSet<string> Sent = new();
        public string? Title, Description, StartDate, PlannedEndDate, RevisedEndDate, Status, Remarks, Reason;
        public int? ProjectId, DepartmentId, CategoryId, AssigneeId, Progress;
        public string Priority = "MEDIUM";
        public decimal? EstimatedHours;
        public List<int> MemberIds = new(), DependencyIds = new();
        public List<string> Tags = new();
    }
    static TaskForm ReadForm(Body b, bool creating)
    {
        var f = new TaskForm();
        foreach (var k in b.Keys) f.Sent.Add(k);
        bool W(string k) => creating || b.Has(k);
        if (W("title")) f.Title = b.Str("title", true, 3, 300, msg: "Task title is required (min 3 characters)");
        if (W("description")) f.Description = b.Str("description");
        if (W("projectId")) f.ProjectId = b.Int("projectId", positive: true);
        if (W("departmentId")) f.DepartmentId = b.Int("departmentId", positive: true);
        if (W("categoryId")) f.CategoryId = b.Int("categoryId", positive: true);
        if (W("assigneeId")) f.AssigneeId = b.Int("assigneeId", positive: true);
        if (W("memberIds")) f.MemberIds = b.IntList("memberIds");
        if (W("startDate")) f.StartDate = b.Date("startDate");
        if (W("plannedEndDate")) f.PlannedEndDate = b.Date("plannedEndDate");
        if (W("revisedEndDate")) f.RevisedEndDate = b.Date("revisedEndDate");
        if (W("priority")) f.Priority = b.Enum("priority", Priorities, def: "MEDIUM")!;
        if (W("estimatedHours")) f.EstimatedHours = b.Dec("estimatedHours", min: 0, max: 10000);
        if (W("status")) f.Status = b.Str("status");
        if (W("progress")) f.Progress = b.Int("progress", min: 0, max: 100);
        if (W("remarks")) f.Remarks = b.Str("remarks");
        if (W("tags")) f.Tags = b.StrList("tags", 1, 40);
        if (W("dependencyIds")) f.DependencyIds = b.IntList("dependencyIds");
        f.Reason = b.Str("reason");
        if (creating && f.StartDate != null && f.PlannedEndDate != null && string.CompareOrdinal(f.PlannedEndDate, f.StartDate) < 0)
            throw ApiException.Bad("plannedEndDate: Planned end date cannot be before start date", new[] { "plannedEndDate: Planned end date cannot be before start date" });
        return f;
    }

    public static void Map(RouteGroupBuilder api)
    {
        var r = api.MapGroup("/tasks");

        r.MapGet("/", async (HttpContext ctx, AppDb db) =>
        {
            var list = await TaskQuery.Run(db, ctx.U(), TaskQuery.FromQuery(ctx.Request));
            return HttpExt.Ok(TaskQuery.Paginate(list, ctx.Request.Q("page"), ctx.Request.Q("pageSize")));
        });

        r.MapGet("/search/global", async (HttpContext ctx, AppDb db) =>
        {
            var me = ctx.U(); var q = (ctx.Request.Q("q") ?? "").Trim();
            if (q.Length < 2) return HttpExt.Ok(new { tasks = Array.Empty<object>(), users = Array.Empty<object>(), projects = Array.Empty<object>() });
            var tasks = (await TaskQuery.Run(db, me, new Dictionary<string, string?> { ["q"] = q })).Take(8)
                .Select(t => new { id = t["id"], code = t["code"], title = t["title"], statusLabel = t["statusLabel"], statusColor = t["statusColor"], assignee = (t["assignee"] as Obj)?["name"] });
            object users = Perms.IsManager(me)
                ? await db.Users.Where(u => u.Name.Contains(q) || u.EmployeeId.Contains(q)).Select(u => new { u.Id, u.Name, u.Designation, u.EmployeeId }).Take(5).ToListAsync()
                : Array.Empty<object>();
            var projects = await db.Projects.Where(p => p.Name.Contains(q)).Take(5).ToListAsync();
            return HttpExt.Ok(new { tasks, users, projects });
        });

        // ---------- detail ----------
        r.MapGet("/{id}", async (string id, HttpContext ctx, AppDb db) =>
        {
            var tid = HttpExt.IntId(id); var me = ctx.U();
            await Load(db, tid, me);
            var t = await db.Tasks.AsNoTracking().AsSplitQuery()
                .Include(x => x.Assignee).Include(x => x.Tester).Include(x => x.Project).Include(x => x.Department).Include(x => x.Category).Include(x => x.CreatedBy).Include(x => x.RecurringTask)
                .Include(x => x.Assignments.OrderBy(a => a.AssignedAt)).ThenInclude(a => a.User)
                .Include(x => x.Assignments).ThenInclude(a => a.AssignedBy)
                .Include(x => x.Dependencies).ThenInclude(d => d.DependsOn)
                .Include(x => x.Dependents).ThenInclude(d => d.Task)
                .FirstAsync(x => x.Id == tid);
            var st = await Statuses.Get(db);
            var s = TaskLogic.Serialize(t, st, await TaskLogic.HoursByTask(db, new[] { tid }));
            var asg = t.Assignments.OrderBy(a => a.AssignedAt).ThenBy(a => a.Id).ToList();
            s["members"] = asg.Where(a => a.Active && a.Role == "MEMBER").Select(a => new { id = a.User!.Id, name = a.User.Name, designation = a.User.Designation }).ToList();
            s["assignmentHistory"] = asg.Select(a => new Obj
            {
                ["id"] = a.Id, ["taskId"] = a.TaskId, ["userId"] = a.UserId, ["role"] = a.Role, ["assignedById"] = a.AssignedById, ["assignedAt"] = a.AssignedAt,
                ["unassignedAt"] = a.UnassignedAt, ["active"] = a.Active,
                ["user"] = new { id = a.User!.Id, name = a.User.Name, designation = a.User.Designation },
                ["assignedBy"] = a.AssignedBy == null ? null : new { id = a.AssignedBy.Id, name = a.AssignedBy.Name },
            }).ToList();
            var dependencies = t.Dependencies.Select(d => new Obj
            {
                ["id"] = d.Id,
                ["task"] = new Obj { ["id"] = d.DependsOn!.Id, ["code"] = d.DependsOn.Code, ["title"] = d.DependsOn.Title, ["status"] = d.DependsOn.Status, ["statusLabel"] = st.Label(d.DependsOn.Status), ["statusCategory"] = st.CatOrNull(d.DependsOn.Status) },
            }).ToList();
            s["dependencies"] = dependencies;
            s["dependents"] = t.Dependents.Select(d => new Obj
            {
                ["id"] = d.Id, ["task"] = new Obj { ["id"] = d.Task!.Id, ["code"] = d.Task.Code, ["title"] = d.Task.Title, ["status"] = d.Task.Status, ["statusLabel"] = st.Label(d.Task.Status) },
            }).ToList();
            s["blockedBy"] = t.Dependencies.Count(d => Statuses.IsOpen(st.CatOrNull(d.DependsOn!.Status) ?? "OPEN"));
            s["attachments"] = (await db.TaskAttachments.AsNoTracking().Include(a => a.UploadedBy).Where(a => a.TaskId == tid && a.DeletedAt == null).OrderByDescending(a => a.CreatedAt).ToListAsync())
                .Select(WorkEndpoints.AttachmentRow).ToList();
            s["approvals"] = await Approvals(db, tid);
            s["recurringTask"] = t.RecurringTask == null ? null : new { id = t.RecurringTask.Id, frequency = t.RecurringTask.Frequency };
            var isMember = asg.Any(a => a.Active && a.UserId == me.Id);
            s["permissions"] = new
            {
                edit = Perms.Can(me, "TASK_EDIT_ANY"), delete = Perms.Can(me, "TASK_DELETE"), archive = Perms.Can(me, "TASK_ARCHIVE"),
                review = Perms.Can(me, "TASK_REVIEW"), update = isMember || Perms.IsManager(me), isMember, test = TaskLogic.IsTester(t, me.Id, st), hostingDone = TaskLogic.CanCompleteHosting(t, me, isMember, st),
            };
            return HttpExt.Ok(s);
        });

        r.MapGet("/{id}/history", async (string id, HttpContext ctx, AppDb db) =>
        {
            var tid = HttpExt.IntId(id);
            await Load(db, tid, ctx.U());
            string[] types = { "TASK", "TIME", "ATTACHMENT", "COMMENT" };
            var logs = await db.AuditLogs.AsNoTracking().Include(x => x.Actor).Where(x => types.Contains(x.EntityType) && x.EntityId == tid)
                .OrderByDescending(x => x.CreatedAt).ThenByDescending(x => x.Id).Take(500).ToListAsync();
            return HttpExt.Ok(logs.Select(AuditRow));
        });

        // ---------- create ----------
        r.MapPost("/", async (HttpContext ctx, AppDb db) =>
        {
            var me = ctx.U(); Perms.Require(me, "TASK_CREATE");
            var f = ReadForm(await Body.Read(ctx.Request), true);
            if (f.AssigneeId is int a && !await db.Users.AnyAsync(u => u.Id == a && u.Status == "ACTIVE")) throw ApiException.Bad("Assigned employee is not an active user");
            await CheckRefs(db, f);
            var t = await TaskService.Create(db, ctx, me, new NewTask
            {
                Title = f.Title!, Description = f.Description, ProjectId = f.ProjectId, DepartmentId = f.DepartmentId, CategoryId = f.CategoryId, AssigneeId = f.AssigneeId,
                MemberIds = f.MemberIds, StartDate = f.StartDate, PlannedEndDate = f.PlannedEndDate, RevisedEndDate = f.RevisedEndDate, Priority = f.Priority,
                EstimatedHours = f.EstimatedHours, Status = f.Status, Progress = f.Progress, Remarks = f.Remarks, Tags = f.Tags, DependencyIds = f.DependencyIds,
            });
            return HttpExt.Created(TaskService.Row(t));
        });

        // ---------- edit (managers) ----------
        r.MapPut("/{id}", async (string id, HttpContext ctx, AppDb db) =>
        {
            var me = ctx.U(); Perms.Require(me, "TASK_EDIT_ANY");
            var tid = HttpExt.IntId(id);
            var t = await Load(db, tid, me);
            var f = ReadForm(await Body.Read(ctx.Request), false);
            var sd = f.Sent.Contains("startDate") ? f.StartDate : D.Ymd(t.StartDate);
            var pe = f.Sent.Contains("plannedEndDate") ? f.PlannedEndDate : D.Ymd(t.PlannedEndDate);
            if (sd != null && pe != null && string.CompareOrdinal(pe, sd) < 0) throw ApiException.Bad("Planned end date cannot be before start date");
            await CheckRefs(db, f);
            if (!string.IsNullOrEmpty(f.Status) && f.Status != t.Status && (await Statuses.Get(db)).CatOrNull(f.Status) == "TESTING") throw ApiException.Bad(TaskService.NeedsTester);
            var before = Snap.Of(t, EditFields);
            var oldAssignee = t.AssigneeId; var oldStatus = t.Status;
            bool S(string k) => f.Sent.Contains(k);
            if (S("title")) t.Title = f.Title!;
            if (S("description")) t.Description = f.Description;
            if (S("projectId")) t.ProjectId = f.ProjectId;
            if (S("departmentId")) t.DepartmentId = f.DepartmentId;
            if (S("categoryId")) t.CategoryId = f.CategoryId;
            if (S("startDate")) t.StartDate = D.Parse(f.StartDate);
            if (S("plannedEndDate")) t.PlannedEndDate = D.Parse(f.PlannedEndDate);
            if (S("revisedEndDate")) t.RevisedEndDate = D.Parse(f.RevisedEndDate);
            if (S("priority")) t.Priority = f.Priority;
            if (S("estimatedHours")) t.EstimatedHours = f.EstimatedHours;
            if (S("progress") && f.Progress.HasValue) t.Progress = f.Progress.Value;
            if (S("remarks")) t.Remarks = f.Remarks;
            if (S("tags")) t.Tags = f.Tags;
            var deadlineChanged = (S("plannedEndDate") && f.PlannedEndDate != D.Ymd((DateOnly?)before["plannedEndDate"]))
                || (S("revisedEndDate") && f.RevisedEndDate != D.Ymd((DateOnly?)before["revisedEndDate"]));
            if (deadlineChanged) { t.OverdueNotifiedAt = null; t.DueSoonNotifiedAt = null; }
            t.LastActivityAt = DateTime.UtcNow;
            await db.SaveChangesAsync();
            var changed = await Audit.Diff(db, ctx, "TASK", tid, t.Code, before, Snap.Of(t, EditFields), EditFields, reason: f.Reason);

            if (S("assigneeId") && f.AssigneeId != oldAssignee) await Reassign(db, ctx, t, oldAssignee, f.AssigneeId, f.Reason);
            if (S("memberIds")) await SyncMembers(db, ctx, t, f.MemberIds);
            if (S("dependencyIds")) await SyncDeps(db, ctx, t, f.DependencyIds);
            if (!string.IsNullOrEmpty(f.Status) && f.Status != oldStatus) await TaskService.ChangeStatus(db, ctx, await db.Tasks.AsNoTracking().FirstAsync(x => x.Id == tid), f.Status, f.Reason);

            var team = await TaskLogic.Team(db, tid);
            if (deadlineChanged)
            {
                var nd = f.RevisedEndDate ?? f.PlannedEndDate ?? D.Ymd(TaskLogic.DeadlineOf(t));
                await Notify.Send(db, team, "DEADLINE_CHANGED", $"Deadline changed for {t.Code}", $"New deadline: {nd}{(f.Reason != null ? $" — {f.Reason}" : "")}", TaskService.Link(t), tid, me.Id);
            }
            else if (changed.Count > 0)
                await Notify.Send(db, team, "TASK_UPDATED", $"{t.Code} was updated", $"Changed: {string.Join(", ", changed)}", TaskService.Link(t), tid, me.Id);
            return HttpExt.Ok(new { ok = true, changed });
        });

        // ---------- status (kanban / quick change) ----------
        r.MapPatch("/{id}/status", async (string id, HttpContext ctx, AppDb db) =>
        {
            var me = ctx.U(); var tid = HttpExt.IntId(id);
            var b = await Body.Read(ctx.Request);
            var status = b.Str("status", true, 1)!; var reason = b.Str("reason"); var comment = b.Str("comment");
            var t = await Load(db, tid, me);
            if (!Perms.IsManager(me) && !await TaskLogic.IsMember(db, me.Id, tid)) throw ApiException.Forbidden("Only assigned team members can change this task");
            return HttpExt.Ok(TaskService.Row(await TaskService.ChangeStatus(db, ctx, t, status, reason, comment)));
        });

        // ---------- workflow ----------
        void Wf(string name, Func<HttpContext, AppDb, TaskItem, User, (string? Comment, string? Reason, int? Progress), Task<TaskItem>> handler) =>
            r.MapPost("/{id}/" + name, async (string id, HttpContext ctx, AppDb db) =>
            {
                var me = ctx.U(); var tid = HttpExt.IntId(id);
                var b = await Body.Read(ctx.Request);
                var args = (b.Str("comment"), b.Str("reason"), b.Int("progress", min: 0, max: 100));
                var t = await Load(db, tid, me);
                return HttpExt.Ok(TaskService.Row(await handler(ctx, db, t, me, args)));
            });
        async Task MustBeMember(AppDb db, User me, TaskItem t) { if (!await TaskLogic.IsMember(db, me.Id, t.Id)) throw ApiException.Forbidden("Only assigned team members can do this"); }

        Wf("accept", async (ctx, db, t, me, a) =>
        {
            await MustBeMember(db, me, t);
            if (t.AcceptedAt != null) return t;
            t.AcceptedAt = DateTime.UtcNow; t.LastActivityAt = DateTime.UtcNow;
            db.TaskApprovals.Add(new TaskApproval { TaskId = t.Id, UserId = me.Id, Action = "ACCEPTED", Comment = a.Comment });
            await db.SaveChangesAsync();
            await Audit.Write(db, ctx, "TASK", t.Id, t.Code, "ACCEPT");
            await Notify.Send(db, await Notify.ManagersFor(db, t), "TASK_ACCEPTED", $"{t.Code} accepted", $"{me.Name} accepted the task", TaskService.Link(t), t.Id, me.Id);
            return t;
        });
        Wf("start", async (ctx, db, t, me, a) => { await MustBeMember(db, me, t); return await TaskService.ChangeStatus(db, ctx, t, "IN_PROGRESS", comment: a.Comment); });
        Wf("submit", async (ctx, db, t, me, a) => { await MustBeMember(db, me, t); return await TaskService.ChangeStatus(db, ctx, t, "UNDER_REVIEW", comment: a.Comment, progress: a.Progress ?? 100); });
        Wf("approve", async (ctx, db, t, me, a) =>
        {
            if (!Perms.Can(me, "TASK_REVIEW")) throw ApiException.Forbidden();
            return await TaskService.ChangeStatus(db, ctx, t, "COMPLETED", comment: a.Comment);
        });
        // reviewer → tester (also used to pick another tester while testing is pending)
        r.MapPost("/{id}/forward-testing", async (string id, HttpContext ctx, AppDb db) =>
        {
            var me = ctx.U(); Perms.Require(me, "TASK_REVIEW");
            var tid = HttpExt.IntId(id);
            var b = await Body.Read(ctx.Request);
            var testerId = b.Int("testerId", true, positive: true)!.Value; var comment = b.Str("comment");
            var t = await Load(db, tid, me);
            if ((await Statuses.Get(db)).CatOrNull(t.Status) is not ("REVIEW" or "TESTING")) throw ApiException.Bad("Only tasks under review can be forwarded to testing");
            if (!await db.Users.AnyAsync(u => u.Id == testerId && u.Status == "ACTIVE")) throw ApiException.Bad("The selected tester is not an active user");
            return HttpExt.Ok(TaskService.Row(await TaskService.ChangeStatus(db, ctx, t, Statuses.TestingKey, comment: comment, testerId: testerId)));
        });
        // tester → back to the reviewer with the result
        r.MapPost("/{id}/test-result", async (string id, HttpContext ctx, AppDb db) =>
        {
            var me = ctx.U(); var tid = HttpExt.IntId(id);
            var b = await Body.Read(ctx.Request);
            var result = b.Enum("result", new[] { "PASSED", "FAILED" }, true)!; var comment = b.Str("comment");
            var t = await Load(db, tid, me);
            var st = await Statuses.Get(db);
            if (st.CatOrNull(t.Status) != "TESTING") throw ApiException.Bad("This task is not waiting for testing");
            if (!TaskLogic.IsTester(t, me.Id, st)) throw ApiException.Forbidden("Only the assigned tester can record the test result");
            if (result == "FAILED" && string.IsNullOrEmpty(comment)) throw ApiException.Bad("Please describe what failed in testing");
            return HttpExt.Ok(TaskService.Row(await TaskService.ChangeStatus(db, ctx, t, "UNDER_REVIEW", comment: comment, testResult: result)));
        });
        // the tester cannot start because the build is not hosted yet
        Wf("hosting-pending", async (ctx, db, t, me, a) =>
        {
            var st = await Statuses.Get(db);
            if (!TaskLogic.IsTester(t, me.Id, st) && !Perms.IsManager(me)) await MustBeMember(db, me, t);
            return await TaskService.ChangeStatus(db, ctx, t, Statuses.HostingKey(st), a.Reason, a.Comment);
        });
        // hosting completed → back to the stage the task came from (testing with the same tester, review or development)
        Wf("hosting-done", async (ctx, db, t, me, a) =>
        {
            var st = await Statuses.Get(db);
            if (st.CatOrNull(t.Status) != "HOSTING") throw ApiException.Bad("This task is not waiting for hosting");
            if (!TaskLogic.CanCompleteHosting(t, me, await TaskLogic.IsMember(db, me.Id, t.Id), st)) throw ApiException.Forbidden("Only the tester or a manager can mark the hosting as completed");
            var back = t.HostingFrom != null && st.Map.TryGetValue(t.HostingFrom, out var f) && f.Active && f.Category is not ("DONE" or "CLOSED" or "HOSTING") && !(f.Category == "TESTING" && t.TesterId == null) ? f.Key : "IN_PROGRESS";
            return await TaskService.ChangeStatus(db, ctx, t, back, comment: a.Comment, hostingDone: true);
        });
        Wf("request-changes", async (ctx, db, t, me, a) =>
        {
            if (!Perms.Can(me, "TASK_REVIEW")) throw ApiException.Forbidden();
            if (string.IsNullOrEmpty(a.Comment)) throw ApiException.Bad("Please describe the changes required");
            if ((await Statuses.Get(db)).CatOrNull(t.Status) != "REVIEW") throw ApiException.Bad("Only tasks under review can be sent back for changes");
            return await TaskService.ChangeStatus(db, ctx, t, "IN_PROGRESS", comment: a.Comment);
        });
        Wf("reopen", async (ctx, db, t, me, a) =>
        {
            if (!Perms.Can(me, "TASK_REVIEW")) throw ApiException.Forbidden();
            if (string.IsNullOrEmpty(a.Reason)) throw ApiException.Bad("A reason is mandatory to reopen a task");
            var cat = (await Statuses.Get(db)).CatOrNull(t.Status);
            if (cat is not ("DONE" or "CLOSED")) throw ApiException.Bad("Only completed or closed tasks can be reopened");
            if (cat == "CLOSED")
            {
                var old = t.Status;
                t.Status = "IN_PROGRESS"; t.LastActivityAt = DateTime.UtcNow;
                db.TaskApprovals.Add(new TaskApproval { TaskId = t.Id, UserId = me.Id, Action = "REOPENED", Comment = a.Reason });
                await db.SaveChangesAsync();
                await Audit.Write(db, ctx, "TASK", t.Id, t.Code, "REOPEN", "status", old, "IN_PROGRESS", a.Reason);
                return t;
            }
            return await TaskService.ChangeStatus(db, ctx, t, "IN_PROGRESS", reason: a.Reason);
        });

        // ---------- duplicate / archive / delete ----------
        r.MapPost("/{id}/duplicate", async (string id, HttpContext ctx, AppDb db) =>
        {
            var me = ctx.U(); Perms.Require(me, "TASK_CREATE");
            var tid = HttpExt.IntId(id);
            var t = await Load(db, tid, me);
            var members = await db.TaskAssignments.Where(a => a.TaskId == tid && a.Role == "MEMBER" && a.Active).Select(a => a.UserId).ToListAsync();
            var copy = await TaskService.Create(db, ctx, me, new NewTask
            {
                Title = $"{t.Title} (Copy)", Description = t.Description, ProjectId = t.ProjectId, DepartmentId = t.DepartmentId, CategoryId = t.CategoryId,
                AssigneeId = t.AssigneeId, MemberIds = members, StartDate = D.Ymd(t.StartDate), PlannedEndDate = D.Ymd(t.PlannedEndDate),
                Priority = t.Priority, EstimatedHours = t.EstimatedHours, Tags = t.Tags.ToList(),
            });
            await Audit.Write(db, ctx, "TASK", copy.Id, copy.Code, "DUPLICATE", reason: $"Duplicated from {t.Code}");
            return HttpExt.Created(TaskService.Row(copy));
        });
        r.MapPost("/{id}/archive", async (string id, HttpContext ctx, AppDb db) =>
        {
            var me = ctx.U(); Perms.Require(me, "TASK_ARCHIVE");
            var tid = HttpExt.IntId(id);
            var b = await Body.Read(ctx.Request);
            var archived = b.Bool("archived", true)!.Value; var reason = b.Str("reason");
            var t = await Load(db, tid, me);
            t.IsArchived = archived; await db.SaveChangesAsync();
            await Audit.Write(db, ctx, "TASK", tid, t.Code, archived ? "ARCHIVE" : "UNARCHIVE", reason: reason);
            return HttpExt.Ok(new { ok = true });
        });
        r.MapDelete("/{id}", async (string id, HttpContext ctx, AppDb db) =>
        {
            var me = ctx.U(); Perms.Require(me, "TASK_DELETE");
            var tid = HttpExt.IntId(id);
            var b = await Body.Read(ctx.Request);
            var reason = b.Str("reason");
            if (reason == null || reason.Length < 3) throw ApiException.Bad("A reason is required to delete a task", new[] { "reason: A reason is required to delete a task" });
            var t = await Load(db, tid, me);
            t.DeletedAt = DateTime.UtcNow; t.DeletedById = me.Id;
            await db.SaveChangesAsync();
            await db.ActiveTimers.Where(x => x.TaskId == tid).ExecuteDeleteAsync();
            await Audit.Write(db, ctx, "TASK", tid, t.Code, "DELETE", reason: reason, oldValue: new { title = t.Title, status = t.Status });
            return HttpExt.Ok(new { ok = true });
        });
        r.MapPost("/{id}/restore", async (string id, HttpContext ctx, AppDb db) =>
        {
            Perms.Require(ctx.U(), "TASK_DELETE");
            var tid = HttpExt.IntId(id);
            var t = await db.Tasks.FirstOrDefaultAsync(x => x.Id == tid) ?? throw ApiException.NotFound("Record not found");
            t.DeletedAt = null; t.DeletedById = null; await db.SaveChangesAsync();
            await Audit.Write(db, ctx, "TASK", tid, t.Code, "RESTORE");
            return HttpExt.Ok(new { ok = true });
        });

        // ---------- bulk ----------
        r.MapPost("/bulk/update", async (HttpContext ctx, AppDb db) =>
        {
            var me = ctx.U(); Perms.Require(me, "TASK_EDIT_ANY");
            var b = await Body.Read(ctx.Request);
            var ids = b.IntList("ids");
            if (ids.Count < 1 || ids.Count > 500) throw ApiException.Bad("ids: Select between 1 and 500 tasks");
            var action = b.Enum("action", new[] { "status", "priority", "assignee", "revisedEndDate", "archive", "unarchive", "delete", "project", "department" }, true)!;
            var raw = b.Raw("value"); var value = raw == null ? null : raw is JsonValue jv && jv.TryGetValue<string>(out var sv) ? sv : raw.ToJsonString();
            var reason = b.Str("reason");
            if (action == "delete" && !Perms.Can(me, "TASK_DELETE")) throw ApiException.Forbidden();
            if (action == "delete" && string.IsNullOrEmpty(reason)) throw ApiException.Bad("A reason is required to delete tasks");
            var ok = 0; var errors = new List<object>();
            foreach (var id in ids)
            {
                try
                {
                    var t = await db.Tasks.FirstOrDefaultAsync(x => x.Id == id);
                    if (t == null || t.DeletedAt != null) continue;
                    switch (action)
                    {
                        case "status": await TaskService.ChangeStatus(db, ctx, t, value ?? "", reason ?? "Bulk update"); break;
                        case "assignee": await Reassign(db, ctx, t, t.AssigneeId, int.TryParse(value, out var nu) && nu > 0 ? nu : null, reason ?? "Bulk reassignment"); break;
                        case "archive": case "unarchive":
                            t.IsArchived = action == "archive"; await db.SaveChangesAsync();
                            await Audit.Write(db, ctx, "TASK", id, t.Code, action.ToUpperInvariant(), reason: reason ?? "Bulk"); break;
                        case "delete":
                            t.DeletedAt = DateTime.UtcNow; t.DeletedById = me.Id; await db.SaveChangesAsync();
                            await db.ActiveTimers.Where(x => x.TaskId == id).ExecuteDeleteAsync();
                            await Audit.Write(db, ctx, "TASK", id, t.Code, "DELETE", reason: reason); break;
                        default:
                            var field = action switch { "priority" => "priority", "revisedEndDate" => "revisedEndDate", "project" => "projectId", _ => "departmentId" };
                            var before = Snap.Of(t, new[] { field });
                            if (field == "priority") { if (!Priorities.Contains(value)) throw ApiException.Bad("Invalid priority"); t.Priority = value!; }
                            else if (field == "revisedEndDate") { t.RevisedEndDate = D.Parse(value); t.OverdueNotifiedAt = null; }
                            else if (field == "projectId") t.ProjectId = int.TryParse(value, out var p) && p > 0 ? p : null;
                            else t.DepartmentId = int.TryParse(value, out var dd) && dd > 0 ? dd : null;
                            await db.SaveChangesAsync();
                            await Audit.Diff(db, ctx, "TASK", id, t.Code, before, Snap.Of(t, new[] { field }), new[] { field }, "BULK_UPDATE", reason);
                            if (field == "revisedEndDate")
                                await Notify.Send(db, await TaskLogic.Team(db, id), "DEADLINE_CHANGED", $"Deadline changed for {t.Code}", $"New deadline: {value}", TaskService.Link(t), id, me.Id);
                            break;
                    }
                    ok++;
                }
                catch (Exception e) when (e is ApiException or DbUpdateException)
                {
                    db.ChangeTracker.Clear();
                    errors.Add(new { id, error = e is DbUpdateException ? "Invalid value" : e.Message });
                }
            }
            return HttpExt.Ok(new { updated = ok, errors });
        });

        // ---------- dependencies ----------
        r.MapPost("/{id}/dependencies", async (string id, HttpContext ctx, AppDb db) =>
        {
            var me = ctx.U(); Perms.Require(me, "TASK_EDIT_ANY");
            var tid = HttpExt.IntId(id);
            var dep = (await Body.Read(ctx.Request)).Int("dependsOnId", true, positive: true)!.Value;
            var t = await Load(db, tid, me);
            if (dep == tid) throw ApiException.Bad("A task cannot depend on itself");
            if (!await db.Tasks.AnyAsync(x => x.Id == dep)) throw ApiException.NotFound("Task not found");
            if (await WouldCycle(db, tid, dep)) throw ApiException.Bad("This dependency would create a circular chain");
            if (!await db.TaskDependencies.AnyAsync(x => x.TaskId == tid && x.DependsOnId == dep)) { db.TaskDependencies.Add(new TaskDependency { TaskId = tid, DependsOnId = dep }); await db.SaveChangesAsync(); }
            await Audit.Write(db, ctx, "TASK", tid, t.Code, "DEPENDENCY_ADDED", newValue: dep);
            return HttpExt.Ok(new { ok = true });
        });
        r.MapDelete("/{id}/dependencies/{depId}", async (string id, string depId, HttpContext ctx, AppDb db) =>
        {
            var me = ctx.U(); Perms.Require(me, "TASK_EDIT_ANY");
            var tid = HttpExt.IntId(id); var did = HttpExt.IntId(depId);
            var t = await Load(db, tid, me);
            await db.TaskDependencies.Where(x => x.Id == did && x.TaskId == tid).ExecuteDeleteAsync();
            await Audit.Write(db, ctx, "TASK", tid, t.Code, "DEPENDENCY_REMOVED", oldValue: did);
            return HttpExt.Ok(new { ok = true });
        });

        // ---------- comments ----------
        r.MapGet("/{id}/comments", async (string id, HttpContext ctx, AppDb db) =>
        {
            var me = ctx.U(); var tid = HttpExt.IntId(id);
            await Load(db, tid, me);
            var q = db.TaskComments.AsNoTracking().Where(c => c.TaskId == tid);
            if (!Perms.IsManager(me)) q = q.Where(c => !c.IsInternal);
            var rows = await q.OrderBy(c => c.CreatedAt).Select(c => new { c.Id, c.TaskId, c.UserId, c.Body, c.IsInternal, c.CreatedAt, user = new { id = c.User!.Id, name = c.User.Name, role = c.User.Role } }).ToListAsync();
            return HttpExt.Ok(rows);
        });
        r.MapPost("/{id}/comments", async (string id, HttpContext ctx, AppDb db) =>
        {
            var me = ctx.U(); var tid = HttpExt.IntId(id);
            var b = await Body.Read(ctx.Request);
            var body = b.Str("body", true, 1, 5000)!; var internalFlag = b.Bool("isInternal") ?? false;
            var t = await Load(db, tid, me);
            var c = new TaskComment { TaskId = tid, UserId = me.Id, Body = body, IsInternal = Perms.IsManager(me) && internalFlag };
            db.TaskComments.Add(c); t.LastActivityAt = DateTime.UtcNow; await db.SaveChangesAsync();
            await Audit.Write(db, ctx, "COMMENT", tid, t.Code, "COMMENT_ADDED", newValue: body.Length > 200 ? body[..200] : body);
            var team = await TaskLogic.Team(db, tid);
            var snippet = body.Length > 140 ? body[..140] : body;
            if (Perms.IsManager(me)) { if (!c.IsInternal) await Notify.Send(db, team, "COMMENT", $"New comment on {t.Code}", $"{me.Name}: {snippet}", TaskService.Link(t), tid, me.Id); }
            else await Notify.Send(db, (await Notify.ManagersFor(db, t)).Concat(team), "COMMENT", $"New comment on {t.Code}", $"{me.Name}: {snippet}", TaskService.Link(t), tid, me.Id);
            return HttpExt.Created(new { c.Id, c.TaskId, c.UserId, c.Body, c.IsInternal, c.CreatedAt, user = new { id = me.Id, name = me.Name, role = me.Role } });
        });

        r.MapGet("/{id}/approvals", async (string id, HttpContext ctx, AppDb db) =>
        {
            var tid = HttpExt.IntId(id);
            await Load(db, tid, ctx.U());
            return HttpExt.Ok(await Approvals(db, tid));
        });
    }

    static async Task<List<Obj>> Approvals(AppDb db, int tid) =>
        (await db.TaskApprovals.AsNoTracking().Include(a => a.User).Where(a => a.TaskId == tid).OrderByDescending(a => a.CreatedAt).ThenByDescending(a => a.Id).ToListAsync())
        .Select(a => new Obj { ["id"] = a.Id, ["taskId"] = a.TaskId, ["userId"] = a.UserId, ["action"] = a.Action, ["comment"] = a.Comment, ["createdAt"] = a.CreatedAt, ["user"] = new { id = a.User!.Id, name = a.User.Name } }).ToList();

    static async Task CheckRefs(AppDb db, TaskForm f)
    {
        if (f.ProjectId is int p && !await db.Projects.AnyAsync(x => x.Id == p)) throw ApiException.Bad("projectId: Unknown project");
        if (f.DepartmentId is int d && !await db.Departments.AnyAsync(x => x.Id == d)) throw ApiException.Bad("departmentId: Unknown department");
        if (f.CategoryId is int c && !await db.TaskCategories.AnyAsync(x => x.Id == c)) throw ApiException.Bad("categoryId: Unknown category");
        if (f.MemberIds.Count > 0 && await db.Users.CountAsync(u => f.MemberIds.Contains(u.Id)) != f.MemberIds.Distinct().Count()) throw ApiException.Bad("memberIds: Unknown user");
        if (f.DependencyIds.Count > 0 && await db.Tasks.CountAsync(t => f.DependencyIds.Contains(t.Id)) != f.DependencyIds.Distinct().Count()) throw ApiException.Bad("dependencyIds: Unknown task");
    }

    public static async Task Reassign(AppDb db, HttpContext ctx, TaskItem task, int? oldAssignee, int? newAssigneeId, string? reason)
    {
        var me = ctx.U();
        if (newAssigneeId is int n && !await db.Users.AnyAsync(u => u.Id == n && u.Status == "ACTIVE")) throw ApiException.Bad("New assignee is not an active user");
        await using (var tx = await db.Database.BeginTransactionAsync())
        {
            var now = DateTime.UtcNow;
            await db.TaskAssignments.Where(a => a.TaskId == task.Id && a.Role == "PRIMARY" && a.Active).ExecuteUpdateAsync(s => s.SetProperty(a => a.Active, false).SetProperty(a => a.UnassignedAt, now));
            if (newAssigneeId is int nn)
            {
                await db.TaskAssignments.Where(a => a.TaskId == task.Id && a.UserId == nn && a.Active).ExecuteUpdateAsync(s => s.SetProperty(a => a.Active, false).SetProperty(a => a.UnassignedAt, now));
                db.TaskAssignments.Add(new TaskAssignment { TaskId = task.Id, UserId = nn, Role = "PRIMARY", AssignedById = me.Id });
            }
            task.AssigneeId = newAssigneeId;
            await db.SaveChangesAsync();
            await Audit.Write(db, ctx, "TASK", task.Id, task.Code, "REASSIGN", "assigneeId", oldAssignee, newAssigneeId, reason);
            await tx.CommitAsync();
        }
        if (newAssigneeId != null) await Notify.Send(db, newAssigneeId, "TASK_REASSIGNED", $"Task reassigned to you: {task.Code}", task.Title, TaskService.Link(task), task.Id, me.Id);
        if (oldAssignee != null) await Notify.Send(db, oldAssignee, "TASK_REASSIGNED", $"{task.Code} was reassigned", $"This task is no longer assigned to you{(reason != null ? $" — {reason}" : "")}", TaskService.Link(task), task.Id, me.Id);
    }

    static async Task SyncMembers(AppDb db, HttpContext ctx, TaskItem task, List<int> memberIds)
    {
        var me = ctx.U();
        var want = memberIds.Where(x => x != task.AssigneeId).ToHashSet();
        var cur = await db.TaskAssignments.Where(a => a.TaskId == task.Id && a.Role == "MEMBER" && a.Active).ToListAsync();
        var curIds = cur.Select(c => c.UserId).ToHashSet();
        var added = want.Where(x => !curIds.Contains(x)).ToList();
        var removed = cur.Where(c => !want.Contains(c.UserId)).ToList();
        foreach (var c in removed) { c.Active = false; c.UnassignedAt = DateTime.UtcNow; }
        foreach (var uid in added) db.TaskAssignments.Add(new TaskAssignment { TaskId = task.Id, UserId = uid, Role = "MEMBER", AssignedById = me.Id });
        await db.SaveChangesAsync();
        if (added.Count > 0 || removed.Count > 0)
        {
            await Audit.Write(db, ctx, "TASK", task.Id, task.Code, "MEMBERS_CHANGED", "members", curIds.ToList(), want.ToList());
            await Notify.Send(db, added.Select(x => (int?)x), "TASK_ASSIGNED", $"Added to task {task.Code}", task.Title, TaskService.Link(task), task.Id, me.Id);
        }
    }

    static async Task<bool> WouldCycle(AppDb db, int taskId, int dependsOnId)
    {
        var seen = new HashSet<int>(); var stack = new Stack<int>(); stack.Push(dependsOnId);
        while (stack.Count > 0)
        {
            var cur = stack.Pop();
            if (cur == taskId) return true;
            if (!seen.Add(cur)) continue;
            foreach (var d in await db.TaskDependencies.Where(x => x.TaskId == cur).Select(x => x.DependsOnId).ToListAsync()) stack.Push(d);
        }
        return false;
    }

    static async Task SyncDeps(AppDb db, HttpContext ctx, TaskItem task, List<int> depIds)
    {
        var want = depIds.Where(x => x != task.Id).ToHashSet();
        var cur = await db.TaskDependencies.Where(x => x.TaskId == task.Id).ToListAsync();
        db.TaskDependencies.RemoveRange(cur.Where(c => !want.Contains(c.DependsOnId)));
        await db.SaveChangesAsync();
        var curIds = cur.Select(c => c.DependsOnId).ToHashSet();
        foreach (var d in want)
        {
            if (curIds.Contains(d)) continue;
            if (await WouldCycle(db, task.Id, d)) throw ApiException.Bad("This dependency would create a circular chain");
            db.TaskDependencies.Add(new TaskDependency { TaskId = task.Id, DependsOnId = d });
            await db.SaveChangesAsync();
        }
        if (!curIds.OrderBy(x => x).SequenceEqual(want.OrderBy(x => x)))
            await Audit.Write(db, ctx, "TASK", task.Id, task.Code, "DEPENDENCIES_CHANGED", "dependencies", curIds.ToList(), want.ToList());
    }
}
