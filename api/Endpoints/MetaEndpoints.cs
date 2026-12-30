using System.Text.RegularExpressions;

namespace ProHorizon.TaskPortal.Endpoints;

public static class MetaEndpoints
{
    static readonly string[] Priorities = { "CRITICAL", "HIGH", "MEDIUM", "LOW" };
    static readonly string[] Cats = { "OPEN", "ACTIVE", "WAITING", "REVIEW", "TESTING", "HOSTING", "DONE", "CLOSED" };

    public static Obj Tpl(TaskTemplate t) => new()
    {
        ["id"] = t.Id, ["name"] = t.Name, ["title"] = t.Title, ["description"] = t.Description, ["categoryId"] = t.CategoryId, ["projectId"] = t.ProjectId,
        ["departmentId"] = t.DepartmentId, ["priority"] = t.Priority, ["estimatedHours"] = Num.D(t.EstimatedHours), ["tags"] = t.Tags, ["active"] = t.Active, ["createdAt"] = t.CreatedAt,
    };
    static Obj Rec(RecurringTask x) => new()
    {
        ["id"] = x.Id, ["title"] = x.Title, ["description"] = x.Description, ["projectId"] = x.ProjectId, ["departmentId"] = x.DepartmentId, ["categoryId"] = x.CategoryId,
        ["assigneeId"] = x.AssigneeId, ["createdById"] = x.CreatedById, ["priority"] = x.Priority, ["estimatedHours"] = Num.D(x.EstimatedHours), ["durationDays"] = x.DurationDays,
        ["frequency"] = x.Frequency, ["weekday"] = x.Weekday, ["dayOfMonth"] = x.DayOfMonth, ["nextRunDate"] = x.NextRunDate, ["lastRunDate"] = x.LastRunDate,
        ["active"] = x.Active, ["createdAt"] = x.CreatedAt,
    };

