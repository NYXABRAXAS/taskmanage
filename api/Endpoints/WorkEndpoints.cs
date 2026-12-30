namespace ProHorizon.TaskPortal.Endpoints;

/// <summary>Daily progress updates, attachments and time tracking.</summary>
public static class WorkEndpoints
{
    static readonly string[] BlockerTypes = { "", "CLIENT", "BANK", "INTERNAL", "TECHNICAL", "OTHER" };

    public static Obj AttachmentRow(TaskAttachment a) => new()
    {
        ["id"] = a.Id, ["taskId"] = a.TaskId, ["updateId"] = a.UpdateId, ["uploadedById"] = a.UploadedById, ["fileName"] = a.FileName, ["mimeType"] = a.MimeType,
        ["size"] = a.Size, ["createdAt"] = a.CreatedAt, ["uploadedBy"] = a.UploadedBy == null ? null : new { id = a.UploadedBy.Id, name = a.UploadedBy.Name },
    };
    static Obj UpdateRow(TaskUpdate u, StatusSet st) => new()
    {
        ["id"] = u.Id, ["taskId"] = u.TaskId, ["userId"] = u.UserId, ["updateDate"] = u.UpdateDate, ["summary"] = u.Summary, ["workCompleted"] = u.WorkCompleted,
        ["remainingWork"] = u.RemainingWork, ["progress"] = u.Progress, ["hoursSpent"] = (double)u.HoursSpent, ["status"] = u.Status, ["statusLabel"] = st.Label(u.Status),
        ["blockers"] = u.Blockers, ["blockerType"] = u.BlockerType, ["expectedCompletionDate"] = u.ExpectedCompletionDate, ["nextDayPlan"] = u.NextDayPlan, ["createdAt"] = u.CreatedAt,
        ["user"] = u.User == null ? null : new { id = u.User.Id, name = u.User.Name },
        ["task"] = u.Task == null ? null : new { id = u.Task.Id, code = u.Task.Code, title = u.Task.Title, project = u.Task.Project == null ? null : new { name = u.Task.Project.Name } },
        ["attachments"] = u.Attachments.Where(a => a.DeletedAt == null).Select(AttachmentRow).ToList(),
    };
    static Obj TimeRow(TimeEntry e) => new()
    {
        ["id"] = e.Id, ["taskId"] = e.TaskId, ["userId"] = e.UserId, ["entryDate"] = e.EntryDate, ["startedAt"] = e.StartedAt, ["endedAt"] = e.EndedAt, ["minutes"] = e.Minutes,
        ["source"] = e.Source, ["approval"] = e.Approval, ["approvedById"] = e.ApprovedById, ["note"] = e.Note, ["createdAt"] = e.CreatedAt, ["hours"] = e.Minutes / 60.0,
        ["user"] = e.User == null ? null : new { id = e.User.Id, name = e.User.Name },
        ["task"] = e.Task == null ? null : new { id = e.Task.Id, code = e.Task.Code, title = e.Task.Title },
        ["approvedBy"] = e.ApprovedBy == null ? null : new { id = e.ApprovedBy.Id, name = e.ApprovedBy.Name },
    };

