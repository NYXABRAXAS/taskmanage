using System.Collections.Concurrent;
using System.Text.RegularExpressions;

namespace ProHorizon.TaskPortal.Endpoints;

public static class Csv
{
    public record Col<T>(string Header, Func<T, object?> Value);
    public static string Build<T>(IEnumerable<Col<T>> cols, IEnumerable<T> rows)
    {
        static string Esc(object? v)
        {
            if (v == null) return "";
            var s = v switch { bool b => b ? "true" : "false", double d => d.ToString(System.Globalization.CultureInfo.InvariantCulture), _ => v.ToString() ?? "" };
            return Regex.IsMatch(s, "[\",\n\r]") ? $"\"{s.Replace("\"", "\"\"")}\"" : s;
        }
        var c = cols.ToList();
        var lines = new List<string> { string.Join(",", c.Select(x => Esc(x.Header))) };
        lines.AddRange(rows.Select(r => string.Join(",", c.Select(x => Esc(x.Value(r))))));
        return "﻿" + string.Join("\r\n", lines);
    }
    public static IResult Send(string csv, string filename) =>
        Results.File(System.Text.Encoding.UTF8.GetBytes(csv), "text/csv; charset=utf-8", filename);
}

public static class AccountEndpoints
{
    static readonly ConcurrentDictionary<string, List<DateTime>> LoginHits = new();
    static void LoginLimit(HttpContext ctx)
    {
        var key = ctx.Ip() ?? "?"; var now = DateTime.UtcNow;
        var list = LoginHits.GetOrAdd(key, _ => new());
        lock (list)
        {
            list.RemoveAll(t => (now - t).TotalMinutes >= 15);
            if (list.Count >= 20) throw new ApiException(429, "Too many login attempts. Try again in 15 minutes.");
            list.Add(now);
        }
    }

    static async Task<Obj> ClientSettings(AppDb db)
    {
        var s = await Cfg.Get(db);
        return new Obj
        {
            ["companyName"] = s.CompanyName, ["companyShortName"] = s.CompanyShortName, ["hoursPerDay"] = s.HoursPerDay, ["weekendDays"] = s.WeekendDays,
            ["allowEmployeeManualTime"] = s.AllowEmployeeManualTime, ["whatsappManagementNumber"] = s.WhatsappManagementNumber,
            ["whatsappGroupLink"] = s.WhatsappGroupLink, ["whatsappBusinessEnabled"] = s.WhatsappBusinessEnabled,
        };
    }
    static async Task<Obj> MePayload(AppDb db, int id)
    {
        var u = await db.Users.Include(x => x.Department).Include(x => x.Manager).FirstAsync(x => x.Id == id);
        return new Obj { ["user"] = Perms.Public(u), ["permissions"] = Perms.List(u), ["settings"] = await ClientSettings(db) };
    }

    static readonly string[] RolesAll = { Roles.SuperAdmin, Roles.Admin, Roles.Employee };
    static readonly string[] UserStatuses = { "ACTIVE", "INACTIVE", "ARCHIVED" };
    static readonly string[] Availabilities = { "AVAILABLE", "BUSY", "ON_LEAVE" };
    static readonly Regex MobileRx = new(@"^[+0-9 -]{7,15}$"), UsernameRx = new(@"^[a-z0-9._-]+$"), EmailRx = new(@"^[^\s@]+@[^\s@]+\.[^\s@]+$");
    static readonly string[] UserAuditFields = { "employeeId", "name", "email", "mobile", "departmentId", "designation", "managerId", "role", "dateOfJoining", "username", "status", "permissions", "availability", "aliases" };