    public static void Map(RouteGroupBuilder api)
    {
        var m = api.MapGroup("/meta");

        m.MapGet("/lookups", async (AppDb db) =>
        {
            var departments = await db.Departments.AsNoTracking().OrderBy(x => x.Name).ToListAsync();
            var projects = await db.Projects.AsNoTracking().OrderBy(x => x.Name).ToListAsync();
            var categories = await db.TaskCategories.AsNoTracking().OrderBy(x => x.Name).ToListAsync();
            var statuses = (await Statuses.Get(db)).List;
            var templates = (await db.TaskTemplates.AsNoTracking().Where(x => x.Active).OrderBy(x => x.Name).ToListAsync()).Select(Tpl);
            return HttpExt.Ok(new { departments, projects, categories, statuses, templates, grantablePermissions = Perms.Grantable, today = D.TodayStr() });
        });
        m.MapGet("/working-days", async (HttpContext ctx, AppDb db) =>
        {
            var s = await Cfg.Get(db);
            var days = await Cfg.WorkingDays(db, ctx.Request.Q("from"), ctx.Request.Q("to"));
            return HttpExt.Ok(new { days, hoursPerDay = s.HoursPerDay, estimatedHours = days * s.HoursPerDay });
        });

        // departments / projects / categories
        SimpleCrud(m, "departments", "Department", db => db.Departments, (b, x, creating) =>
        {
            if (creating || b.Has("name")) x.Name = b.Str("name", true, 2, 120)!;
            if (creating || b.Has("code")) x.Code = b.Str("code", max: 30);
            if (b.Has("active")) x.Active = b.Bool("active") ?? x.Active;
        }, x => x.Name, x => x.Id, new[] { "name", "code", "active" });
        SimpleCrud(m, "projects", "Project", db => db.Projects, (b, x, creating) =>
        {
            if (creating || b.Has("name")) x.Name = b.Str("name", true, 2, 120)!;
            if (creating || b.Has("client")) x.Client = b.Str("client", max: 200);
            if (creating || b.Has("code")) x.Code = b.Str("code", max: 30);
            if (b.Has("active")) x.Active = b.Bool("active") ?? x.Active;
        }, x => x.Name, x => x.Id, new[] { "name", "client", "code", "active" });
        SimpleCrud(m, "categories", "Category", db => db.TaskCategories, (b, x, creating) =>
        {
            if (creating || b.Has("name")) x.Name = b.Str("name", true, 2, 120)!;
            if (b.Has("active")) x.Active = b.Bool("active") ?? x.Active;
        }, x => x.Name, x => x.Id, new[] { "name", "active" });

        // statuses
        m.MapPost("/statuses", async (HttpContext ctx, AppDb db) =>
        {
            Perms.Require(ctx.U(), "SETTINGS_MANAGE");
            var b = await Body.Read(ctx.Request);
            var s = new StatusDef { SortOrder = 50, Color = "#64748b", Active = true };
            ApplyStatus(b, s, true);
            s.Key = Regex.Replace(Regex.Replace(s.Label.ToUpperInvariant(), "[^A-Z0-9]+", "_"), "^_|_$", "");
            if (await db.TaskStatuses.AnyAsync(x => x.Key == s.Key)) throw ApiException.Bad("A status with this name already exists");
            db.TaskStatuses.Add(s); await db.SaveChangesAsync(); Statuses.Invalidate();
            await Audit.Write(db, ctx, "STATUS", s.Id, s.Key, "CREATE", newValue: new { s.Label, s.Category, s.Color, s.SortOrder, s.Active });
            return HttpExt.Created(s);
        });
        m.MapPut("/statuses/{id}", async (string id, HttpContext ctx, AppDb db) =>
        {
            Perms.Require(ctx.U(), "SETTINGS_MANAGE");
            var sid = HttpExt.IntId(id);
            var s = await db.TaskStatuses.FirstOrDefaultAsync(x => x.Id == sid) ?? throw ApiException.NotFound();
            var b = await Body.Read(ctx.Request);
            var fields = new[] { "label", "category", "color", "sortOrder", "active" }.Where(b.Has).ToList();
            if (s.IsSystem) { fields.Remove("category"); if (b.Bool("active") == false) throw ApiException.Bad("System statuses cannot be disabled"); }
            var before = Snap.Of(s, fields); var cat = s.Category;
            ApplyStatus(b, s, false);
            if (s.IsSystem) s.Category = cat;
            await db.SaveChangesAsync(); Statuses.Invalidate();
            await Audit.Diff(db, ctx, "STATUS", sid, s.Key, before, Snap.Of(s, fields), fields);
            return HttpExt.Ok(s);
        });

        // holidays
        m.MapGet("/holidays", async (HttpContext ctx, AppDb db) =>
        {
            var year = int.TryParse(ctx.Request.Q("year"), out var y) && y > 1900 ? y : D.Today().Year;
            var a = new DateOnly(year, 1, 1); var z = new DateOnly(year, 12, 31);
            return HttpExt.Ok(await db.Holidays.AsNoTracking().Where(h => h.Date >= a && h.Date <= z).OrderBy(h => h.Date).ToListAsync());
        });
        m.MapPost("/holidays", async (HttpContext ctx, AppDb db) =>
        {
            Perms.Require(ctx.U(), "SETTINGS_MANAGE");
            var b = await Body.Read(ctx.Request);
            var date = b.Date("date", true)!; var name = b.Str("name", true, 2, 120)!;
            var d = D.Parse(date)!.Value;
            var h = await db.Holidays.FirstOrDefaultAsync(x => x.Date == d);
            if (h == null) { h = new Holiday { Date = d, Name = name }; db.Holidays.Add(h); } else h.Name = name;
            await db.SaveChangesAsync(); Cfg.InvalidateHolidays();
            await Audit.Write(db, ctx, "HOLIDAY", h.Id, date, "UPSERT", newValue: new { date, name });
            return HttpExt.Created(h);
        });
        m.MapDelete("/holidays/{id}", async (string id, HttpContext ctx, AppDb db) =>
        {
            Perms.Require(ctx.U(), "SETTINGS_MANAGE");
            var hid = HttpExt.IntId(id);
            var h = await db.Holidays.FirstOrDefaultAsync(x => x.Id == hid) ?? throw ApiException.NotFound("Record not found");
            db.Holidays.Remove(h); await db.SaveChangesAsync(); Cfg.InvalidateHolidays();
            await Audit.Write(db, ctx, "HOLIDAY", hid, D.Ymd(h.Date), "DELETE", oldValue: h.Name);
            return HttpExt.Ok(new { ok = true });
        });

        // settings
        m.MapGet("/settings", async (HttpContext ctx, AppDb db) => { Perms.Require(ctx.U(), "SETTINGS_MANAGE"); return HttpExt.Ok(await Cfg.Get(db)); });
        m.MapPut("/settings", async (HttpContext ctx, AppDb db) =>
        {
            Perms.Require(ctx.U(), "SETTINGS_MANAGE");
            var before = JsonSerializer.SerializeToNode(await Cfg.Get(db), Json.Opts)!.AsObject();
            var b = await Body.Read(ctx.Request);
            var vals = ValidateSettings(b);
            foreach (var (k, v) in vals)
            {
                var json = Json.Ser(v);
                var row = await db.Settings.FirstOrDefaultAsync(x => x.Key == k);
                if (row == null) db.Settings.Add(new Setting { Key = k, Value = json }); else row.Value = json;
                await db.SaveChangesAsync();
                var old = before[k]?.ToJsonString(Json.Opts);
                if (old != json) await Audit.Write(db, ctx, "SETTING", entityRef: k, action: "UPDATE", field: k, oldValue: before[k], newValue: v);
            }
            Cfg.Invalidate();
            return HttpExt.Ok(await Cfg.Get(db));
        });

        // templates
        m.MapPost("/templates", async (HttpContext ctx, AppDb db) =>
        {
            Perms.Require(ctx.U(), "TASK_CREATE");
            var b = await Body.Read(ctx.Request);
            var t = new TaskTemplate(); ApplyTemplate(b, t, true);
            if (await db.TaskTemplates.AnyAsync(x => x.Name == t.Name)) throw new ApiException(409, "A record with the same unique value already exists");
            db.TaskTemplates.Add(t); await db.SaveChangesAsync();
            await Audit.Write(db, ctx, "TEMPLATE", t.Id, t.Name, "CREATE");
            return HttpExt.Created(Tpl(t));
        });
        m.MapPut("/templates/{id}", async (string id, HttpContext ctx, AppDb db) =>
        {
            Perms.Require(ctx.U(), "TASK_CREATE");
            var tid = HttpExt.IntId(id);
            var t = await db.TaskTemplates.FirstOrDefaultAsync(x => x.Id == tid) ?? throw ApiException.NotFound("Record not found");
            ApplyTemplate(await Body.Read(ctx.Request), t, false);
            if (await db.TaskTemplates.AnyAsync(x => x.Name == t.Name && x.Id != tid)) throw new ApiException(409, "A record with the same unique value already exists");
            await db.SaveChangesAsync();
            await Audit.Write(db, ctx, "TEMPLATE", t.Id, t.Name, "UPDATE");
            return HttpExt.Ok(Tpl(t));
        });
        m.MapDelete("/templates/{id}", async (string id, HttpContext ctx, AppDb db) =>
        {
            Perms.Require(ctx.U(), "TASK_CREATE");
            var tid = HttpExt.IntId(id);
            var t = await db.TaskTemplates.FirstOrDefaultAsync(x => x.Id == tid) ?? throw ApiException.NotFound("Record not found");
            t.Active = false; await db.SaveChangesAsync();
            await Audit.Write(db, ctx, "TEMPLATE", t.Id, t.Name, "DISABLE");
            return HttpExt.Ok(new { ok = true });
        });

        // recurring tasks
        m.MapGet("/recurring", async (HttpContext ctx, AppDb db) =>
        {
            Perms.Require(ctx.U(), "TASK_CREATE");
            var rows = await db.RecurringTasks.AsNoTracking().Include(x => x.Assignee).OrderByDescending(x => x.Id).ToListAsync();
            var counts = await db.Tasks.Where(t => t.RecurringTaskId != null).GroupBy(t => t.RecurringTaskId).Select(g => new { g.Key, C = g.Count() }).ToDictionaryAsync(x => x.Key!.Value, x => x.C);
            return HttpExt.Ok(rows.Select(x =>
            {
                var o = Rec(x);
                o["assignee"] = x.Assignee == null ? null : new { id = x.Assignee.Id, name = x.Assignee.Name };
                o["_count"] = new { tasks = counts.GetValueOrDefault(x.Id) };
                return o;
            }));
        });
        m.MapPost("/recurring", async (HttpContext ctx, AppDb db) =>
        {
            var me = ctx.U(); Perms.Require(me, "TASK_CREATE");
            var b = await Body.Read(ctx.Request);
            var x = new RecurringTask { CreatedById = me.Id }; ApplyRecurring(b, x, true);
            if (!await db.Users.AnyAsync(u => u.Id == x.AssigneeId)) throw ApiException.Bad("assigneeId: Unknown user");
            db.RecurringTasks.Add(x); await db.SaveChangesAsync();
            await Audit.Write(db, ctx, "RECURRING", x.Id, x.Title, "CREATE", newValue: Rec(x));
            return HttpExt.Created(Rec(x));
        });
        m.MapPut("/recurring/{id}", async (string id, HttpContext ctx, AppDb db) =>
        {
            Perms.Require(ctx.U(), "TASK_CREATE");
            var rid = HttpExt.IntId(id);
            var x = await db.RecurringTasks.FirstOrDefaultAsync(r => r.Id == rid) ?? throw ApiException.NotFound("Record not found");
            ApplyRecurring(await Body.Read(ctx.Request), x, false);
            await db.SaveChangesAsync();
            await Audit.Write(db, ctx, "RECURRING", x.Id, x.Title, "UPDATE", newValue: Rec(x));
            return HttpExt.Ok(Rec(x));
        });
    }

