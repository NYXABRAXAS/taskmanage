using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.EntityFrameworkCore;

namespace ProHorizon.TaskPortal.Services;

/// <summary>
/// Sends e-mail through the Zoho Mail REST API (HTTPS, port 443 – works on Render's free plan, which blocks SMTP ports).
/// The mail leaves from the connected Zoho mailbox itself, so it is authenticated as the company's own mail and is kept in that mailbox's Sent folder.
///
/// Set-up: a Zoho "Self Client" (api-console.zoho.in) gives the client ID and secret (environment: Zoho__ClientId, Zoho__ClientSecret).
/// An administrator then pastes a one-time code in Settings → Email report; the portal exchanges it for a refresh token,
/// which is stored encrypted in the settings table (or supply Zoho__RefreshToken directly).
/// </summary>
public static class ZohoMail
{
    public const string Scopes = "ZohoMail.messages.CREATE,ZohoMail.accounts.READ";
    const string AuthKey = "zohoMailAuth";                 // settings row, value encrypted
    static readonly HttpClient http = new() { Timeout = TimeSpan.FromSeconds(60) };
    static readonly SemaphoreSlim gate = new(1, 1);

    public sealed class Connection
    {
        public string RefreshToken { get; set; } = "";
        public string AccountId { get; set; } = "";
        public string Email { get; set; } = "";             // primary address of the mailbox
        public List<string> SendAs { get; set; } = new();   // addresses this mailbox may send from (primary + aliases)
        public DateTime ConnectedAt { get; set; }
        public string? ConnectedBy { get; set; }
    }

    static Connection? conn; static bool loaded;
    static string? accessToken; static DateTime accessUntil;

    public static bool HasClient => AppConfig.ZohoClientId != "" && AppConfig.ZohoClientSecret != "";

    /// <summary>The connected mailbox (null when not connected). Read once from the database, then kept in memory.</summary>
    public static async Task<Connection?> Get(AppDb db)
    {
        if (loaded) return conn;
        var row = await db.Settings.AsNoTracking().FirstOrDefaultAsync(x => x.Key == AuthKey);
        Connection? c = null;
        if (row != null)
        {
            try
            {
                var blob = JsonNode.Parse(row.Value)?["v"]?.GetValue<string>();
                if (blob != null) c = JsonSerializer.Deserialize<Connection>(Unprotect(blob), Json.Opts);
            }
            catch { c = null; }   // unreadable (e.g. the server's secret changed): treated as not connected
        }
        if (c == null && AppConfig.ZohoRefreshToken != "") c = new Connection { RefreshToken = AppConfig.ZohoRefreshToken };
        conn = c; loaded = true;
        return conn;
    }

    /// <summary>Null when sending is possible, otherwise what is missing.</summary>
    public static async Task<string?> Problem(AppDb db)
    {
        if (!HasClient) return "Zoho client ID / secret are missing on the server (Zoho__ClientId, Zoho__ClientSecret).";
        if (await Get(db) == null) return "The Zoho mailbox is not connected yet. Connect it under \"Zoho mailbox\" below.";
        return null;
    }

    /// <summary>Exchanges the one-time code from the Zoho API console for a refresh token and remembers the mailbox.</summary>
    public static async Task<Connection> Connect(AppDb db, string code, string connectedBy)
    {
        if (!HasClient) throw new InvalidOperationException("Set Zoho__ClientId and Zoho__ClientSecret on the server first.");
        await gate.WaitAsync();
        try
        {
            var tok = await TokenCall(new() { ["grant_type"] = "authorization_code", ["code"] = code.Trim() });
            var refresh = tok["refresh_token"]?.GetValue<string>();
            var access = tok["access_token"]?.GetValue<string>();
            if (string.IsNullOrEmpty(refresh) || string.IsNullOrEmpty(access))
                throw new InvalidOperationException(ZohoError(tok, "Zoho did not return a refresh token") +
                    ". The code is valid for a few minutes and only once – generate a new code and paste it straight away.");
            var c = await ReadAccount(access);
            c.RefreshToken = refresh; c.ConnectedAt = DateTime.UtcNow; c.ConnectedBy = connectedBy;
            await Save(db, c);
            accessToken = access; accessUntil = DateTime.UtcNow.AddSeconds(Math.Max(60, (tok["expires_in"]?.GetValue<int?>() ?? 3600) - 300));
            return c;
        }
        finally { gate.Release(); }
    }

