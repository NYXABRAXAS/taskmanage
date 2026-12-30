namespace ProHorizon.TaskPortal.Services;

/// <summary>
/// Background jobs (app time zone): overdue / due-soon every 15 min, recurring tasks at 00:05, stale-task alerts at 11:00 and 16:00 Mon–Sat,
/// daily summaries at the configured time (working days), the Daily Task Report e-mail at its configured time. Runs recurring + overdue once at start-up. Disable with App:DisableScheduler=true.
/// </summary>
public sealed class Scheduler(IServiceScopeFactory scopes, ILogger<Scheduler> log) : BackgroundService
{
    string? lastSummary, lastRecurring, lastStale;
    DateTime lastOverdue = DateTime.MinValue;

    protected override async Task ExecuteAsync(CancellationToken stop)
    {
        if (AppConfig.DisableScheduler) { log.LogInformation("Scheduler disabled"); return; }
        await Task.Delay(TimeSpan.FromSeconds(3), stop);
        await Safe("boot", async db => { await RunRecurring(db); await RunOverdue(db); });
        lastOverdue = DateTime.UtcNow; lastRecurring = D.TodayStr();
        log.LogInformation("Scheduler started");
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(30));
        while (await timer.WaitForNextTickAsync(stop))
        {
            var now = D.NowTz(); var today = D.TodayStr(); var hm = now.ToString("HH:mm");
            if (DateTime.UtcNow - lastOverdue >= TimeSpan.FromMinutes(15)) { lastOverdue = DateTime.UtcNow; await Safe("overdue", RunOverdue); }
            if (lastRecurring != today && now.TimeOfDay >= new TimeSpan(0, 5, 0)) { lastRecurring = today; await Safe("recurring", RunRecurring); }
            var staleSlot = $"{today} {now.Hour}";
            if (now.DayOfWeek != DayOfWeek.Sunday && (now.Hour == 11 || now.Hour == 16) && now.Minute < 5 && lastStale != staleSlot) { lastStale = staleSlot; await Safe("stale", RunStale); }
            await Safe("email-report", async db => await DailyReportMailer.RunIfDue(db, log));
            await Safe("summary", async db =>
            {
                var s = await Cfg.Get(db);
                if (hm == s.DailySummaryTime && lastSummary != today && !s.WeekendDays.Contains((int)now.DayOfWeek)) { lastSummary = today; await RunDailySummaries(db); }
            });
        }
    }

    async Task Safe(string name, Func<AppDb, Task> job)
    {
        try { using var scope = scopes.CreateScope(); await job(scope.ServiceProvider.GetRequiredService<AppDb>()); }
        catch (Exception e) { log.LogError(e, "[scheduler] {Job} failed", name); }
    }

    static async Task<List<int?>> AdminIds(AppDb db) =>
        (await db.Users.Where(u => u.Status == "ACTIVE" && (u.Role == Roles.SuperAdmin || u.Role == Roles.Admin)).Select(u => u.Id).ToListAsync()).Select(x => (int?)x).ToList();

    async Task RunOverdue(AppDb db)
    {
        var today = D.Today(); var s = await Cfg.Get(db); var st = await Statuses.Get(db);
        var openKeys = st.KeysIn("OPEN", "ACTIVE", "WAITING", "REVIEW", "TESTING");
        var tasks = await db.Tasks.Where(t => t.DeletedAt == null && !t.IsArchived && openKeys.Contains(t.Status) && (t.PlannedEndDate != null || t.RevisedEndDate != null)).ToListAsync();
        var admins = await AdminIds(db);
        int overdue = 0, soon = 0;
        foreach (var t in tasks)
        {
            var dl = (t.RevisedEndDate ?? t.PlannedEndDate)!.Value; var dls = D.Ymd(dl);
            if (dl < today && t.OverdueNotifiedAt == null)
            {
                await Notify.Send(db, await TaskLogic.Team(db, t.Id), "OVERDUE", $"{t.Code} is overdue", $"{t.Title} — deadline was {dls}", $"/tasks/{t.Id}", t.Id);
                int? mgr = t.AssigneeId != null ? await db.Users.Where(u => u.Id == t.AssigneeId).Select(u => u.ManagerId).FirstOrDefaultAsync() : null;
                await Notify.Send(db, admins.Append(mgr).Append(t.CreatedById), "OVERDUE", $"Overdue: {t.Code}", $"{t.Title} — deadline was {dls}", $"/tasks/{t.Id}", t.Id);
                t.OverdueNotifiedAt = DateTime.UtcNow; await db.SaveChangesAsync();
                await Audit.Write(db, null, "TASK", t.Id, t.Code, "OVERDUE_DETECTED", newValue: new { deadline = dls });
                overdue++;
            }
            else if (dl >= today && dl <= today.AddDays(s.DeadlineReminderDays) && t.DueSoonNotifiedAt == null)
            {
                await Notify.Send(db, await TaskLogic.Team(db, t.Id), "DUE_SOON", $"{t.Code} is due {(dl == today ? "today" : $"on {dls}")}", t.Title, $"/tasks/{t.Id}", t.Id);
                t.DueSoonNotifiedAt = DateTime.UtcNow; await db.SaveChangesAsync();
                soon++;
            }
        }
        if (overdue + soon > 0) log.LogInformation("[scheduler] overdue={Overdue} dueSoon={Soon}", overdue, soon);
    }

    async Task RunStale(AppDb db)
    {
        var s = await Cfg.Get(db); var st = await Statuses.Get(db);
        var keys = st.KeysIn("ACTIVE", "WAITING");
        var cutoff = DateTime.UtcNow.AddDays(-s.StaleUpdateDays);
        var stale = await db.Tasks.Where(t => t.DeletedAt == null && !t.IsArchived && keys.Contains(t.Status) && t.LastActivityAt < cutoff && t.SourceSheet == null).Select(t => t.Code).ToListAsync();
        if (stale.Count == 0) return;
        await Notify.Send(db, await AdminIds(db), "STALE_TASKS", $"{stale.Count} task(s) without updates for {s.StaleUpdateDays}+ days",
            string.Join(", ", stale.Take(15)) + (stale.Count > 15 ? " …" : ""), "/tasks?view=active&sort=lastActivityAt&dir=asc");
        log.LogInformation("[scheduler] stale={Count}", stale.Count);
    }

    async Task RunDailySummaries(AppDb db)
    {
        var today = D.Today(); var st = await Statuses.Get(db);
        var openKeys = st.KeysIn("OPEN", "ACTIVE", "WAITING"); var testKeys = st.KeysIn("TESTING");
        var users = await db.Users.Where(u => u.Status == "ACTIVE").Select(u => u.Id).ToListAsync();
        foreach (var uid in users)
        {
            var mine = await db.Tasks.Where(t => t.DeletedAt == null && !t.IsArchived && openKeys.Contains(t.Status) && t.Assignments.Any(a => a.UserId == uid && a.Active))
                .Select(t => new { t.RevisedEndDate, t.PlannedEndDate }).ToListAsync();
            var toTest = await db.Tasks.CountAsync(t => t.DeletedAt == null && !t.IsArchived && t.TesterId == uid && testKeys.Contains(t.Status));
            if (toTest > 0) await Notify.Send(db, uid, "DAILY_SUMMARY", $"{toTest} task(s) waiting for your testing", null, "/my-tasks?tab=testing");
            if (mine.Count == 0) continue;
            var overdue = mine.Count(t => (t.RevisedEndDate ?? t.PlannedEndDate) is { } d && d < today);
            var dueToday = mine.Count(t => (t.RevisedEndDate ?? t.PlannedEndDate) == today);
            await Notify.Send(db, uid, "DAILY_SUMMARY", $"Good morning! You have {mine.Count} open task(s)", $"{dueToday} due today · {overdue} overdue. Remember to submit your daily update.", "/my-tasks");
        }
        var reviewKeys = st.KeysIn("REVIEW");
        var pending = await db.Tasks.CountAsync(t => t.DeletedAt == null && reviewKeys.Contains(t.Status));
        if (pending > 0) await Notify.Send(db, await AdminIds(db), "DAILY_SUMMARY", $"{pending} task(s) awaiting your review", null, "/tasks?view=review");
        log.LogInformation("[scheduler] daily summaries sent");
    }

    static DateOnly NextRun(RecurringTask rt, DateOnly from)
    {
        if (rt.Frequency == "DAILY") return from.AddDays(1);
        if (rt.Frequency == "WEEKLY") return from.AddDays(7);
        var d = from.AddMonths(1);
        return rt.DayOfMonth is int dom ? new DateOnly(d.Year, d.Month, Math.Min(dom, DateTime.DaysInMonth(d.Year, d.Month))) : d;
    }

    async Task RunRecurring(AppDb db)
    {
        var today = D.Today(); var s = await Cfg.Get(db);
        var due = await db.RecurringTasks.Where(r => r.Active && r.NextRunDate <= today).ToListAsync();
        foreach (var rt in due)
        {
            var run = rt.NextRunDate;
            // DAILY recurrences skip weekends; others create one task for the due date
            while (run <= today)
            {
                if (!(rt.Frequency == "DAILY" && s.WeekendDays.Contains((int)run.DayOfWeek)))
                {
                    var creator = await db.Users.AsNoTracking().FirstOrDefaultAsync(u => u.Id == rt.CreatedById);
                    await TaskService.Create(db, null, creator, new NewTask
                    {
                        Title = $"{rt.Title} ({D.Ymd(run)})", Description = rt.Description, ProjectId = rt.ProjectId, DepartmentId = rt.DepartmentId, CategoryId = rt.CategoryId,
                        AssigneeId = rt.AssigneeId, Priority = rt.Priority, EstimatedHours = rt.EstimatedHours, StartDate = D.Ymd(run),
                        PlannedEndDate = D.Ymd(run.AddDays(Math.Max(0, rt.DurationDays - 1))), Tags = new() { "recurring" }, RecurringTaskId = rt.Id, CreatedById = rt.CreatedById,
                    });
                }
                run = NextRun(rt, run);
                if (rt.Frequency != "DAILY") break;
            }
            var r2 = await db.RecurringTasks.FirstAsync(x => x.Id == rt.Id);
            r2.LastRunDate = today; r2.NextRunDate = run <= today ? NextRun(rt, today) : run;
            await db.SaveChangesAsync();
            log.LogInformation("[scheduler] recurring #{Id} generated", rt.Id);
        }
    }
}