    static void SimpleCrud<T>(RouteGroupBuilder m, string path, string label, Func<AppDb, DbSet<T>> set, Action<Body, T, bool> apply, Func<T, string> name, Func<T, int> idOf, string[] fields) where T : class, new()
    {
        m.MapPost($"/{path}", async (HttpContext ctx, AppDb db) =>
        {
            Perms.Require(ctx.U(), "SETTINGS_MANAGE");
            var b = await Body.Read(ctx.Request);
            var row = new T(); apply(b, row, true);
            var nm = name(row).ToLower();
            if ((await set(db).AsNoTracking().ToListAsync()).Any(x => name(x).ToLower() == nm)) throw ApiException.Bad($"{label} \"{name(row)}\" already exists");
            set(db).Add(row); await db.SaveChangesAsync();
            await Audit.Write(db, ctx, label.ToUpperInvariant(), idOf(row), name(row), "CREATE", newValue: Snap.Of(row, fields.Where(b.Has)));
            return HttpExt.Created(row);
        });
        m.MapPut($"/{path}/{{id}}", async (string id, HttpContext ctx, AppDb db) =>
        {
            Perms.Require(ctx.U(), "SETTINGS_MANAGE");
            var rid = HttpExt.IntId(id);
            var row = await set(db).FindAsync(rid) ?? throw ApiException.NotFound();
            var b = await Body.Read(ctx.Request);
            var sent = fields.Where(b.Has).ToList();
            var before = Snap.Of(row, sent);
            apply(b, row, false);
            var nm = name(row).ToLower();
            if ((await set(db).AsNoTracking().ToListAsync()).Any(x => idOf(x) != rid && name(x).ToLower() == nm)) throw new ApiException(409, "A record with the same unique value already exists");
            await db.SaveChangesAsync();
            await Audit.Diff(db, ctx, label.ToUpperInvariant(), rid, name(row), before, Snap.Of(row, sent), sent);
            return HttpExt.Ok(row);
        });
    }

