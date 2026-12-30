namespace ProHorizon.TaskPortal.Infrastructure;

public static class Audit
{
    /// <summary>Write one audit row (saved immediately; joins any open transaction).</summary>
    public static async Task Write(AppDb db, HttpContext? ctx, string entityType, int? entityId = null, string? entityRef = null, string action = "",
        string? field = null, object? oldValue = null, object? newValue = null, string? reason = null, User? actor = null)
    {
        db.AuditLogs.Add(new AuditLog
        {
            ActorId = actor?.Id ?? (ctx?.Items["user"] as User)?.Id, EntityType = entityType, EntityId = entityId, EntityRef = Cut(entityRef, 200), Action = action,
            Field = field, OldValue = Json.AuditValue(oldValue), NewValue = Json.AuditValue(newValue), Reason = reason, Ip = ctx == null ? "scheduler" : ctx.Ip(),
        });
        await db.SaveChangesAsync();
    }
    /// <summary>One audit row per changed field. Returns the changed field names.</summary>
    public static async Task<List<string>> Diff(AppDb db, HttpContext ctx, string entityType, int entityId, string entityRef, IDictionary<string, object?> before, IDictionary<string, object?> after,
        IEnumerable<string> fields, string action = "UPDATE", string? reason = null)
    {
        var changed = new List<string>();
        foreach (var f in fields)
        {
            before.TryGetValue(f, out var a); after.TryGetValue(f, out var b);
            if (Json.AuditValue(a) != Json.AuditValue(b))
            {
                changed.Add(f);
                await Write(db, ctx, entityType, entityId, entityRef, action, f, a, b, reason);
            }
        }
        return changed;
    }
    static string? Cut(string? s, int n) => s == null ? null : s.Length <= n ? s : s[..n];
}

public static class Notify
{
    /// <summary>In-app notifications for one or many users (the actor is skipped).</summary>
    public static async Task Send(AppDb db, IEnumerable<int?> userIds, string type, string title, string? body = null, string? link = null, int? taskId = null, int? actorId = null)
    {
        var ids = userIds.Where(x => x.HasValue && x.Value > 0 && x != actorId).Select(x => x!.Value).Distinct().ToList();
        if (ids.Count == 0) return;
        foreach (var id in ids)
            db.Notifications.Add(new Notification { UserId = id, Type = type, Title = Trunc(title, 300), Body = string.IsNullOrEmpty(body) ? null : body, Link = link, TaskId = taskId });
        await db.SaveChangesAsync();
    }
    public static Task Send(AppDb db, int? userId, string type, string title, string? body = null, string? link = null, int? taskId = null, int? actorId = null)
        => Send(db, new[] { userId }, type, title, body, link, taskId, actorId);

    /// <summary>Managers who should hear about a task: assignee's manager, task creator and all active super admins.</summary>
    public static async Task<List<int?>> ManagersFor(AppDb db, TaskItem t)
    {
        var ids = new HashSet<int>();
        if (t.CreatedById is int c) ids.Add(c);
        if (t.AssigneeId is int a)
        {
            var m = await db.Users.Where(x => x.Id == a).Select(x => x.ManagerId).FirstOrDefaultAsync();
            if (m is int mm) ids.Add(mm);
        }
        foreach (var id in await db.Users.Where(x => x.Role == Roles.SuperAdmin && x.Status == "ACTIVE").Select(x => x.Id).ToListAsync()) ids.Add(id);
        return ids.Select(x => (int?)x).ToList();
    }
    static string Trunc(string s, int n) => s.Length <= n ? s : s[..n];
}

/// <summary>Configurable settings (Settings page). Stored one JSON value per key.</summary>
public class PortalSettings
{
    public string CompanyName { get; set; } = "ProHorizon Digitech Pvt Ltd";
    public string CompanyShortName { get; set; } = "PROHORIZON";
    public double HoursPerDay { get; set; } = 9;
    public string WorkdayStart { get; set; } = "09:30";
    public string WorkdayEnd { get; set; } = "18:30";
    public List<int> WeekendDays { get; set; } = new() { 0 };   // 0 = Sunday
    public int DeadlineReminderDays { get; set; } = 1;
    public int StaleUpdateDays { get; set; } = 2;
    public string DailySummaryTime { get; set; } = "09:30";
    public string WhatsappManagementNumber { get; set; } = "";
    public string WhatsappGroupLink { get; set; } = "";
    public bool WhatsappBusinessEnabled { get; set; }
    public bool AllowEmployeeManualTime { get; set; }
    public bool ManualTimeNeedsApproval { get; set; } = true;
    public int MaxUpdateBackdateDays { get; set; } = 2;
    // scheduled Daily Task Report e-mail
    public bool EmailReportEnabled { get; set; }
    public string EmailReportTime { get; set; } = "19:00";
    public List<int> EmailReportToIds { get; set; } = new();
    public List<int> EmailReportCcIds { get; set; } = new();

