global using System.Text.Json;
global using System.Text.Json.Nodes;
global using Microsoft.EntityFrameworkCore;
global using ProHorizon.TaskPortal.Data;
global using ProHorizon.TaskPortal.Infrastructure;
global using ProHorizon.TaskPortal.Services;
global using Obj = System.Collections.Generic.Dictionary<string, object?>;

using System.Globalization;
using System.Text.RegularExpressions;

namespace ProHorizon.TaskPortal.Infrastructure;

/// <summary>Error returned to the client as { error, details } with the given HTTP status.</summary>
public class ApiException(int status, string message, object? details = null) : Exception(message)
{
    public int Status { get; } = status;
    public object? Details { get; } = details;
    public static ApiException Bad(string m, object? d = null) => new(400, m, d);
    public static ApiException Forbidden(string m = "You do not have permission to perform this action") => new(403, m);
    public static ApiException NotFound(string m = "Not found") => new(404, m);
}

/// <summary>Values from appsettings.json / environment variables, read once at start-up.</summary>
public static class AppConfig
{
    public static string JwtSecret = "";
    public static int SessionHours = 10;
    public static bool CookieSecure;
    public static string[] ClientOrigins = Array.Empty<string>();
    public static string UploadDir = "uploads";
    /// <summary>"Database" (default: attachments stored in SQL Server, survives container restarts) or "Disk" (UploadDir).</summary>
    public static bool FilesInDatabase = true;
    public static bool PdfFontsFromFiles;
    public static string? PdfFontDir;
    public static int MaxUploadMb = 15;
    public static TimeZoneInfo Tz = TimeZoneInfo.Utc;
    public static bool DisableScheduler;
    public static string SeedPassword = "";
    public static string LogDir = "logs";
    /// <summary>E-mail: "Brevo" (HTTPS API, works on hosts that block SMTP ports), "Smtp" (STARTTLS, e.g. port 587) or empty (off).</summary>
    public static string EmailProvider = "", EmailFrom = "", EmailFromName = "", BrevoApiKey = "", BrevoApiUrl = "https://api.brevo.com/v3/smtp/email";
    public static string SmtpHost = "", SmtpUser = "", SmtpPassword = ""; public static int SmtpPort = 587;
    /// <summary>Secret for /api/cron/* (external wake-up service). Empty = endpoint disabled.</summary>
    public static string CronKey = "";
    /// <summary>Zoho Mail API (Email:Provider = "Zoho"): Self Client credentials; India data centre by default.</summary>
    public static string ZohoClientId = "", ZohoClientSecret = "", ZohoRefreshToken = "", ZohoAccountsUrl = "https://accounts.zoho.in", ZohoMailUrl = "https://mail.zoho.in";
    /// <summary>Public address of the portal, used for links in e-mails.</summary>
    public static string PublicUrl = "";