    static void ApplyStatus(Body b, StatusDef s, bool creating)
    {
        if (creating || b.Has("label")) s.Label = b.Str("label", true, 2, 120)!;
        if (creating || b.Has("category")) s.Category = b.Enum("category", Cats, true)!;
        if (s.Category == "TESTING" && !s.IsSystem) throw ApiException.Bad("The testing category is reserved for the built-in Testing Pending status");
        if (s.Category == "HOSTING" && !s.IsSystem) throw ApiException.Bad("The hosting category is reserved for the built-in Hosting Pending status");
        if (b.Has("color")) { var c = b.Str("color") ?? "#64748b"; if (!Regex.IsMatch(c, "^#[0-9a-fA-F]{6}$")) throw ApiException.Bad("color: Invalid colour"); s.Color = c; }
        if (b.Has("sortOrder")) s.SortOrder = b.Int("sortOrder") ?? 50;
        if (b.Has("active")) s.Active = b.Bool("active") ?? true;
    }

    static void ApplyTemplate(Body b, TaskTemplate t, bool creating)
    {
        bool W(string k) => creating || b.Has(k);
        if (W("name")) t.Name = b.Str("name", true, 2, 120)!;
        if (W("title")) t.Title = b.Str("title", true, 2, 300)!;
        if (W("description")) t.Description = b.Str("description");
        if (W("categoryId")) t.CategoryId = b.Int("categoryId");
        if (W("projectId")) t.ProjectId = b.Int("projectId");
        if (W("departmentId")) t.DepartmentId = b.Int("departmentId");
        if (W("priority")) t.Priority = b.Enum("priority", Priorities, def: "MEDIUM")!;
        if (W("estimatedHours")) t.EstimatedHours = b.Dec("estimatedHours", min: 0);
        if (W("tags")) t.Tags = b.StrList("tags", 0);
        if (W("active")) t.Active = b.Bool("active") ?? true;
    }