    public static void Map(RouteGroupBuilder api)
    {
        // ---------------- auth ----------------
        api.MapPost("/auth/login", async (HttpContext ctx, AppDb db) =>
        {
            LoginLimit(ctx);
            var b = await Body.Read(ctx.Request);
            var username = b.Str("username", true, 1)!; var password = b.Str("password", true, 1, trim: false)!;
            var lower = username.ToLowerInvariant();
            var user = await db.Users.Include(x => x.Department).Include(x => x.Manager)
                .FirstOrDefaultAsync(x => x.Username.ToLower() == lower || x.Email.ToLower() == lower);
            if (user == null || !BCrypt.Net.BCrypt.Verify(password, user.PasswordHash)) throw new ApiException(401, "Invalid username or password");
            if (user.Status != "ACTIVE") throw ApiException.Forbidden("Your account is not active. Contact the administrator.");
            user.LastLoginAt = DateTime.UtcNow; await db.SaveChangesAsync();
            Session.Issue(ctx.Response, user);
            ctx.Items["user"] = user;
            await Audit.Write(db, ctx, "USER", user.Id, user.Username, "LOGIN");
            return HttpExt.Ok(new Obj { ["user"] = Perms.Public(user), ["permissions"] = Perms.List(user), ["settings"] = await ClientSettings(db) });
        });
        api.MapPost("/auth/logout", (HttpContext ctx) => { Session.Clear(ctx.Response); return HttpExt.Ok(new { ok = true }); });
        api.MapGet("/auth/me", async (HttpContext ctx, AppDb db) => HttpExt.Ok(await MePayload(db, ctx.U().Id)));
        api.MapPost("/auth/change-password", async (HttpContext ctx, AppDb db) =>
        {
            var b = await Body.Read(ctx.Request);
            var cur = b.Str("currentPassword", true, 1, trim: false)!;
            var np = b.Str("newPassword", true, 8, msg: null, trim: false);
            if (np == null || np.Length < 8) throw ApiException.Bad("newPassword: New password must be at least 8 characters");
            var u = await db.Users.FirstAsync(x => x.Id == ctx.U().Id);
            if (!BCrypt.Net.BCrypt.Verify(cur, u.PasswordHash)) throw ApiException.Bad("Current password is incorrect");
            u.PasswordHash = BCrypt.Net.BCrypt.HashPassword(np, 10); u.MustChangePassword = false; u.TokenVersion++;
            await db.SaveChangesAsync();
            Session.Issue(ctx.Response, u);
            await Audit.Write(db, ctx, "USER", u.Id, u.Username, "PASSWORD_CHANGED");
            return HttpExt.Ok(new { ok = true });
        });

        // ---------------- users ----------------
        var users = api.MapGroup("/users");
        users.MapGet("/directory", async (HttpContext ctx, AppDb db) =>
        {
            var q = db.Users.AsNoTracking();
            if (ctx.Request.Q("all") != "1") q = q.Where(x => x.Status == "ACTIVE");
            return HttpExt.Ok(await q.OrderBy(x => x.Name).Select(x => new { x.Id, x.Name, x.EmployeeId, x.Designation, x.DepartmentId, x.Role, x.Availability, x.Status, x.ManagerId }).ToListAsync());
        });
        users.MapGet("/", async (HttpContext ctx, AppDb db) =>
        {
            Perms.Require(ctx.U(), "USERS_MANAGE", "TEAM_VIEW");
            var r = ctx.Request; var q = db.Users.Include(x => x.Department).Include(x => x.Manager).AsNoTracking();
            if (r.Q("q") is { } s) q = q.Where(x => x.Name.Contains(s) || x.Email.Contains(s) || x.EmployeeId.Contains(s) || x.Username.Contains(s) || (x.Designation != null && x.Designation.Contains(s)));
            if (int.TryParse(r.Q("departmentId"), out var dep)) q = q.Where(x => x.DepartmentId == dep);
            if (r.Q("role") is { } role) q = q.Where(x => x.Role == role);
            if (r.Q("status") is { } st) q = q.Where(x => x.Status == st);
            var list = await q.OrderBy(x => x.Status).ThenBy(x => x.Name).ToListAsync();
            var counts = await db.Tasks.Where(t => t.DeletedAt == null && !t.IsArchived && t.AssigneeId != null).GroupBy(t => t.AssigneeId).Select(g => new { g.Key, C = g.Count() }).ToDictionaryAsync(x => x.Key!.Value, x => x.C);
            return HttpExt.Ok(list.Select(u => { var o = Perms.Public(u); o["taskCount"] = counts.GetValueOrDefault(u.Id); return o; }));
        });
        users.MapPatch("/me/availability", async (HttpContext ctx, AppDb db) =>
        {
            var b = await Body.Read(ctx.Request);
            var a = b.Enum("availability", Availabilities, true)!;
            var u = await db.Users.FirstAsync(x => x.Id == ctx.U().Id); u.Availability = a; await db.SaveChangesAsync();
            return HttpExt.Ok(new { ok = true });
        });
        users.MapGet("/{id}", async (string id, HttpContext ctx, AppDb db) =>
        {
            var uid = HttpExt.IntId(id); var me = ctx.U();
            if (uid != me.Id && !Perms.Can(me, "USERS_MANAGE") && !Perms.Can(me, "TEAM_VIEW")) throw ApiException.Forbidden();
            var u = await db.Users.Include(x => x.Department).Include(x => x.Manager).AsNoTracking().FirstOrDefaultAsync(x => x.Id == uid) ?? throw ApiException.NotFound("User not found");
            return HttpExt.Ok(Perms.Public(u));
        });
        users.MapPost("/", async (HttpContext ctx, AppDb db) =>
        {
            var me = ctx.U(); Perms.Require(me, "USERS_MANAGE");
            var b = await Body.Read(ctx.Request);
            var u = new User();
            ApplyUser(b, u, creating: true);
            var pw = b.Str("password", trim: false);
            if (pw == null || pw.Length < 8) throw ApiException.Bad("password: Password must be at least 8 characters");
            await CheckUnique(db, u, null);
            if (u.Role == Roles.SuperAdmin && me.Role != Roles.SuperAdmin) throw ApiException.Forbidden();
            u.PasswordHash = BCrypt.Net.BCrypt.HashPassword(pw, 10); u.MustChangePassword = true;
            db.Users.Add(u); await db.SaveChangesAsync();
            await Audit.Write(db, ctx, "USER", u.Id, u.Username, "CREATE", newValue: new { name = u.Name, role = u.Role, employeeId = u.EmployeeId });
            await db.Entry(u).Reference(x => x.Department).LoadAsync(); await db.Entry(u).Reference(x => x.Manager).LoadAsync();
            return HttpExt.Created(Perms.Public(u));
        });
        users.MapPut("/{id}", async (string id, HttpContext ctx, AppDb db) =>
        {
            var me = ctx.U(); Perms.Require(me, "USERS_MANAGE");
            var uid = HttpExt.IntId(id);
            var u = await db.Users.FirstOrDefaultAsync(x => x.Id == uid) ?? throw ApiException.NotFound("User not found");
            var before = Snap.Of(u, UserAuditFields); var oldStatus = u.Status;
            var b = await Body.Read(ctx.Request);
            ApplyUser(b, u, creating: false);
            await CheckUnique(db, u, uid);
            if (u.ManagerId == uid) throw ApiException.Bad("A user cannot report to themselves");
            if (uid == me.Id && u.Status != "ACTIVE") throw ApiException.Bad("You cannot deactivate your own account");
            if (uid == me.Id && u.Role != me.Role) throw ApiException.Bad("You cannot change your own role");
            if (u.Status != oldStatus && u.Status != "ACTIVE") u.TokenVersion++;
            await db.SaveChangesAsync();
            await Audit.Diff(db, ctx, "USER", uid, u.Username, before, Snap.Of(u, UserAuditFields), UserAuditFields);
            await db.Entry(u).Reference(x => x.Department).LoadAsync(); await db.Entry(u).Reference(x => x.Manager).LoadAsync();
            return HttpExt.Ok(Perms.Public(u));
        });
        users.MapPost("/{id}/reset-password", async (string id, HttpContext ctx, AppDb db) =>
        {
            Perms.Require(ctx.U(), "USERS_MANAGE");
            var uid = HttpExt.IntId(id);
            var b = await Body.Read(ctx.Request);
            var pw = b.Str("password", trim: false);
            if (pw == null || pw.Length < 8) throw ApiException.Bad("password: Password must be at least 8 characters");
            var u = await db.Users.FirstOrDefaultAsync(x => x.Id == uid) ?? throw ApiException.NotFound("Record not found");
            u.PasswordHash = BCrypt.Net.BCrypt.HashPassword(pw, 10); u.MustChangePassword = true; u.TokenVersion++;
            await db.SaveChangesAsync();
            await Audit.Write(db, ctx, "USER", uid, u.Username, "PASSWORD_RESET");
            return HttpExt.Ok(new { ok = true });
        });
        users.MapDelete("/{id}", async (string id, HttpContext ctx, AppDb db) =>
        {
            var me = ctx.U(); Perms.Require(me, "USERS_MANAGE");
            var uid = HttpExt.IntId(id);
            if (uid == me.Id) throw ApiException.Bad("You cannot delete your own account");
            var u = await db.Users.FirstOrDefaultAsync(x => x.Id == uid) ?? throw ApiException.NotFound("User not found");
            var history = await db.TaskAssignments.CountAsync(x => x.UserId == uid || x.AssignedById == uid) + await db.TaskUpdates.CountAsync(x => x.UserId == uid)
                + await db.TimeEntries.CountAsync(x => x.UserId == uid || x.ApprovedById == uid) + await db.Tasks.CountAsync(x => x.CreatedById == uid || x.AssigneeId == uid)
                + await db.AuditLogs.CountAsync(x => x.ActorId == uid && x.Action != "LOGIN") + await db.TaskComments.CountAsync(x => x.UserId == uid)
                + await db.TaskApprovals.CountAsync(x => x.UserId == uid) + await db.TaskAttachments.CountAsync(x => x.UploadedById == uid)
                + await db.RecurringTasks.CountAsync(x => x.AssigneeId == uid || x.CreatedById == uid);
            if (history > 0)
            {
                u.Status = "ARCHIVED"; u.TokenVersion++; await db.SaveChangesAsync();
                await Audit.Write(db, ctx, "USER", uid, u.Username, "ARCHIVE", reason: "User has historical records; archived instead of deleted");
                return HttpExt.Ok(new { archived = true, message = "User has historical task records, so the account was archived instead of deleted." });
            }
            await using (var tx = await db.Database.BeginTransactionAsync())
            {
                await db.Notifications.Where(x => x.UserId == uid).ExecuteDeleteAsync();
                await db.ActiveTimers.Where(x => x.UserId == uid).ExecuteDeleteAsync();
                await db.AuditLogs.Where(x => x.ActorId == uid).ExecuteUpdateAsync(s => s.SetProperty(x => x.ActorId, (int?)null));
                await db.Users.Where(x => x.ManagerId == uid).ExecuteUpdateAsync(s => s.SetProperty(x => x.ManagerId, (int?)null));
                await db.Users.Where(x => x.Id == uid).ExecuteDeleteAsync();
                await tx.CommitAsync();
            }
            await Audit.Write(db, ctx, "USER", uid, u.Username, "DELETE");
            return HttpExt.Ok(new { deleted = true });
        });

        // ---------------- notifications ----------------
        var n = api.MapGroup("/notifications");
        n.MapGet("/", async (HttpContext ctx, AppDb db) =>
        {
            var me = ctx.U(); var q = db.Notifications.AsNoTracking().Where(x => x.UserId == me.Id);
            if (ctx.Request.Q("unread") == "1") q = q.Where(x => x.ReadAt == null);
            var take = Math.Min(200, int.TryParse(ctx.Request.Q("limit"), out var l) && l > 0 ? l : 50);
            var items = await q.OrderByDescending(x => x.CreatedAt).Take(take)
                .Select(x => new { x.Id, x.UserId, x.Type, x.Title, x.Body, x.Link, x.TaskId, x.ReadAt, x.CreatedAt }).ToListAsync();
            var unread = await db.Notifications.CountAsync(x => x.UserId == me.Id && x.ReadAt == null);
            return HttpExt.Ok(new { items, unread });
        });
        n.MapGet("/count", async (HttpContext ctx, AppDb db) => HttpExt.Ok(new { unread = await db.Notifications.CountAsync(x => x.UserId == ctx.U().Id && x.ReadAt == null) }));
        n.MapPost("/{id}/read", async (string id, HttpContext ctx, AppDb db) =>
        {
            var nid = HttpExt.IntId(id); var me = ctx.U();
            await db.Notifications.Where(x => x.Id == nid && x.UserId == me.Id).ExecuteUpdateAsync(s => s.SetProperty(x => x.ReadAt, DateTime.UtcNow));
            return HttpExt.Ok(new { ok = true });
        });
        n.MapPost("/read-all", async (HttpContext ctx, AppDb db) =>
        {
            var me = ctx.U();
            await db.Notifications.Where(x => x.UserId == me.Id && x.ReadAt == null).ExecuteUpdateAsync(s => s.SetProperty(x => x.ReadAt, DateTime.UtcNow));
            return HttpExt.Ok(new { ok = true });
        });

        // ---------------- audit ----------------
        api.MapGet("/audit", async (HttpContext ctx, AppDb db) =>
        {
            Perms.Require(ctx.U(), "AUDIT_VIEW");
            var r = ctx.Request; var q = db.AuditLogs.AsNoTracking();
            if (r.Q("entityType") is { } et) q = q.Where(x => x.EntityType == et);
            if (r.Q("action") is { } ac) q = q.Where(x => x.Action == ac);
            if (int.TryParse(r.Q("actorId"), out var aid)) q = q.Where(x => x.ActorId == aid);
            if (int.TryParse(r.Q("entityId"), out var eid)) q = q.Where(x => x.EntityId == eid);
            if (r.Q("q") is { } s) q = q.Where(x => (x.EntityRef != null && x.EntityRef.Contains(s)) || (x.Reason != null && x.Reason.Contains(s)) || (x.Field != null && x.Field.Contains(s)));
            if (D.IsDate(r.Q("from"))) { var f = D.StartUtc(r.Q("from")!); q = q.Where(x => x.CreatedAt >= f); }
            if (D.IsDate(r.Q("to"))) { var t = D.StartUtc(r.Q("to")!).AddDays(1); q = q.Where(x => x.CreatedAt < t); }
            var page = Math.Max(1, int.TryParse(r.Q("page"), out var p) ? p : 1);
            var pageSize = Math.Min(500, int.TryParse(r.Q("pageSize"), out var ps) && ps > 0 ? ps : 50);
            var fmt = r.Q("format");
            var total = await q.CountAsync();
            var rows = await q.OrderByDescending(x => x.CreatedAt).ThenByDescending(x => x.Id).Skip(fmt != null ? 0 : (page - 1) * pageSize).Take(fmt != null ? 20000 : pageSize)
                .Select(x => new { x.Id, x.ActorId, x.EntityType, x.EntityId, x.EntityRef, x.Action, x.Field, x.OldValue, x.NewValue, x.Reason, x.Ip, x.CreatedAt, ActorName = x.Actor == null ? null : x.Actor.Name }).ToListAsync();
            if (fmt == "csv")
                return Csv.Send(Csv.Build(new Csv.Col<dynamic>[]
                {
                    new("Timestamp", x => ((DateTime)x.CreatedAt).ToString("yyyy-MM-dd'T'HH:mm:ss.fff'Z'")), new("User", x => x.ActorName ?? "System"), new("Entity", x => x.EntityType), new("Reference", x => x.EntityRef),
                    new("Action", x => x.Action), new("Field", x => x.Field), new("Old Value", x => x.OldValue ?? ""), new("New Value", x => x.NewValue ?? ""),
                    new("Reason / Comment", x => x.Reason), new("IP", x => x.Ip),
                }, rows.Cast<dynamic>()), "Audit_Log.csv");
            var items = rows.Select(x => new Obj
            {
                ["id"] = x.Id, ["actorId"] = x.ActorId, ["entityType"] = x.EntityType, ["entityId"] = x.EntityId, ["entityRef"] = x.EntityRef, ["action"] = x.Action, ["field"] = x.Field,
                ["oldValue"] = Json.Node(x.OldValue), ["newValue"] = Json.Node(x.NewValue), ["reason"] = x.Reason, ["ip"] = x.Ip, ["createdAt"] = x.CreatedAt,
                ["actor"] = x.ActorId == null ? null : new { id = x.ActorId, name = x.ActorName },
            });
            return HttpExt.Ok(new { items, total, page, pageSize });
        });
        api.MapGet("/audit/facets", async (HttpContext ctx, AppDb db) =>
        {
            Perms.Require(ctx.U(), "AUDIT_VIEW");
            var entityTypes = await db.AuditLogs.Select(x => x.EntityType).Distinct().OrderBy(x => x).ToListAsync();
            var actions = await db.AuditLogs.Select(x => x.Action).Distinct().OrderBy(x => x).ToListAsync();
            return HttpExt.Ok(new { entityTypes, actions });
        });
    }