    public static async Task Disconnect(AppDb db)
    {
        await gate.WaitAsync();
        try
        {
            var c = await Get(db);
            if (c != null && c.RefreshToken != "" && c.RefreshToken != AppConfig.ZohoRefreshToken)
            {
                try { using var _ = await http.PostAsync($"{AppConfig.ZohoAccountsUrl}/oauth/v2/token/revoke?token={Uri.EscapeDataString(c.RefreshToken)}", null); } catch { }
            }
            var row = await db.Settings.FirstOrDefaultAsync(x => x.Key == AuthKey);
            if (row != null) { db.Settings.Remove(row); await db.SaveChangesAsync(); }
            conn = AppConfig.ZohoRefreshToken != "" ? new Connection { RefreshToken = AppConfig.ZohoRefreshToken } : null;
            accessToken = null;
        }
        finally { gate.Release(); }
    }

    public static async Task Send(AppDb db, List<MailAddressee> to, List<MailAddressee> cc, string subject, string html, List<MailAttachment> att)
    {
        var why = await Problem(db);
        if (why != null) throw new InvalidOperationException(why);
        var token = await AccessToken(db);
        var c = conn!;
        if (c.AccountId == "")
        {
            // connected through Zoho__RefreshToken only: look the mailbox up once
            var found = await ReadAccount(token);
            c.AccountId = found.AccountId; c.Email = found.Email; c.SendAs = found.SendAs;
        }
        // send from the configured address when this mailbox may use it (primary or alias), otherwise from the mailbox's own address
        var from = c.SendAs.FirstOrDefault(a => a.Equals(AppConfig.EmailFrom, StringComparison.OrdinalIgnoreCase)) ?? c.Email;
        var api = $"{AppConfig.ZohoMailUrl}/api/accounts/{Uri.EscapeDataString(c.AccountId)}";

        var files = new JsonArray();
        foreach (var a in att)
        {
            using var up = new HttpRequestMessage(HttpMethod.Post, $"{api}/messages/attachments?fileName={Uri.EscapeDataString(a.FileName)}") { Content = new ByteArrayContent(a.Content) };
            up.Content.Headers.ContentType = new MediaTypeHeaderValue("application/octet-stream");
            var r = await Call(up, token, "upload the attachment");
            var d = r["data"]; if (d is JsonArray arr) d = arr.Count > 0 ? arr[0] : null;
            if (d?["storeName"] == null) throw new InvalidOperationException("Zoho did not accept the PDF attachment: " + Short(r.ToJsonString()));
            files.Add(new JsonObject { ["storeName"] = d["storeName"]!.GetValue<string>(), ["attachmentPath"] = d["attachmentPath"]?.GetValue<string>(), ["attachmentName"] = d["attachmentName"]?.GetValue<string>() ?? a.FileName });
        }

        var msg = new JsonObject
        {
            ["fromAddress"] = from,
            ["toAddress"] = string.Join(",", to.Select(x => x.Email)),
            ["subject"] = subject,
            ["content"] = html,
            ["mailFormat"] = "html",
            ["askReceipt"] = "no",
        };
        if (cc.Count > 0) msg["ccAddress"] = string.Join(",", cc.Select(x => x.Email));
        if (files.Count > 0) msg["attachments"] = files;
        using var req = new HttpRequestMessage(HttpMethod.Post, $"{api}/messages") { Content = new StringContent(msg.ToJsonString(), Encoding.UTF8, "application/json") };
        await Call(req, token, "send the e-mail");
    }

    public static async Task<string?> SenderAddress(AppDb db)
    {
        var c = await Get(db);
        if (c == null || c.Email == "") return null;
        return c.SendAs.FirstOrDefault(a => a.Equals(AppConfig.EmailFrom, StringComparison.OrdinalIgnoreCase)) ?? c.Email;
    }

    // ---------------- helpers ----------------

    static async Task<string> AccessToken(AppDb db)
    {
        if (accessToken != null && DateTime.UtcNow < accessUntil) return accessToken;
        await gate.WaitAsync();
        try
        {
            if (accessToken != null && DateTime.UtcNow < accessUntil) return accessToken;
            var c = await Get(db) ?? throw new InvalidOperationException("The Zoho mailbox is not connected.");
            var tok = await TokenCall(new() { ["grant_type"] = "refresh_token", ["refresh_token"] = c.RefreshToken });
            var access = tok["access_token"]?.GetValue<string>();
            if (string.IsNullOrEmpty(access))
                throw new InvalidOperationException(ZohoError(tok, "Zoho refused the saved connection") + ". Reconnect the Zoho mailbox in Settings → Email report.");
            accessToken = access; accessUntil = DateTime.UtcNow.AddSeconds(Math.Max(60, (tok["expires_in"]?.GetValue<int?>() ?? 3600) - 300));
            return access;
        }
        finally { gate.Release(); }
    }