    static void ApplyRecurring(Body b, RecurringTask x, bool creating)
    {
        bool W(string k) => creating || b.Has(k);
        if (W("title")) x.Title = b.Str("title", true, 2, 300)!;
        if (W("description")) x.Description = b.Str("description");
        if (W("projectId")) x.ProjectId = b.Int("projectId");
        if (W("departmentId")) x.DepartmentId = b.Int("departmentId");
        if (W("categoryId")) x.CategoryId = b.Int("categoryId");
        if (W("assigneeId")) x.AssigneeId = b.Int("assigneeId", true, positive: true)!.Value;
        if (W("priority")) x.Priority = b.Enum("priority", Priorities, def: "MEDIUM")!;
        if (W("estimatedHours")) x.EstimatedHours = b.Dec("estimatedHours", min: 0);
        if (W("durationDays")) x.DurationDays = b.Int("durationDays", min: 1, max: 60) ?? 1;
        if (W("frequency")) x.Frequency = b.Enum("frequency", new[] { "DAILY", "WEEKLY", "MONTHLY" }, true)!;
        if (W("weekday")) x.Weekday = b.Int("weekday", min: 0, max: 6);
        if (W("dayOfMonth")) x.DayOfMonth = b.Int("dayOfMonth", min: 1, max: 28);
        if (W("nextRunDate")) x.NextRunDate = D.Parse(b.Date("nextRunDate", true))!.Value;
        if (W("active")) x.Active = b.Bool("active") ?? true;
    }

    static List<(string, object)> ValidateSettings(Body b)
    {
        var o = new List<(string, object)>();
        void Fail(string m) => throw ApiException.Bad(m);
        foreach (var k in b.Keys)
        {
            if (!PortalSettings.Keys.Contains(k)) continue;
            switch (k)
            {
                case "companyName": case "companyShortName": o.Add((k, b.Str(k, true, 2, msg: "String must contain at least 2 character(s)")!)); break;
                case "hoursPerDay": o.Add((k, (double)b.Dec(k, true, 1, 24)!.Value)); break;
                case "workdayStart": case "workdayEnd": o.Add((k, b.Str(k, true)!)); break;
                case "weekendDays":
                    var days = b.IntList(k, positive: false);
                    if (days.Any(d => d < 0 || d > 6)) Fail("Weekend days must be 0-6");
                    o.Add((k, days.Distinct().OrderBy(d => d).ToList())); break;
                case "deadlineReminderDays": o.Add((k, b.Int(k, true, 0, 30)!.Value)); break;
                case "staleUpdateDays": o.Add((k, b.Int(k, true, 1, 60)!.Value)); break;
                case "maxUpdateBackdateDays": o.Add((k, b.Int(k, true, 0, 30)!.Value)); break;
                case "dailySummaryTime": case "emailReportTime":
                    var t = b.Str(k, true)!; if (!Regex.IsMatch(t, @"^([01]\d|2[0-3]):[0-5]\d$")) Fail("Invalid time");
                    o.Add((k, t)); break;
                case "whatsappManagementNumber":
                    var n = b.Str(k) ?? ""; if (!Regex.IsMatch(n, @"^\+?[0-9]{0,15}$")) Fail("Number must be digits with country code, e.g. 919876543210");
                    o.Add((k, n)); break;
                case "whatsappGroupLink":
                    var l = b.Str(k) ?? ""; if (l != "" && !l.StartsWith("https://chat.whatsapp.com/")) Fail("Group link must start with https://chat.whatsapp.com/");
                    o.Add((k, l)); break;
                case "emailReportToIds": case "emailReportCcIds":
                    o.Add((k, b.IntList(k).Distinct().Take(50).ToList())); break;
                case "whatsappBusinessEnabled": case "allowEmployeeManualTime": case "manualTimeNeedsApproval": case "emailReportEnabled":
                    o.Add((k, b.Bool(k, true)!.Value)); break;
            }
        }
        return o;
    }
}
