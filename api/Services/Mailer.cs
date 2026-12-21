using System.Net;
using System.Net.Http.Headers;
using System.Net.Mail;

namespace ProHorizon.TaskPortal.Services;

public record MailAddressee(string Email, string? Name = null);
public record MailAttachment(string FileName, byte[] Content, string MimeType);

/// <summary>Sends e-mail through the Zoho Mail API (see ZohoMail), Brevo's HTTPS API (port 443; works on Render's free plan, which blocks SMTP ports) or plain SMTP with STARTTLS.</summary>
public static class Mailer
{
    static readonly HttpClient http = new() { Timeout = TimeSpan.FromSeconds(60) };

    public static string Provider => AppConfig.EmailProvider.ToLowerInvariant() switch
    {
        "zoho" => "Zoho",
        "brevo" => "Brevo",
        "smtp" => "SMTP",
        _ => "",
    };

    /// <summary>Null when sending is possible, otherwise what is missing (for the Settings page).</summary>
    public static async Task<string?> NotConfiguredReason(AppDb db)
    {
        if (Provider == "") return "E-mail is not set up on the server (Email__Provider is empty).";
        if (Provider == "Zoho") return await ZohoMail.Problem(db);
        if (string.IsNullOrWhiteSpace(AppConfig.EmailFrom)) return "Sender address is missing (Email__FromAddress).";
        if (Provider == "Brevo" && AppConfig.BrevoApiKey == "") return "Brevo API key is missing (Email__BrevoApiKey).";
        if (Provider == "SMTP" && (AppConfig.SmtpHost == "" || AppConfig.SmtpUser == "")) return "SMTP host or user is missing (Smtp__Host, Smtp__User).";
        return null;
    }

    /// <summary>The address the e-mails are sent from.</summary>
    public static async Task<string?> FromAddress(AppDb db) => Provider == "Zoho" ? await ZohoMail.SenderAddress(db) : AppConfig.EmailFrom;

    public static async Task Send(AppDb db, List<MailAddressee> to, List<MailAddressee> cc, string subject, string html, List<MailAttachment>? attachments = null)
    {
        var why = await NotConfiguredReason(db);
        if (why != null) throw new InvalidOperationException(why);
        if (to.Count == 0) throw new InvalidOperationException("No recipient with a valid e-mail address.");
        var fromName = AppConfig.EmailFromName != "" ? AppConfig.EmailFromName : "ProHorizon Task Portal";
        if (Provider == "Zoho") await ZohoMail.Send(db, to, cc, subject, html, attachments ?? new());
        else if (Provider == "Brevo") await SendBrevo(to, cc, subject, html, attachments ?? new(), fromName);
        else await SendSmtp(to, cc, subject, html, attachments ?? new(), fromName);
    }

    static async Task SendBrevo(List<MailAddressee> to, List<MailAddressee> cc, string subject, string html, List<MailAttachment> att, string fromName)
    {
        static object A(MailAddressee a) => string.IsNullOrWhiteSpace(a.Name) ? new { email = a.Email } : new { email = a.Email, name = a.Name };
        var payload = new Dictionary<string, object>
        {
            ["sender"] = new { email = AppConfig.EmailFrom, name = fromName },
            ["to"] = to.Select(A).ToList(),
            ["subject"] = subject,
            ["htmlContent"] = html,
        };
        if (cc.Count > 0) payload["cc"] = cc.Select(A).ToList();
        if (att.Count > 0) payload["attachment"] = att.Select(a => new { name = a.FileName, content = Convert.ToBase64String(a.Content) }).ToList();
        using var req = new HttpRequestMessage(HttpMethod.Post, AppConfig.BrevoApiUrl)
        {
            Content = new StringContent(System.Text.Json.JsonSerializer.Serialize(payload), System.Text.Encoding.UTF8, "application/json"),
        };
        req.Headers.Add("api-key", AppConfig.BrevoApiKey);
        req.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
        using var res = await http.SendAsync(req);
        if (!res.IsSuccessStatusCode)
        {
            var body = await res.Content.ReadAsStringAsync();
            if (body.Length > 400) body = body[..400];
            throw new InvalidOperationException($"Brevo refused the e-mail ({(int)res.StatusCode}): {body}");
        }
    }

    static async Task SendSmtp(List<MailAddressee> to, List<MailAddressee> cc, string subject, string html, List<MailAttachment> att, string fromName)
    {
        using var msg = new MailMessage { From = new MailAddress(AppConfig.EmailFrom, fromName), Subject = subject, Body = html, IsBodyHtml = true };
        foreach (var a in to) msg.To.Add(new MailAddress(a.Email, a.Name));
        foreach (var a in cc) msg.CC.Add(new MailAddress(a.Email, a.Name));
        foreach (var a in att) msg.Attachments.Add(new Attachment(new MemoryStream(a.Content), a.FileName, a.MimeType));
        // System.Net.Mail supports STARTTLS (e.g. Zoho smtppro.zoho.in:587), not implicit TLS on 465
        using var client = new SmtpClient(AppConfig.SmtpHost, AppConfig.SmtpPort)
        {
            EnableSsl = true,
            Credentials = new NetworkCredential(AppConfig.SmtpUser, AppConfig.SmtpPassword),
            Timeout = 60000,
        };
        await client.SendMailAsync(msg);
    }

    /// <summary>A usable address: real-looking and not one of the seed placeholders (*.local).</summary>
    public static bool Deliverable(string? email) =>
        !string.IsNullOrWhiteSpace(email) && MailAddress.TryCreate(email.Trim(), out var m) && !m.Host.EndsWith(".local", StringComparison.OrdinalIgnoreCase) && m.Host.Contains('.');
}
