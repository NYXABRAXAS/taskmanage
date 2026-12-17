using System.Security.Cryptography;
using System.Text;

namespace ProHorizon.TaskPortal.Endpoints;

public static class EmailEndpoints
{
    public static void Map(RouteGroupBuilder api)
    {
        var m = api.MapGroup("/meta/email-report");

        // status for Settings → Email report
        m.MapGet("", async (HttpContext ctx, AppDb db) =>
        {
            Perms.Require(ctx.U(), "SETTINGS_MANAGE");
            var s = await Cfg.Get(db);
            var r = await DailyReportMailer.ResolveRecipients(db, s);
            return HttpExt.Ok(new
            {
                provider = Mailer.Provider,
                fromAddress = AppConfig.EmailFrom,
                configured = Mailer.NotConfiguredReason() == null,
                problem = Mailer.NotConfiguredReason(),
                wakeUpConfigured = AppConfig.CronKey != "",
                timeZone = AppConfig.Tz.Id,
                to = r.To.Select(x => new { id = x.U.Id, name = x.U.Name, email = x.Email }),
                cc = r.Cc.Select(x => new { id = x.U.Id, name = x.U.Name, email = x.Email }),
                missingEmail = r.MissingEmail,
                last = await DailyReportMailer.GetState(db),
            });
        });

        m.MapPost("/test", async (HttpContext ctx, AppDb db) =>
        {
            var me = ctx.U(); Perms.Require(me, "SETTINGS_MANAGE");
            var b = await Body.Read(ctx.Request);
            var to = b.Str("to", true, 3, msg: "Enter the e-mail address for the test")!;
            await DailyReportMailer.SendTest(db, ctx, me, to);
            return HttpExt.Ok(new { ok = true, to });
        }).RequireRateLimiting("mail");

        m.MapPost("/send-now", async (HttpContext ctx, AppDb db) =>
        {
            var me = ctx.U(); Perms.Require(me, "SETTINGS_MANAGE");
            var n = await DailyReportMailer.SendNow(db, ctx, me);
            return HttpExt.Ok(new { ok = true, recipients = n });
        }).RequireRateLimiting("mail");
    }

    /// <summary>
    /// Wake-up URL for an external scheduler (e.g. cron-job.org): /api/cron/daily-report?key=…
    /// Render's free plan sleeps when idle; a call wakes the app and sends today's report if it is due. Safe to call often.
    /// </summary>
    public static void MapCron(WebApplication app)
    {
        app.MapGet("/api/cron/daily-report", async (HttpContext ctx, AppDb db, ILogger<DailyReportMailerLog> log) =>
        {
            var key = ctx.Request.Query["key"].ToString();
            if (AppConfig.CronKey == "" || key.Length == 0 ||
                !CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(key), Encoding.UTF8.GetBytes(AppConfig.CronKey)))
                return Results.Json(new { error = "Not found" }, Json.Opts, statusCode: 404);
            var result = await DailyReportMailer.RunIfDue(db, log);
            return Results.Json(new { ok = true, result, time = D.NowDisplay() }, Json.Opts);
        }).RequireRateLimiting("mail");
    }
}

public sealed class DailyReportMailerLog;