    public static readonly string[] Keys = typeof(PortalSettings).GetProperties().Select(p => JsonNamingPolicy.CamelCase.ConvertName(p.Name)).ToArray();
}

public static class Cfg
{
    static PortalSettings? cache; static DateTime cacheAt;
    static HashSet<string>? hol; static DateTime holAt;

    public static async Task<PortalSettings> Get(AppDb db)
    {
        if (cache != null && (DateTime.UtcNow - cacheAt).TotalSeconds < 30) return cache;
        var obj = JsonSerializer.SerializeToNode(new PortalSettings(), Json.Opts)!.AsObject();
        foreach (var r in await db.Settings.AsNoTracking().ToListAsync())
            if (obj.ContainsKey(r.Key)) obj[r.Key] = Json.Node(r.Value);
        PortalSettings s;
        try { s = obj.Deserialize<PortalSettings>(Json.Opts) ?? new(); } catch { s = new(); }
        cache = s; cacheAt = DateTime.UtcNow;
        return s;
    }
    public static void Invalidate() => cache = null;

    public static async Task<HashSet<string>> Holidays(AppDb db)
    {
        if (hol != null && (DateTime.UtcNow - holAt).TotalSeconds < 30) return hol;
        hol = (await db.Holidays.AsNoTracking().Select(h => h.Date).ToListAsync()).Select(D.Ymd).ToHashSet();
        holAt = DateTime.UtcNow;
        return hol;
    }
    public static void InvalidateHolidays() => hol = null;

    /// <summary>Working days between two dates inclusive (like NETWORKDAYS.INTL).</summary>
    public static async Task<int> WorkingDays(AppDb db, string? from, string? to)
    {
        var a = D.Parse(from); var b = D.Parse(to);
        if (a == null || b == null || a > b) return 0;
        var s = await Get(db); var h = await Holidays(db);
        var n = 0;
        for (var d = a.Value; d <= b.Value; d = d.AddDays(1))
            if (!s.WeekendDays.Contains((int)d.DayOfWeek) && !h.Contains(D.Ymd(d))) n++;
        return n;
    }
}

public record StatusSet(List<StatusDef> List, Dictionary<string, StatusDef> Map)
{
    public string Cat(string? key) => key != null && Map.TryGetValue(key, out var s) ? s.Category : "OPEN";
    public string? CatOrNull(string? key) => key != null && Map.TryGetValue(key, out var s) ? s.Category : null;
    public string Label(string? key) => key != null && Map.TryGetValue(key, out var s) ? s.Label : key ?? "";
    public List<string> KeysIn(params string[] cats) => List.Where(s => cats.Contains(s.Category)).Select(s => s.Key).ToList();
}

public static class Statuses
{
    public const string TestingKey = "TESTING_PENDING";
    public static readonly (string Key, string Label, string Category, string Color)[] Defaults =
    {
        ("NOT_STARTED", "Not Started", "OPEN", "#94a3b8"), ("IN_PROGRESS", "In Progress", "ACTIVE", "#3b82f6"),
        ("PENDING", "Pending", "WAITING", "#f59e0b"), ("ON_HOLD", "On Hold", "WAITING", "#a855f7"),
        ("PENDING_CLIENT", "Pending with Client / Bank", "WAITING", "#f97316"), ("PENDING_INTERNAL", "Pending with Internal Team", "WAITING", "#eab308"),
        ("UNDER_REVIEW", "Under Review", "REVIEW", "#06b6d4"), ("COMPLETED", "Completed", "DONE", "#10b981"),
        ("CANCELLED", "Cancelled", "CLOSED", "#ef4444"), ("NOT_REQUIRED", "Not Required", "CLOSED", "#78716c"),
        ("NOT_IN_SCOPE", "Not in Scope", "CLOSED", "#a8a29e"), ("TBD", "TBD", "OPEN", "#cbd5e1"),
        (TestingKey, "Testing Pending", "TESTING", "#8b5cf6"),   // sort order of these two comes from the migrations that add them
        ("HOSTING_PENDING", "Hosting Pending", "HOSTING", "#d946ef"),
    };
    /// <summary>Key of the Hosting Pending status (found by category: it may have been created by an administrator first).</summary>
    public static string HostingKey(StatusSet st) => st.List.FirstOrDefault(s => s.Active && s.Category == "HOSTING")?.Key ?? throw ApiException.Bad("No Hosting Pending status is configured. Ask the administrator.");
    static StatusSet? cache; static DateTime at;
    public static async Task<StatusSet> Get(AppDb db)
    {
        if (cache != null && (DateTime.UtcNow - at).TotalSeconds < 15) return cache;
        var rows = await db.TaskStatuses.AsNoTracking().OrderBy(s => s.SortOrder).ThenBy(s => s.Id).ToListAsync();
        cache = new StatusSet(rows, rows.ToDictionary(r => r.Key));
        at = DateTime.UtcNow;
        return cache;
    }
    public static void Invalidate() => cache = null;
    public static bool IsOpen(string? cat) => cat != null && cat != "DONE" && cat != "CLOSED";
}