    public static void Load(IConfiguration c, string contentRoot)
    {
        JwtSecret = c["Auth:JwtSecret"] ?? "";
        SessionHours = int.TryParse(c["Auth:SessionHours"], out var h) && h > 0 ? h : 10;
        CookieSecure = string.Equals(c["Auth:CookieSecure"], "true", StringComparison.OrdinalIgnoreCase);
        ClientOrigins = (c["App:ClientOrigin"] ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        PdfFontsFromFiles = string.Equals(c["App:PdfFonts"], "Files", StringComparison.OrdinalIgnoreCase);
        PdfFontDir = c["App:PdfFontDir"];
        FilesInDatabase = !string.Equals(c["App:FileStorage"], "Disk", StringComparison.OrdinalIgnoreCase);
        UploadDir = Path.GetFullPath(Path.Combine(contentRoot, c["App:UploadDir"] ?? "uploads"));
        MaxUploadMb = int.TryParse(c["App:MaxUploadMb"], out var m) && m > 0 ? m : 15;
        DisableScheduler = string.Equals(c["App:DisableScheduler"], "true", StringComparison.OrdinalIgnoreCase);
        SeedPassword = c["Seed:Password"] ?? "";
        LogDir = Path.GetFullPath(Path.Combine(contentRoot, c["App:LogDir"] ?? "logs"));
        EmailProvider = (c["Email:Provider"] ?? "").Trim();
        EmailFrom = (c["Email:FromAddress"] ?? "").Trim();
        EmailFromName = (c["Email:FromName"] ?? "").Trim();
        BrevoApiKey = (c["Email:BrevoApiKey"] ?? "").Trim();
        if (!string.IsNullOrWhiteSpace(c["Email:BrevoApiUrl"])) BrevoApiUrl = c["Email:BrevoApiUrl"]!.Trim();
        SmtpHost = (c["Smtp:Host"] ?? "").Trim(); SmtpUser = (c["Smtp:User"] ?? "").Trim(); SmtpPassword = c["Smtp:Password"] ?? "";
        SmtpPort = int.TryParse(c["Smtp:Port"], out var sp) && sp > 0 ? sp : 587;
        CronKey = (c["Cron:Key"] ?? "").Trim();
        ZohoClientId = (c["Zoho:ClientId"] ?? "").Trim(); ZohoClientSecret = (c["Zoho:ClientSecret"] ?? "").Trim(); ZohoRefreshToken = (c["Zoho:RefreshToken"] ?? "").Trim();
        if (!string.IsNullOrWhiteSpace(c["Zoho:AccountsUrl"])) ZohoAccountsUrl = c["Zoho:AccountsUrl"]!.Trim().TrimEnd('/');
        if (!string.IsNullOrWhiteSpace(c["Zoho:MailUrl"])) ZohoMailUrl = c["Zoho:MailUrl"]!.Trim().TrimEnd('/');
        PublicUrl = (c["App:PublicUrl"] ?? c["RENDER_EXTERNAL_URL"] ?? "").Trim().TrimEnd('/');
        var tzId = c["App:TimeZone"] ?? "Asia/Kolkata";
        Tz = FindTz(tzId) ?? FindTz("India Standard Time") ?? TimeZoneInfo.CreateCustomTimeZone("IST", TimeSpan.FromMinutes(330), "IST", "IST");
        Directory.CreateDirectory(UploadDir);
        Directory.CreateDirectory(LogDir);
    }
    static TimeZoneInfo? FindTz(string id) { try { return TimeZoneInfo.FindSystemTimeZoneById(id); } catch { return null; } }
}

/// <summary>All business dates are calendar days in the app time zone (IST), stored as SQL "date".</summary>
public static class D
{
    public static DateTime NowTz() => TimeZoneInfo.ConvertTimeFromUtc(DateTime.UtcNow, AppConfig.Tz);
    public static DateOnly Today() => DateOnly.FromDateTime(NowTz());
    public static string TodayStr() => Ymd(Today());
    /// <summary>Calendar day (app time zone) of a UTC instant.</summary>
    public static DateOnly DayOf(DateTime utc) => DateOnly.FromDateTime(TimeZoneInfo.ConvertTimeFromUtc(DateTime.SpecifyKind(utc, DateTimeKind.Utc), AppConfig.Tz));
    public static string Ymd(DateOnly d) => d.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
    public static string? Ymd(DateOnly? d) => d.HasValue ? Ymd(d.Value) : null;
    public static DateOnly? Parse(string? s)
    {
        if (string.IsNullOrWhiteSpace(s)) return null;
        var m = Regex.Match(s, @"^(\d{4})-(\d{2})-(\d{2})");
        if (!m.Success) return null;
        try { return new DateOnly(int.Parse(m.Groups[1].Value), int.Parse(m.Groups[2].Value), int.Parse(m.Groups[3].Value)); } catch { return null; }
    }
    public static bool IsDate(string? s) => s != null && Regex.IsMatch(s, @"^\d{4}-\d{2}-\d{2}$") && Parse(s) != null;
    public static string AddDays(string s, int n) => Ymd(Parse(s)!.Value.AddDays(n));
    public static int Diff(DateOnly a, DateOnly b) => a.DayNumber - b.DayNumber;   // a - b
    /// <summary>UTC [start, end) of a calendar day in the app time zone.</summary>
    public static (DateTime Start, DateTime End) DayRange(DateOnly d)
    {
        var local = d.ToDateTime(TimeOnly.MinValue, DateTimeKind.Unspecified);
        var start = TimeZoneInfo.ConvertTimeToUtc(local, AppConfig.Tz);
        return (start, start.AddDays(1));
    }
    public static (string From, string To) MonthBounds(string ym)
    {
        var y = int.Parse(ym[..4]); var m = int.Parse(ym.Substring(5, 2));
        return ($"{y:D4}-{m:D2}-01", $"{y:D4}-{m:D2}-{DateTime.DaysInMonth(y, m):D2}");
    }
    public static (string From, string To) WeekBounds(string s)
    {
        var d = Parse(s)!.Value; var dow = ((int)d.DayOfWeek + 6) % 7; // Monday start
        var from = d.AddDays(-dow);
        return (Ymd(from), Ymd(from.AddDays(6)));
    }
    public static IEnumerable<string> EachDay(string from, string to)
    {
        for (var d = Parse(from)!.Value; d <= Parse(to)!.Value; d = d.AddDays(1)) yield return Ymd(d);
    }
    public static string Pretty(string? s) => Parse(s) is { } d ? d.ToString("dd MMMM yyyy", CultureInfo.GetCultureInfo("en-GB")) : "";
    public static string Short(string? s) => Parse(s) is { } d ? d.ToString("dd MMM yyyy", CultureInfo.GetCultureInfo("en-GB")) : "";
    public static string NowDisplay() => NowTz().ToString("dd MMM yyyy, hh:mm tt", CultureInfo.GetCultureInfo("en-IN"));
    public static (string From, string To) Preset(string? preset, string? from = null, string? to = null)
    {
        var t = TodayStr();
        switch (preset)
        {
            case "today": return (t, t);
            case "yesterday": { var y = AddDays(t, -1); return (y, y); }
            case "week": return (WeekBounds(t).From, t);
            case "month": return (t[..8] + "01", t);
            case "prev_month": { var d = Parse(t[..8] + "01")!.Value.AddDays(-1); return MonthBounds(Ymd(d)[..7]); }
            case "custom": return (from ?? t, to ?? t);
            case "all": return ("2000-01-01", "2100-12-31");
            default: return (from ?? t[..8] + "01", to ?? t);
        }
    }
    /// <summary>UTC start of 'yyyy-MM-dd' in the app time zone (for createdAt filters).</summary>
    public static DateTime StartUtc(string s) => DayRange(Parse(s)!.Value).Start;
}

public static class Num
{
    public static double? R2(double? n) => n is null || double.IsNaN(n.Value) || double.IsInfinity(n.Value) ? null : Math.Round(n.Value * 100, MidpointRounding.AwayFromZero) / 100;
    public static double R2(double n) => Math.Round(n * 100, MidpointRounding.AwayFromZero) / 100;
    public static double? D(decimal? v) => v.HasValue ? (double)v.Value : null;
}

/// <summary>Request-body reader with zod-like coercion and validation. Messages are "field: problem".</summary>
public sealed class Body
{
    readonly JsonObject o;
    Body(JsonObject o) { this.o = o; }
    public static Body Empty() => new(new JsonObject());
    public static async Task<Body> Read(HttpRequest req)
    {
        if (req.HasFormContentType)
        {
            var form = await req.ReadFormAsync();
            var jo = new JsonObject();
            foreach (var kv in form) jo[kv.Key] = kv.Value.ToString();
            return new Body(jo);
        }
        using var sr = new StreamReader(req.Body);
        var text = await sr.ReadToEndAsync();
        if (string.IsNullOrWhiteSpace(text)) return Empty();
        try { return JsonNode.Parse(text) is JsonObject jo ? new Body(jo) : throw ApiException.Bad("Invalid JSON body"); }
        catch (JsonException) { throw ApiException.Bad("Invalid JSON body"); }
    }
    public bool Has(string k) => o.ContainsKey(k);
    public JsonNode? Raw(string k) => o[k];
    public IEnumerable<string> Keys => o.Select(kv => kv.Key);
    static ApiException Err(string k, string m) => ApiException.Bad($"{k}: {m}", new[] { $"{k}: {m}" });