    public static void Map(RouteGroupBuilder api)
    {
        // ---------------- daily updates ----------------
        api.MapPost("/tasks/{id}/updates", async (string id, HttpContext ctx, AppDb db) =>
        {
            var me = ctx.U(); var tid = HttpExt.IntId(id);
            var b = await Body.Read(ctx.Request);
            var updateDateIn = b.Date("updateDate");
            var summary = b.Str("summary", true, 3, msg: "Today's work summary is required")!;
            var workCompleted = b.Str("workCompleted"); var remainingWork = b.Str("remainingWork");
            var progress = b.Int("progress", true, 0, 100)!.Value;
            var hours = b.Dec("hoursSpent", true, 0, 24)!.Value;
            var status = b.Str("status", true, 1)!;
            var blockers = b.Str("blockers");
            var blockerType = b.Enum("blockerType", BlockerTypes);
            var expected = b.Date("expectedCompletionDate");
            var nextDayPlan = b.Str("nextDayPlan");

            var task = await db.Tasks.FirstOrDefaultAsync(x => x.Id == tid);
            if (task == null || task.DeletedAt != null) throw ApiException.NotFound("Task not found");
            if (!await TaskLogic.IsMember(db, me.Id, tid) && !Perms.IsManager(me)) throw ApiException.Forbidden("You can only update tasks assigned to you");
            var st = await Statuses.Get(db);
            if (st.CatOrNull(task.Status) is "DONE" or "CLOSED") throw ApiException.Bad("This task is closed. Ask a manager to reopen it before adding updates.");
            var s = await Cfg.Get(db);
            var today = D.TodayStr();
            var updateDate = updateDateIn ?? today;
            if (string.CompareOrdinal(updateDate, today) > 0) throw ApiException.Bad("Update date cannot be in the future");
            if (!Perms.IsManager(me) && string.CompareOrdinal(updateDate, D.AddDays(today, -s.MaxUpdateBackdateDays)) < 0) throw ApiException.Bad($"Updates can be back-dated by at most {s.MaxUpdateBackdateDays} day(s)");
            if (!st.Map.ContainsKey(status)) throw ApiException.Bad("Unknown status");
            if (status != task.Status && st.Cat(status) == "TESTING") throw ApiException.Bad(TaskService.NeedsTester);
            // employees cannot complete or close a task themselves: "Completed" submits it to the manager for approval (Under Review, 100%).
            // Checked before anything is saved, so a refused status never leaves a half-saved update behind.
            var submittedForReview = false;
            if (!Perms.IsManager(me))
            {
                var toCat = st.Cat(status); var fromCat = st.Cat(task.Status);
                if (fromCat == "TESTING" && status != task.Status) throw ApiException.Forbidden("This task is in testing. Wait for the test result.");
                if (fromCat == "HOSTING" && status != task.Status && st.CatOrNull(task.HostingFrom) is "TESTING" or "REVIEW" && st.Cat(status) != "HOSTING") throw ApiException.Forbidden("This task is waiting for hosting. It continues once hosting is completed.");
                if (toCat == "DONE")
                {
                    if (fromCat != "REVIEW") submittedForReview = true;
                    status = st.List.FirstOrDefault(x => x.Active && x.Category == "REVIEW")?.Key ?? throw ApiException.Bad("No review status is configured. Ask the administrator.");
                    progress = 100; toCat = "REVIEW";
                }
                if (toCat == "CLOSED") throw ApiException.Forbidden("Only a manager can cancel or close a task.");
                if (fromCat == "REVIEW" && toCat != "REVIEW") throw ApiException.Forbidden("This task is under review. Wait for the manager's decision.");
            }

            var files = ctx.Request.HasFormContentType ? (await ctx.Request.ReadFormAsync()).Files : null;
            var saved = files is { Count: > 0 } ? await Uploads.SaveAll(db, files) : new List<Uploads.Saved>();
            try
            {
                var ud = D.Parse(updateDate)!.Value;
                // hours: the daily update total for the day; time already logged that day (timer/manual/earlier updates) is subtracted
                var logged = await db.TimeEntries.Where(e => e.TaskId == tid && e.UserId == me.Id && e.EntryDate == ud && (e.Source == "TIMER" || e.Source == "MANUAL" || e.Source == "DAILY_UPDATE") && e.Approval != "REJECTED").SumAsync(e => (int?)e.Minutes) ?? 0;
                var extra = Math.Max(0, (int)Math.Round(hours * 60, MidpointRounding.AwayFromZero) - logged);
                TaskUpdate upd;
                var oldProgress = task.Progress;
                await using (var tx = await db.Database.BeginTransactionAsync())
                {
                    upd = new TaskUpdate
                    {
                        TaskId = tid, UserId = me.Id, UpdateDate = ud, Summary = summary, WorkCompleted = workCompleted, RemainingWork = remainingWork, Progress = progress,
                        HoursSpent = hours, Status = status, Blockers = blockers, BlockerType = string.IsNullOrEmpty(blockerType) ? null : blockerType,
                        ExpectedCompletionDate = D.Parse(expected), NextDayPlan = nextDayPlan,
                    };
                    db.TaskUpdates.Add(upd);
                    await db.SaveChangesAsync();
                    if (extra > 0) db.TimeEntries.Add(new TimeEntry { TaskId = tid, UserId = me.Id, EntryDate = ud, Minutes = extra, Source = "DAILY_UPDATE", Approval = "APPROVED", Note = $"Daily update #{upd.Id}" });
                    foreach (var f in saved)
                        db.TaskAttachments.Add(new TaskAttachment { TaskId = tid, UpdateId = upd.Id, UploadedById = me.Id, FileName = Cut(f.OriginalName, 200), StoredName = f.StoredName, MimeType = Uploads.MimeFor(f.OriginalName), Size = f.Size });
                    task.Progress = progress; task.LastActivityAt = DateTime.UtcNow; task.AcceptedAt ??= DateTime.UtcNow;
                    await db.SaveChangesAsync();
                    await Audit.Write(db, ctx, "TASK", tid, task.Code, "PROGRESS_UPDATE", "progress", oldProgress, progress, Cut(summary, 300));
                    if (extra > 0) await Audit.Write(db, ctx, "TIME", tid, task.Code, "TIME_LOGGED", newValue: new { minutes = extra, date = updateDate, source = "DAILY_UPDATE" });
                    await tx.CommitAsync();
                }
                if (status != task.Status) await TaskService.ChangeStatus(db, ctx, await db.Tasks.AsNoTracking().FirstAsync(x => x.Id == tid), status, comment: summary, progress: progress);
                var mgrs = await Notify.ManagersFor(db, task);
                await Notify.Send(db, mgrs, "PROGRESS_UPDATE", $"{task.Code}: progress {progress}%", $"{me.Name}: {Cut(summary, 140)}", TaskService.Link(task), tid, me.Id);
                if (blockers != null) await Notify.Send(db, mgrs, "BLOCKER", $"Blocker reported on {task.Code}", $"{me.Name}: {Cut(blockers, 160)}", TaskService.Link(task), tid, me.Id);
                return HttpExt.Created(new { upd.Id, upd.TaskId, upd.UserId, upd.UpdateDate, upd.Summary, upd.Progress, hoursSpent = (double)upd.HoursSpent, upd.Status, upd.CreatedAt, submittedForReview });
            }
            catch { await Uploads.Delete(db, saved); throw; }
        });

        api.MapGet("/tasks/{id}/updates", async (string id, HttpContext ctx, AppDb db) =>
        {
            var tid = HttpExt.IntId(id);
            var task = await db.Tasks.AsNoTracking().FirstOrDefaultAsync(x => x.Id == tid);
            if (task == null || !await TaskLogic.CanView(db, ctx.U(), task)) throw ApiException.NotFound("Task not found");
            var st = await Statuses.Get(db);
            var ups = await db.TaskUpdates.AsNoTracking().AsSplitQuery().Include(u => u.User).Include(u => u.Attachments).Where(u => u.TaskId == tid)
                .OrderByDescending(u => u.UpdateDate).ThenByDescending(u => u.CreatedAt).ToListAsync();
            return HttpExt.Ok(ups.Select(u => UpdateRow(u, st)));
        });

        api.MapGet("/updates", async (HttpContext ctx, AppDb db) =>
        {
            var me = ctx.U(); var r = ctx.Request;
            var from = r.Q("from") ?? r.Q("date") ?? D.TodayStr(); var to = r.Q("to") ?? r.Q("date") ?? from;
            var f = D.Parse(from) ?? throw ApiException.Bad("Invalid date"); var t = D.Parse(to) ?? throw ApiException.Bad("Invalid date");
            var q = db.TaskUpdates.AsNoTracking().Where(u => u.UpdateDate >= f && u.UpdateDate <= t && u.Task!.DeletedAt == null);
            if (!Perms.SeesAll(me)) q = q.Where(u => u.UserId == me.Id);
            else if (int.TryParse(r.Q("userId"), out var uid)) q = q.Where(u => u.UserId == uid);
            if (int.TryParse(r.Q("taskId"), out var tid)) q = q.Where(u => u.TaskId == tid);
            if (r.Q("blockers") == "1") q = q.Where(u => u.Blockers != null);
            var st = await Statuses.Get(db);
            var ups = await q.AsSplitQuery().Include(u => u.User).Include(u => u.Task).ThenInclude(x => x!.Project).Include(u => u.Attachments)
                .OrderByDescending(u => u.UpdateDate).ThenByDescending(u => u.CreatedAt).Take(1000).ToListAsync();
            return HttpExt.Ok(ups.Select(u => UpdateRow(u, st)));
        });

        api.MapGet("/updates/my-status", async (HttpContext ctx, AppDb db) =>
        {
            var me = ctx.U(); var date = ctx.Request.Q("date") ?? D.TodayStr();
            var d = D.Parse(date) ?? throw ApiException.Bad("Invalid date");
            var ids = await db.TaskUpdates.Where(u => u.UserId == me.Id && u.UpdateDate == d).Select(u => u.TaskId).Distinct().ToListAsync();
            var mins = await db.TimeEntries.Where(e => e.UserId == me.Id && e.EntryDate == d && e.Approval == "APPROVED").SumAsync(e => (int?)e.Minutes) ?? 0;
            var (start, end) = D.DayRange(d);
            return HttpExt.Ok(new { date, updatedTaskIds = ids, hoursToday = mins / 60.0, range = new { start, end } });
        });

        // ---------------- attachments ----------------
        api.MapPost("/tasks/{id}/attachments", async (string id, HttpContext ctx, AppDb db) =>
        {
            var me = ctx.U(); var tid = HttpExt.IntId(id);
            var task = await db.Tasks.FirstOrDefaultAsync(x => x.Id == tid);
            var ok = task != null && task.DeletedAt == null && (Perms.IsManager(me) || await TaskLogic.IsMember(db, me.Id, tid) || TaskLogic.IsTester(task, me.Id, await Statuses.Get(db)));
            if (!ok) throw ApiException.Forbidden("You cannot add files to this task");
            if (!ctx.Request.HasFormContentType) throw ApiException.Bad("No files uploaded");
            var files = (await ctx.Request.ReadFormAsync()).Files;
            if (files.Count == 0) throw ApiException.Bad("No files uploaded");
            var saved = await Uploads.SaveAll(db, files);
            var output = new List<Obj>();
            try
            {
                foreach (var f in saved)
                {
                    var a = new TaskAttachment { TaskId = tid, UploadedById = me.Id, FileName = Cut(f.OriginalName, 200), StoredName = f.StoredName, MimeType = Uploads.MimeFor(f.OriginalName), Size = f.Size };
                    db.TaskAttachments.Add(a); await db.SaveChangesAsync();
                    await Audit.Write(db, ctx, "ATTACHMENT", tid, task!.Code, "ATTACHMENT_ADDED", newValue: f.OriginalName);
                    output.Add(AttachmentRow(a));
                }
            }
            catch { await Uploads.Delete(db, saved); throw; }
            return HttpExt.Created(output);
        });
        api.MapGet("/attachments/{id}/download", async (string id, HttpContext ctx, AppDb db) =>
        {
            var aid = HttpExt.IntId(id);
            var a = await db.TaskAttachments.AsNoTracking().Include(x => x.Task).FirstOrDefaultAsync(x => x.Id == aid);
            if (a == null || a.DeletedAt != null || !await TaskLogic.CanView(db, ctx.U(), a.Task!)) throw ApiException.NotFound("File not found");
            var content = await Uploads.Read(db, a.StoredName) ?? throw ApiException.NotFound("File is missing from storage");
            var inline = ctx.Request.Q("inline") == "1" && (a.MimeType.StartsWith("image/") || a.MimeType == "application/pdf");
            ctx.Response.Headers["X-Content-Type-Options"] = "nosniff";
            ctx.Response.Headers.ContentDisposition = $"{(inline ? "inline" : "attachment")}; filename=\"{Uri.EscapeDataString(a.FileName)}\"; filename*=UTF-8''{Uri.EscapeDataString(a.FileName)}";
            return Results.File(content, a.MimeType);
        });
        api.MapDelete("/attachments/{id}", async (string id, HttpContext ctx, AppDb db) =>
        {
            var me = ctx.U(); var aid = HttpExt.IntId(id);
            var a = await db.TaskAttachments.Include(x => x.Task).FirstOrDefaultAsync(x => x.Id == aid);
            if (a == null || a.DeletedAt != null) throw ApiException.NotFound("File not found");
            if (!Perms.IsManager(me) && a.UploadedById != me.Id) throw ApiException.Forbidden();
            a.DeletedAt = DateTime.UtcNow; await db.SaveChangesAsync();
            await Audit.Write(db, ctx, "ATTACHMENT", a.TaskId, a.Task!.Code, "ATTACHMENT_REMOVED", oldValue: a.FileName);
            return HttpExt.Ok(new { ok = true });
        });

        // ---------------- time tracking ----------------
        var time = api.MapGroup("/time");
        time.MapGet("/timer", async (HttpContext ctx, AppDb db) => HttpExt.Ok(TimerView(await GetTimer(db, ctx.U().Id))));
        time.MapPost("/timer/start", async (HttpContext ctx, AppDb db) =>
        {
            var me = ctx.U();
            var taskId = (await Body.Read(ctx.Request)).Int("taskId", true, positive: true)!.Value;
            var task = await AssertMember(db, me, taskId);
            var existing = await GetTimer(db, me.Id);
            if (existing != null)
            {
                if (existing.TaskId == task.Id && existing.State == "RUNNING") return HttpExt.Ok(TimerView(existing));
                await StopTimer(db, ctx, existing, "Auto-stopped when another timer started");
            }
            db.ActiveTimers.Add(new ActiveTimer { UserId = me.Id, TaskId = task.Id, State = "RUNNING", SegmentStartedAt = DateTime.UtcNow });
            await db.SaveChangesAsync();
            await Audit.Write(db, ctx, "TIME", task.Id, task.Code, "TIMER_START");
            if ((await Statuses.Get(db)).CatOrNull(task.Status) == "OPEN") await TaskService.ChangeStatus(db, ctx, task, "IN_PROGRESS", comment: "Started work (timer)");
            return HttpExt.Ok(TimerView(await GetTimer(db, me.Id)));
        });
        time.MapPost("/timer/pause", async (HttpContext ctx, AppDb db) =>
        {
            var me = ctx.U();
            var t = await db.ActiveTimers.Include(x => x.Task).FirstOrDefaultAsync(x => x.UserId == me.Id);
            if (t == null || t.State != "RUNNING") throw ApiException.Bad("No running timer");
            var add = (int)Math.Floor((DateTime.UtcNow - t.SegmentStartedAt!.Value).TotalSeconds);
            t.State = "PAUSED"; t.AccumulatedSecs += add; t.SegmentStartedAt = null;
            await db.SaveChangesAsync();
            await Audit.Write(db, ctx, "TIME", t.TaskId, t.Task!.Code, "TIMER_PAUSE", newValue: new { elapsedSecs = t.AccumulatedSecs });
            return HttpExt.Ok(TimerView(await GetTimer(db, me.Id)));
        });
        time.MapPost("/timer/resume", async (HttpContext ctx, AppDb db) =>
        {
            var me = ctx.U();
            var t = await db.ActiveTimers.Include(x => x.Task).FirstOrDefaultAsync(x => x.UserId == me.Id);
            if (t == null || t.State != "PAUSED") throw ApiException.Bad("No paused timer");
            t.State = "RUNNING"; t.SegmentStartedAt = DateTime.UtcNow;
            await db.SaveChangesAsync();
            await Audit.Write(db, ctx, "TIME", t.TaskId, t.Task!.Code, "TIMER_RESUME");
            return HttpExt.Ok(TimerView(await GetTimer(db, me.Id)));
        });
        time.MapPost("/timer/stop", async (HttpContext ctx, AppDb db) =>
        {
            var me = ctx.U();
            var note = (await Body.Read(ctx.Request)).Str("note", max: 500);
            var t = await GetTimer(db, me.Id) ?? throw ApiException.Bad("No active timer");
            var entry = await StopTimer(db, ctx, t, note);
            return HttpExt.Ok(new { entry = entry == null ? null : TimeRow(entry), message = entry != null ? $"Logged {entry.Minutes / 60.0:0.00} h on {t.Task!.Code}" : "Timer stopped (less than a minute, nothing logged)" });
        });

        time.MapPost("/manual", async (HttpContext ctx, AppDb db) =>
        {
            var me = ctx.U();
            var b = await Body.Read(ctx.Request);
            var taskId = b.Int("taskId", true, positive: true)!.Value;
            var date = b.Date("date", true)!;
            var hours = b.Dec("hours", true, 0.25m, 16m, "Minimum 0.25 h", "Maximum 16 h per entry")!.Value;
            var note = b.Str("note", true, 3, msg: "Please describe the work")!;
            var userId = b.Int("userId", positive: true);
            var s = await Cfg.Get(db);
            if (!(Perms.Can(me, "MANUAL_TIME") || s.AllowEmployeeManualTime)) throw ApiException.Forbidden("Manual time entry is not enabled for your account");
            var forUser = userId.HasValue && Perms.IsManager(me) ? userId.Value : me.Id;
            var task = await db.Tasks.FirstOrDefaultAsync(x => x.Id == taskId);
            if (task == null || task.DeletedAt != null) throw ApiException.NotFound("Task not found");
            if (forUser == me.Id && !Perms.IsManager(me) && !await TaskLogic.IsMember(db, me.Id, task.Id)) throw ApiException.Forbidden("You can only log time on tasks assigned to you");
            if (forUser != me.Id && !await db.Users.AnyAsync(u => u.Id == forUser)) throw ApiException.Bad("userId: Unknown user");
            if (string.CompareOrdinal(date, D.TodayStr()) > 0) throw ApiException.Bad("Cannot log time in the future");
            var needsApproval = !Perms.Can(me, "TIME_APPROVE") && s.ManualTimeNeedsApproval;
            var e = new TimeEntry
            {
                TaskId = task.Id, UserId = forUser, EntryDate = D.Parse(date)!.Value, Minutes = (int)Math.Round(hours * 60, MidpointRounding.AwayFromZero), Source = "MANUAL",
                Approval = needsApproval ? "PENDING" : "APPROVED", ApprovedById = needsApproval ? null : me.Id, Note = note,
            };
            db.TimeEntries.Add(e); await db.SaveChangesAsync();
            await Audit.Write(db, ctx, "TIME", task.Id, task.Code, "MANUAL_TIME", newValue: new { hours = (double)hours, date, userId = forUser, approval = e.Approval }, reason: note);
            if (needsApproval) await Notify.Send(db, await Notify.ManagersFor(db, task), "TIME_APPROVAL", $"Manual time needs approval ({task.Code})", $"{me.Name}: {hours:0.##} h on {date}", "/time", task.Id, me.Id);
            return HttpExt.Created(TimeRow(e));
        });

        time.MapGet("/entries", async (HttpContext ctx, AppDb db) =>
        {
            var me = ctx.U(); var r = ctx.Request;
            var from = D.Parse(r.Q("from")) ?? D.Today().AddDays(-30); var to = D.Parse(r.Q("to")) ?? D.Today();
            var q = db.TimeEntries.AsNoTracking();
            if (int.TryParse(r.Q("taskId"), out var tid))
            {
                q = q.Where(e => e.TaskId == tid);
                if (!Perms.IsManager(me) && !await db.TaskAssignments.AnyAsync(a => a.TaskId == tid && a.UserId == me.Id)) throw ApiException.Forbidden();
            }
            else
            {
                q = q.Where(e => e.EntryDate >= from && e.EntryDate <= to);
                if (!Perms.IsManager(me)) q = q.Where(e => e.UserId == me.Id);
                else if (int.TryParse(r.Q("userId"), out var uid)) q = q.Where(e => e.UserId == uid);
            }
            if (r.Q("approval") is { } ap) q = q.Where(e => e.Approval == ap);
            var rows = await q.Include(e => e.User).Include(e => e.Task).Include(e => e.ApprovedBy).OrderByDescending(e => e.EntryDate).ThenByDescending(e => e.CreatedAt).Take(2000).ToListAsync();
            return HttpExt.Ok(rows.Select(TimeRow));
        });

        time.MapPost("/entries/{id}/decision", async (string id, HttpContext ctx, AppDb db) =>
        {
            var me = ctx.U(); if (!Perms.Can(me, "TIME_APPROVE")) throw ApiException.Forbidden();
            var eid = HttpExt.IntId(id);
            var b = await Body.Read(ctx.Request);
            var approve = b.Bool("approve", true)!.Value; var note = b.Str("note");
            var e = await db.TimeEntries.Include(x => x.Task).FirstOrDefaultAsync(x => x.Id == eid) ?? throw ApiException.NotFound();
            var old = e.Approval;
            e.Approval = approve ? "APPROVED" : "REJECTED"; e.ApprovedById = me.Id;
            await db.SaveChangesAsync();
            await Audit.Write(db, ctx, "TIME", e.TaskId, e.Task!.Code, approve ? "TIME_APPROVED" : "TIME_REJECTED", oldValue: old, newValue: e.Approval, reason: note);
            await Notify.Send(db, e.UserId, approve ? "TIME_APPROVED" : "TIME_REJECTED", $"Time entry {(approve ? "approved" : "rejected")} ({e.Task.Code})",
                $"{e.Minutes / 60.0:0.00} h on {D.Ymd(e.EntryDate)}{(note != null ? $" — {note}" : "")}", $"/tasks/{e.TaskId}", e.TaskId, me.Id);
            return HttpExt.Ok(TimeRow(e));
        });

        time.MapDelete("/entries/{id}", async (string id, HttpContext ctx, AppDb db) =>
        {
            var me = ctx.U(); var eid = HttpExt.IntId(id);
            var e = await db.TimeEntries.Include(x => x.Task).FirstOrDefaultAsync(x => x.Id == eid) ?? throw ApiException.NotFound();
            if (!Perms.IsManager(me) && !(e.UserId == me.Id && e.Approval == "PENDING")) throw ApiException.Forbidden("Only pending entries you created can be removed");
            e.Approval = "REJECTED"; e.Note = $"{e.Note ?? ""} [withdrawn by {me.Name}]";
            await db.SaveChangesAsync();
            await Audit.Write(db, ctx, "TIME", e.TaskId, e.Task!.Code, "TIME_WITHDRAWN", oldValue: new { minutes = e.Minutes, date = D.Ymd(e.EntryDate) });
            return HttpExt.Ok(new { ok = true });
        });
    }