public static class Uploads
{
    public static readonly Dictionary<string, string> Allowed = new(StringComparer.OrdinalIgnoreCase)
    {
        [".png"] = "image/png", [".jpg"] = "image/jpeg", [".jpeg"] = "image/jpeg", [".gif"] = "image/gif", [".webp"] = "image/webp",
        [".pdf"] = "application/pdf", [".txt"] = "text/plain", [".csv"] = "text/csv", [".log"] = "text/plain", [".json"] = "application/json",
        [".doc"] = "application/msword", [".docx"] = "application/vnd.openxmlformats-officedocument.wordprocessingml.document",
        [".xls"] = "application/vnd.ms-excel", [".xlsx"] = "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet",
        [".ppt"] = "application/vnd.ms-powerpoint", [".pptx"] = "application/vnd.openxmlformats-officedocument.presentationml.presentation",
        [".zip"] = "application/zip",
    };
    public static string MimeFor(string name) => Allowed.TryGetValue(Path.GetExtension(name), out var m) ? m : "application/octet-stream";

    public record Saved(string OriginalName, string StoredName, int Size);

    /// <summary>Validate (type, size, count) and store uploaded files under random names.</summary>
    public static async Task<List<Saved>> SaveAll(AppDb db, IFormFileCollection files)
    {
        if (files.Count > 10) throw ApiException.Bad("At most 10 files can be uploaded at once");
        foreach (var f in files)
        {
            var ext = Path.GetExtension(f.FileName).ToLowerInvariant();
            if (!Allowed.ContainsKey(ext)) throw ApiException.Bad($"File type {(ext == "" ? "(none)" : ext)} is not allowed");
            if (f.Length > AppConfig.MaxUploadMb * 1024L * 1024L) throw ApiException.Bad($"File is too large (max {AppConfig.MaxUploadMb} MB)");
        }
        var saved = new List<Saved>();
        foreach (var f in files)
        {
            var stored = $"{DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()}-{Convert.ToHexString(System.Security.Cryptography.RandomNumberGenerator.GetBytes(12)).ToLowerInvariant()}{Path.GetExtension(f.FileName).ToLowerInvariant()}";
            if (AppConfig.FilesInDatabase)
            {
                using var ms = new MemoryStream();
                await f.CopyToAsync(ms);
                db.AttachmentBlobs.Add(new AttachmentBlob { StoredName = stored, Data = ms.ToArray() });
            }
            else
            {
                await using var fs = File.Create(Path.Combine(AppConfig.UploadDir, stored));
                await f.CopyToAsync(fs);
            }
            saved.Add(new Saved(Path.GetFileName(f.FileName), stored, (int)f.Length));
        }
        if (AppConfig.FilesInDatabase && saved.Count > 0)
        {
            await db.SaveChangesAsync();
            // release the file bytes from the change tracker (only the blobs; other tracked entities stay attached)
            foreach (var e in db.ChangeTracker.Entries<AttachmentBlob>().ToList()) e.State = EntityState.Detached;
        }
        return saved;
    }

    /// <summary>Removes stored content again (used when saving the update/attachment rows failed).</summary>
    public static async Task Delete(AppDb db, IEnumerable<Saved> files)
    {
        var names = files.Select(f => f.StoredName).ToList();
        if (names.Count == 0) return;
        try { await db.AttachmentBlobs.Where(b => names.Contains(b.StoredName)).ExecuteDeleteAsync(); } catch { }
        foreach (var n in names) try { File.Delete(Path.Combine(AppConfig.UploadDir, n)); } catch { }
    }

    /// <summary>Content of a stored attachment (database first, then the upload folder), or null when missing.</summary>
    public static async Task<byte[]?> Read(AppDb db, string storedName)
    {
        var blob = await db.AttachmentBlobs.AsNoTracking().Where(b => b.StoredName == storedName).Select(b => b.Data).FirstOrDefaultAsync();
        if (blob != null) return blob;
        var p = Path.Combine(AppConfig.UploadDir, Path.GetFileName(storedName));
        return File.Exists(p) ? await File.ReadAllBytesAsync(p) : null;
    }
}