    static string? AsString(JsonNode? n) => n switch
    {
        null => null,
        JsonValue v when v.TryGetValue<string>(out var s) => s,
        JsonValue v => v.ToJsonString(),
        _ => n.ToJsonString(),
    };

    /// <summary>String field. Empty strings become null (unless keepEmpty). Trims by default.</summary>
    public string? Str(string k, bool required = false, int min = 0, int max = int.MaxValue, string? msg = null, bool trim = true, Regex? pattern = null, string? patternMsg = null, bool lower = false)
    {
        var n = o[k];
        if (n is JsonValue jv && jv.GetValueKind() is not (JsonValueKind.String or JsonValueKind.Number or JsonValueKind.True or JsonValueKind.False)) n = null;
        if (n is not null and not JsonValue) throw Err(k, msg ?? "Expected text");
        var s = AsString(n);
        if (s != null && trim) s = s.Trim();
        if (s != null && lower) s = s.ToLowerInvariant();
        if (string.IsNullOrEmpty(s)) { if (required) throw Err(k, msg ?? "Required"); return null; }
        if (s.Length < min) throw Err(k, msg ?? $"Must be at least {min} characters");
        if (s.Length > max) throw Err(k, msg ?? $"Must be at most {max} characters");
        if (pattern != null && !pattern.IsMatch(s)) throw Err(k, patternMsg ?? msg ?? "Invalid format");
        return s;
    }
    public decimal? Dec(string k, bool required = false, decimal? min = null, decimal? max = null, string? minMsg = null, string? maxMsg = null)
    {
        var n = o[k];
        var s = AsString(n);
        if (string.IsNullOrWhiteSpace(s) || s == "null") { if (required) throw Err(k, "Required"); return null; }
        if (!decimal.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out var v)) throw Err(k, "Expected a number");
        if (min.HasValue && v < min) throw Err(k, minMsg ?? $"Must be at least {min}");
        if (max.HasValue && v > max) throw Err(k, maxMsg ?? $"Must be at most {max}");
        return v;
    }
    public int? Int(string k, bool required = false, int? min = null, int? max = null, bool positive = false)
    {
        var d = Dec(k, required, min, max);
        if (d is null) return null;
        if (d != Math.Floor(d.Value)) throw Err(k, "Expected a whole number");
        if (positive && d <= 0) throw Err(k, "Must be positive");
        return (int)d;
    }
    public bool? Bool(string k, bool required = false)
    {
        var n = o[k];
        if (n is JsonValue v && v.GetValueKind() == JsonValueKind.True) return true;
        if (n is JsonValue v2 && v2.GetValueKind() == JsonValueKind.False) return false;
        var s = AsString(n);
        if (s == "true") return true; if (s == "false") return false;
        if (required) throw Err(k, "Expected true/false");
        return null;
    }
    static readonly Regex DateRx = new(@"^\d{4}-\d{2}-\d{2}$");
    /// <summary>Date 'yyyy-MM-dd'; '' or null → null.</summary>
    public string? Date(string k, bool required = false, string? msg = null)
    {
        var s = Str(k);
        if (s == null) { if (required) throw Err(k, msg ?? "Date is required"); return null; }
        if (!DateRx.IsMatch(s) || D.Parse(s) == null) throw Err(k, msg ?? "Date must be YYYY-MM-DD");
        return s;
    }
    public List<int> IntList(string k, bool positive = true)
    {
        var n = o[k];
        if (n is null) return new();
        if (n is not JsonArray arr) throw Err(k, "Expected a list");
        var list = new List<int>();
        foreach (var x in arr)
        {
            var s = AsString(x);
            if (!int.TryParse(s, NumberStyles.Integer, CultureInfo.InvariantCulture, out var v) || (positive && v <= 0)) throw Err(k, "Expected a list of ids");
            list.Add(v);
        }
        return list;
    }
    public List<string> StrList(string k, int minLen = 1, int maxLen = 200)
    {
        var n = o[k];
        if (n is null) return new();
        if (n is not JsonArray arr) throw Err(k, "Expected a list");
        var list = new List<string>();
        foreach (var x in arr)
        {
            var s = AsString(x)?.Trim() ?? "";
            if (s.Length < minLen || s.Length > maxLen) throw Err(k, $"Each item must be {minLen}-{maxLen} characters");
            list.Add(s);
        }
        return list;
    }
    public string? Enum(string k, string[] allowed, bool required = false, string? def = null)
    {
        var s = Str(k);
        if (s == null) { if (required && def == null) throw Err(k, $"Expected one of {string.Join(", ", allowed)}"); return def; }
        if (!allowed.Contains(s)) throw Err(k, $"Invalid value. Expected one of {string.Join(", ", allowed)}");
        return s;
    }
}