    static async Task<JsonObject> TokenCall(Dictionary<string, string> form)
    {
        form["client_id"] = AppConfig.ZohoClientId; form["client_secret"] = AppConfig.ZohoClientSecret;
        using var res = await http.PostAsync($"{AppConfig.ZohoAccountsUrl}/oauth/v2/token", new FormUrlEncodedContent(form));
        var body = await res.Content.ReadAsStringAsync();
        try { return JsonNode.Parse(body) as JsonObject ?? new JsonObject(); }
        catch { throw new InvalidOperationException($"Zoho sign-in failed ({(int)res.StatusCode}): {Short(body)}"); }
    }

    static async Task<Connection> ReadAccount(string token)
    {
        using var req = new HttpRequestMessage(HttpMethod.Get, $"{AppConfig.ZohoMailUrl}/api/accounts");
        var r = await Call(req, token, "read the mailbox");
        var acc = (r["data"] as JsonArray)?.FirstOrDefault() ?? throw new InvalidOperationException("No Zoho mailbox found for this connection.");
        var email = acc["primaryEmailAddress"]?.GetValue<string>() ?? acc["mailboxAddress"]?.GetValue<string>() ?? "";
        var sendAs = new List<string>();
        void Add(string? a) { if (!string.IsNullOrWhiteSpace(a) && !sendAs.Contains(a.Trim(), StringComparer.OrdinalIgnoreCase)) sendAs.Add(a.Trim()); }
        Add(email);
        foreach (var s in (acc["sendMailDetails"] as JsonArray) ?? new JsonArray()) Add(s?["fromAddress"]?.GetValue<string>());
        foreach (var s in (acc["emailAddress"] as JsonArray) ?? new JsonArray()) Add(s?["mailId"]?.GetValue<string>());
        var id = acc["accountId"]?.ToString() ?? "";
        if (id == "" || email == "") throw new InvalidOperationException("Zoho returned an incomplete mailbox: " + Short(acc.ToJsonString()));
        return new Connection { AccountId = id, Email = email, SendAs = sendAs };
    }

    static async Task<JsonObject> Call(HttpRequestMessage req, string token, string what)
    {
        req.Headers.Authorization = new AuthenticationHeaderValue("Zoho-oauthtoken", token);
        req.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
        using var res = await http.SendAsync(req);
        var body = await res.Content.ReadAsStringAsync();
        JsonObject? j = null; try { j = JsonNode.Parse(body) as JsonObject; } catch { }
        var code = j?["status"]?["code"]?.GetValue<int?>();
        if (!res.IsSuccessStatusCode || j == null || (code != null && code >= 400))
        {
            if ((int)res.StatusCode == 401 || code == 401) accessToken = null;   // force a fresh token next time
            var desc = j?["data"]?["moreInfo"]?.ToString() ?? j?["status"]?["description"]?.ToString() ?? body;
            throw new InvalidOperationException($"Zoho could not {what} ({(int)res.StatusCode}): {Short(desc)}");
        }
        return j;
    }

    static string ZohoError(JsonObject tok, string fallback) =>
        tok["error"]?.ToString() is { Length: > 0 } e ? $"{fallback} ({e})" : fallback;

    static string Short(string s) => s.Length > 300 ? s[..300] : s;

    static async Task Save(AppDb db, Connection c)
    {
        var json = new JsonObject { ["v"] = Protect(JsonSerializer.Serialize(c, Json.Opts)) }.ToJsonString();
        var row = await db.Settings.FirstOrDefaultAsync(x => x.Key == AuthKey);
        if (row == null) db.Settings.Add(new Setting { Key = AuthKey, Value = json, UpdatedAt = DateTime.UtcNow });
        else { row.Value = json; row.UpdatedAt = DateTime.UtcNow; }
        await db.SaveChangesAsync();
        conn = c; loaded = true;
    }

    // AES-GCM with a key derived from the server's own secret: the refresh token is never stored in plain text
    static byte[] Key() => SHA256.HashData(Encoding.UTF8.GetBytes("zoho-mail-token:" + AppConfig.JwtSecret));

    static string Protect(string plain)
    {
        var nonce = RandomNumberGenerator.GetBytes(12); var data = Encoding.UTF8.GetBytes(plain);
        var cipher = new byte[data.Length]; var tag = new byte[16];
        using (var aes = new AesGcm(Key(), 16)) aes.Encrypt(nonce, data, cipher, tag);
        return Convert.ToBase64String(nonce.Concat(tag).Concat(cipher).ToArray());
    }

    static string Unprotect(string blob)
    {
        var all = Convert.FromBase64String(blob);
        var nonce = all[..12]; var tag = all[12..28]; var cipher = all[28..]; var plain = new byte[cipher.Length];
        using (var aes = new AesGcm(Key(), 16)) aes.Decrypt(nonce, cipher, tag, plain);
        return Encoding.UTF8.GetString(plain);
    }
}