    /// <summary>Validate and copy user fields from the body (only keys that were sent, when updating).</summary>
    static void ApplyUser(Body b, User u, bool creating)
    {
        bool Want(string k) => creating || b.Has(k);
        if (Want("employeeId")) u.EmployeeId = b.Str("employeeId", true, 1, 30, msg: "Employee ID is required")!;
        if (Want("name")) u.Name = b.Str("name", true, 2, 120, msg: "Name is required")!;
        if (Want("email"))
        {
            var e = b.Str("email", true, msg: "Valid official email is required", lower: true)!;
            if (!EmailRx.IsMatch(e)) throw ApiException.Bad("email: Valid official email is required");
            u.Email = e;
        }
        if (Want("mobile")) { var m = b.Str("mobile"); if (m != null && !MobileRx.IsMatch(m)) throw ApiException.Bad("mobile: Invalid mobile number"); u.Mobile = m; }
        if (Want("departmentId")) u.DepartmentId = b.Int("departmentId", positive: true);
        if (Want("designation")) u.Designation = b.Str("designation", max: 120);
        if (Want("managerId")) u.ManagerId = b.Int("managerId", positive: true);
        if (Want("role")) u.Role = b.Enum("role", RolesAll, true)!;
        if (Want("dateOfJoining")) u.DateOfJoining = D.Parse(b.Str("dateOfJoining"));
        if (Want("username"))
        {
            var un = b.Str("username", true, 3, 40, lower: true)!;
            if (!UsernameRx.IsMatch(un)) throw ApiException.Bad("username: Username may contain letters, numbers, dot, dash, underscore");
            u.Username = un;
        }
        if (Want("status")) u.Status = b.Enum("status", UserStatuses, def: "ACTIVE")!;
        if (Want("permissions"))
        {
            var ps = b.StrList("permissions");
            if (ps.Any(p => !Perms.Grantable.Contains(p))) throw ApiException.Bad("permissions: Invalid permission");
            u.Permissions = ps.Distinct().ToList();
        }
        if (Want("aliases")) u.Aliases = b.StrList("aliases");
        if (Want("availability")) u.Availability = b.Enum("availability", Availabilities, def: "AVAILABLE")!;
    }

    static async Task CheckUnique(AppDb db, User u, int? exceptId)
    {
        var emp = u.EmployeeId.ToLower(); var em = u.Email.ToLower(); var un = u.Username.ToLower();
        if (await db.Users.AnyAsync(x => x.EmployeeId.ToLower() == emp && x.Id != exceptId)) throw ApiException.Bad($"Employee ID \"{u.EmployeeId}\" is already in use");
        if (await db.Users.AnyAsync(x => x.Email.ToLower() == em && x.Id != exceptId)) throw ApiException.Bad($"Email \"{u.Email}\" is already in use");
        if (await db.Users.AnyAsync(x => x.Username.ToLower() == un && x.Id != exceptId)) throw ApiException.Bad($"Username \"{u.Username}\" is already in use");
    }
}