public static class Json
{
    public static readonly JsonSerializerOptions Opts = Configure(new JsonSerializerOptions(JsonSerializerDefaults.Web));
    public static JsonSerializerOptions Configure(JsonSerializerOptions o)
    {
        o.PropertyNamingPolicy = JsonNamingPolicy.CamelCase;
        o.DictionaryKeyPolicy = null;
        o.Converters.Add(new UtcDateTimeConverter());
        o.Converters.Add(new DateOnlyConverter());
        o.ReferenceHandler = System.Text.Json.Serialization.ReferenceHandler.IgnoreCycles;
        o.Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping;
        return o;
    }
    public static string Ser(object? v) => JsonSerializer.Serialize(v, Opts);
    public static JsonNode? Node(string? json) { if (string.IsNullOrEmpty(json)) return null; try { return JsonNode.Parse(json); } catch { return JsonValue.Create(json); } }
    /// <summary>Normalise a value for audit storage (dates → yyyy-MM-dd, decimals → numbers).</summary>
    public static string? AuditValue(object? v) => v switch
    {
        null => null,
        DateOnly d => Ser(D.Ymd(d)),
        decimal m => Ser((double)m),
        _ => Ser(v),
    };

    sealed class UtcDateTimeConverter : System.Text.Json.Serialization.JsonConverter<DateTime>
    {
        public override DateTime Read(ref Utf8JsonReader r, Type t, JsonSerializerOptions o) => r.GetDateTime().ToUniversalTime();
        public override void Write(Utf8JsonWriter w, DateTime v, JsonSerializerOptions o)
        {
            var u = v.Kind == DateTimeKind.Local ? v.ToUniversalTime() : DateTime.SpecifyKind(v, DateTimeKind.Utc);
            w.WriteStringValue(u.ToString("yyyy-MM-dd'T'HH:mm:ss.fff'Z'", CultureInfo.InvariantCulture));
        }
    }
    sealed class DateOnlyConverter : System.Text.Json.Serialization.JsonConverter<DateOnly>
    {
        public override DateOnly Read(ref Utf8JsonReader r, Type t, JsonSerializerOptions o) => D.Parse(r.GetString()) ?? throw new JsonException("Invalid date");
        public override void Write(Utf8JsonWriter w, DateOnly v, JsonSerializerOptions o) => w.WriteStringValue(D.Ymd(v));
    }
}

public static class HttpExt
{
    public static int IntId(string? v)
    {
        if (!int.TryParse(v, out var n) || n <= 0) throw ApiException.Bad("Invalid id");
        return n;
    }
    public static string? Q(this HttpRequest r, string k) { var v = r.Query[k].ToString(); return string.IsNullOrEmpty(v) ? null : v; }
    public static IResult Created(object? v) => Results.Json(v, Json.Opts, statusCode: 201);
    public static IResult Ok(object? v) => Results.Json(v, Json.Opts);
}

public static class Snap
{
    /// <summary>Copy the named (camelCase) properties of an entity into a dictionary, for audit diffs.</summary>
    public static Dictionary<string, object?> Of(object o, IEnumerable<string> fields)
    {
        var t = o.GetType(); var d = new Dictionary<string, object?>();
        foreach (var f in fields)
        {
            var p = t.GetProperty(char.ToUpperInvariant(f[0]) + f[1..]);
            if (p == null) continue;
            var v = p.GetValue(o);
            d[f] = v is List<string> l ? l.ToList() : v;
        }
        return d;
    }
}