    static string Cut(string s, int n) => s.Length <= n ? s : s[..n];

    static Task<ActiveTimer?> GetTimer(AppDb db, int userId) => db.ActiveTimers.AsNoTracking().Include(x => x.Task).FirstOrDefaultAsync(x => x.UserId == userId);
    static object? TimerView(ActiveTimer? t)
    {
        if (t == null) return null;
        var running = t.State == "RUNNING" && t.SegmentStartedAt != null ? (int)Math.Floor((DateTime.UtcNow - t.SegmentStartedAt.Value).TotalSeconds) : 0;
        return new
        {
            id = t.Id, taskId = t.TaskId, task = t.Task == null ? null : new { id = t.Task.Id, code = t.Task.Code, title = t.Task.Title },
            state = t.State, startedAt = t.StartedAt, elapsedSecs = t.AccumulatedSecs + running,
        };
    }
    static async Task<TaskItem> AssertMember(AppDb db, User me, int taskId)
    {
        var task = await db.Tasks.AsNoTracking().FirstOrDefaultAsync(x => x.Id == taskId);
        if (task == null || task.DeletedAt != null) throw ApiException.NotFound("Task not found");
        if (!await TaskLogic.IsMember(db, me.Id, taskId) && !Perms.IsManager(me) && !TaskLogic.IsTester(task, me.Id, await Statuses.Get(db))) throw ApiException.Forbidden("You can only track time on tasks assigned to you");
        if ((await Statuses.Get(db)).CatOrNull(task.Status) is "DONE" or "CLOSED") throw ApiException.Bad("Cannot track time on a closed task");
        return task;
    }
    /// <summary>Stop the active timer and persist a time entry (only if at least one minute).</summary>
    public static async Task<TimeEntry?> StopTimer(AppDb db, HttpContext? ctx, ActiveTimer timer, string? note)
    {
        var running = timer.State == "RUNNING" && timer.SegmentStartedAt != null ? (int)Math.Floor((DateTime.UtcNow - timer.SegmentStartedAt.Value).TotalSeconds) : 0;
        var minutes = (int)Math.Round((timer.AccumulatedSecs + running) / 60.0, MidpointRounding.AwayFromZero);
        await db.ActiveTimers.Where(x => x.Id == timer.Id).ExecuteDeleteAsync();
        var task = await db.Tasks.FirstOrDefaultAsync(x => x.Id == timer.TaskId);
        TimeEntry? entry = null;
        if (minutes >= 1)
        {
            entry = new TimeEntry { TaskId = timer.TaskId, UserId = timer.UserId, EntryDate = D.DayOf(timer.StartedAt), StartedAt = timer.StartedAt, EndedAt = DateTime.UtcNow, Minutes = minutes, Source = "TIMER", Approval = "APPROVED", Note = note };
            db.TimeEntries.Add(entry);
            if (task != null) task.LastActivityAt = DateTime.UtcNow;
            await db.SaveChangesAsync();
        }
        await Audit.Write(db, ctx, "TIME", timer.TaskId, task?.Code, "TIMER_STOP", newValue: new { minutes, saved = minutes >= 1 }, actor: ctx == null ? null : ctx.U());
        return entry;
    }
}
