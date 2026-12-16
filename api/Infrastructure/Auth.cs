using System.Security.Cryptography;
using System.Text;

namespace ProHorizon.TaskPortal.Infrastructure;

public static class Perms
{
    public const string Cookie = "ph_session";
    public static readonly Dictionary<string, string[]> Map = new()
    {
        ["USERS_MANAGE"] = new[] { Roles.SuperAdmin },
        ["SETTINGS_MANAGE"] = new[] { Roles.SuperAdmin },
        ["IMPORT_DATA"] = new[] { Roles.SuperAdmin },
        ["TASK_DELETE"] = new[] { Roles.SuperAdmin },
        ["TASK_CREATE"] = new[] { Roles.SuperAdmin, Roles.Admin },
        ["TASK_EDIT_ANY"] = new[] { Roles.SuperAdmin, Roles.Admin },
        ["TASK_REVIEW"] = new[] { Roles.SuperAdmin, Roles.Admin },
        ["TASK_ARCHIVE"] = new[] { Roles.SuperAdmin, Roles.Admin },
        ["REPORTS_ALL"] = new[] { Roles.SuperAdmin, Roles.Admin },
        ["AUDIT_VIEW"] = new[] { Roles.SuperAdmin, Roles.Admin },
        ["TEAM_VIEW"] = new[] { Roles.SuperAdmin, Roles.Admin },
        ["TIME_APPROVE"] = new[] { Roles.SuperAdmin, Roles.Admin },
        ["MANUAL_TIME"] = new[] { Roles.SuperAdmin, Roles.Admin },
    };
    /// <summary>Extra permissions grantable to individual users.</summary>
    public static readonly string[] Grantable = { "TASK_CREATE", "REPORTS_ALL", "TEAM_VIEW", "MANUAL_TIME", "AUDIT_VIEW", "TIME_APPROVE" };

    public static bool Can(User? u, string perm) => u != null && ((Map.TryGetValue(perm, out var r) && r.Contains(u.Role)) || u.Permissions.Contains(perm));
    public static bool IsManager(User u) => u.Role is Roles.SuperAdmin or Roles.Admin;
    public static bool SeesAll(User u) => IsManager(u) || u.Permissions.Contains("REPORTS_ALL");
    public static List<string> List(User u) => Map.Keys.Where(p => Can(u, p)).ToList();
    public static void Require(User u, params string[] perms)
    {
        if (!perms.Any(p => Can(u, p))) throw ApiException.Forbidden();
    }

    public static Obj Public(User u) => new()
    {
        ["id"] = u.Id, ["employeeId"] = u.EmployeeId, ["name"] = u.Name, ["email"] = u.Email, ["mobile"] = u.Mobile,
        ["departmentId"] = u.DepartmentId, ["department"] = u.Department == null ? null : new { id = u.Department.Id, name = u.Department.Name },
        ["designation"] = u.Designation, ["managerId"] = u.ManagerId, ["manager"] = u.Manager == null ? null : new { id = u.Manager.Id, name = u.Manager.Name },
        ["role"] = u.Role, ["dateOfJoining"] = u.DateOfJoining, ["username"] = u.Username, ["status"] = u.Status,
        ["permissions"] = u.Permissions, ["aliases"] = u.Aliases, ["availability"] = u.Availability, ["mustChangePassword"] = u.MustChangePassword,
        ["lastLoginAt"] = u.LastLoginAt, ["createdAt"] = u.CreatedAt,
    };
}

/// <summary>Signed session token (HMAC-SHA256 JWT) carried in an httpOnly cookie.</summary>
public static class Session
{
    static string B64(byte[] b) => Convert.ToBase64String(b).TrimEnd('=').Replace('+', '-').Replace('/', '_');
    static byte[] UnB64(string s) { s = s.Replace('-', '+').Replace('_', '/'); return Convert.FromBase64String(s.PadRight(s.Length + (4 - s.Length % 4) % 4, '=')); }

    public static string Sign(int userId, int version)
    {
        var now = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        var header = B64(Encoding.UTF8.GetBytes("{\"alg\":\"HS256\",\"typ\":\"JWT\"}"));
        var payload = B64(Encoding.UTF8.GetBytes(JsonSerializer.Serialize(new { sub = userId, v = version, iat = now, exp = now + AppConfig.SessionHours * 3600 })));
        using var h = new HMACSHA256(Encoding.UTF8.GetBytes(AppConfig.JwtSecret));
        return $"{header}.{payload}.{B64(h.ComputeHash(Encoding.UTF8.GetBytes($"{header}.{payload}")))}";
    }
    public static (int Sub, int V, long Exp)? Verify(string token)
    {
        var parts = token.Split('.');
        if (parts.Length != 3) return null;
        using var h = new HMACSHA256(Encoding.UTF8.GetBytes(AppConfig.JwtSecret));
        var expected = h.ComputeHash(Encoding.UTF8.GetBytes($"{parts[0]}.{parts[1]}"));
        byte[] given;
        try { given = UnB64(parts[2]); } catch { return null; }
        if (!CryptographicOperations.FixedTimeEquals(expected, given)) return null;
        try
        {
            using var doc = JsonDocument.Parse(UnB64(parts[1]));
            var r = doc.RootElement;
            var exp = r.GetProperty("exp").GetInt64();
            if (exp < DateTimeOffset.UtcNow.ToUnixTimeSeconds()) return null;
            return (r.GetProperty("sub").GetInt32(), r.GetProperty("v").GetInt32(), exp);
        }
        catch { return null; }
    }
    public static void Issue(HttpResponse res, User u) =>
        res.Cookies.Append(Perms.Cookie, Sign(u.Id, u.TokenVersion), new CookieOptions
        {
            HttpOnly = true, SameSite = SameSiteMode.Lax, Secure = AppConfig.CookieSecure || res.HttpContext.Request.IsHttps, Path = "/",
            MaxAge = TimeSpan.FromHours(AppConfig.SessionHours), IsEssential = true,
        });
    public static void Clear(HttpResponse res) => res.Cookies.Delete(Perms.Cookie, new CookieOptions { Path = "/" });
}

public static class CurrentUser
{
    public static User U(this HttpContext ctx) => ctx.Items["user"] as User ?? throw new ApiException(401, "Not signed in");
    public static string? Ip(this HttpContext ctx) => ctx.Connection.RemoteIpAddress?.ToString();

    /// <summary>Authenticates /api requests from the session cookie; renews the cookie when half the session is used.</summary>
    public static async Task Authenticate(HttpContext ctx, AppDb db)
    {
        var token = ctx.Request.Cookies[Perms.Cookie];
        if (string.IsNullOrEmpty(token)) throw new ApiException(401, "Not signed in");
        var p = Session.Verify(token) ?? throw new ApiException(401, "Session expired. Please sign in again.");
        var user = await db.Users.Include(x => x.Department).FirstOrDefaultAsync(x => x.Id == p.Sub);
        if (user == null || user.Status != "ACTIVE" || user.TokenVersion != p.V)
        {
            Session.Clear(ctx.Response);
            throw new ApiException(401, "Session is no longer valid");
        }
        ctx.Items["user"] = user;
        if (p.Exp - DateTimeOffset.UtcNow.ToUnixTimeSeconds() < AppConfig.SessionHours * 3600 / 2) Session.Issue(ctx.Response, user);
    }
}
