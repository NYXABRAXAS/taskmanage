// ProHorizon Internal Task Management & Productivity Portal - ASP.NET Core API + React (wwwroot) on SQL Server.
//
//   dotnet run                                   start the portal (applies DB migrations, seeds master data on an empty DB)
//   dotnet run -- seed                           (re)apply master data + default users, then exit
//   dotnet run -- import "<file.xlsx>" <user>     import the developer task report as <user> (username), then exit
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.Data.SqlClient;
using ProHorizon.TaskPortal.Endpoints;

var builder = WebApplication.CreateBuilder(args);
AppConfig.Load(builder.Configuration, builder.Environment.ContentRootPath);
if (AppConfig.JwtSecret.Length < 32)
{
    // No key configured: create a random session key once and keep it in App_Data\session.key, so sessions survive restarts.
    // (Set Auth:JwtSecret to manage it yourself, e.g. when several servers share one database.)
    var keyFile = Path.Combine(builder.Environment.ContentRootPath, "App_Data", "session.key");
    try
    {
        Directory.CreateDirectory(Path.GetDirectoryName(keyFile)!);
        if (!File.Exists(keyFile)) File.WriteAllText(keyFile, Convert.ToHexString(System.Security.Cryptography.RandomNumberGenerator.GetBytes(48)));
        AppConfig.JwtSecret = File.ReadAllText(keyFile).Trim();
    }
    catch (Exception e)
    {
        Console.Error.WriteLine($"Could not create {keyFile}: {e.Message}\nGive the IIS application pool identity Modify rights on the App_Data folder, or set Auth:JwtSecret (32+ characters).");
        return 1;
    }
}
var conn = builder.Configuration.GetConnectionString("Default");
if (string.IsNullOrWhiteSpace(conn)) { Console.Error.WriteLine("ConnectionStrings:Default is not set in appsettings.json."); return 1; }

builder.Services.AddSingleton<SqlOpenRetry>();
builder.Services.AddDbContext<AppDb>((sp, o) => o.UseSqlServer(conn, s => s.CommandTimeout(120).UseCompatibilityLevel(130)).AddInterceptors(sp.GetRequiredService<SqlOpenRetry>()));
builder.Services.ConfigureHttpJsonOptions(o => Json.Configure(o.SerializerOptions));
builder.Services.Configure<FormOptions>(o => o.MultipartBodyLengthLimit = Math.Max(AppConfig.MaxUploadMb, 20) * 10L * 1024 * 1024);
builder.WebHost.ConfigureKestrel(k => k.Limits.MaxRequestBodySize = Math.Max(AppConfig.MaxUploadMb, 20) * 10L * 1024 * 1024);
builder.Services.AddRateLimiter(o =>
{
    o.RejectionStatusCode = 429;
    o.GlobalLimiter = PartitionedRateLimiter.Create<HttpContext, string>(ctx =>
        ctx.Request.Path.StartsWithSegments("/api")
            ? RateLimitPartition.GetFixedWindowLimiter(ctx.Connection.RemoteIpAddress?.ToString() ?? "?", _ => new FixedWindowRateLimiterOptions { PermitLimit = 600, Window = TimeSpan.FromMinutes(1) })
            : RateLimitPartition.GetNoLimiter("static"));
    // e-mail sending (test / send now / wake-up URL): at most 20 per 10 minutes per client
    o.AddPolicy("mail", ctx => RateLimitPartition.GetFixedWindowLimiter(ctx.Connection.RemoteIpAddress?.ToString() ?? "?", _ => new FixedWindowRateLimiterOptions { PermitLimit = 20, Window = TimeSpan.FromMinutes(10) }));
    o.OnRejected = async (c, ct) => await c.HttpContext.Response.WriteAsJsonAsync(new { error = "Too many requests. Please slow down." }, ct);
});
builder.Services.AddHostedService<Scheduler>();
builder.Services.Configure<ForwardedHeadersOptions>(o =>
{
    o.ForwardedHeaders = Microsoft.AspNetCore.HttpOverrides.ForwardedHeaders.XForwardedFor | Microsoft.AspNetCore.HttpOverrides.ForwardedHeaders.XForwardedProto;
    o.KnownIPNetworks.Clear(); o.KnownProxies.Clear(); o.ForwardLimit = 1;
});

var app = builder.Build();

// ------------------------------------------------------------------ database ------------------------------------------------------------------
using (var scope = app.Services.CreateScope())
{
    var db = scope.ServiceProvider.GetRequiredService<AppDb>();
    try { await db.Database.MigrateAsync(); }
    catch (Exception e)
    {
        Console.Error.WriteLine($"Could not connect to / migrate the database: {e.Message}\nCheck ConnectionStrings:Default in appsettings.json.");
        return 1;
    }
    var cmd = args.FirstOrDefault(a => !a.StartsWith("--"))?.ToLowerInvariant();
    if (cmd == "seed") { await Seeder.Run(db); return 0; }
    if (cmd == "import" && !await db.Users.AnyAsync()) await Seeder.Run(db);
    if (cmd == "import")
    {
        var rest = args.Where(a => !a.StartsWith("--")).Skip(1).ToArray();
        if (rest.Length < 1) { Console.Error.WriteLine("Usage: dotnet run -- import \"<file.xlsx>\" [username]"); return 1; }
        return await ImportService.Cli(db, rest[0], rest.Length > 1 ? rest[1] : "superadmin");
    }
    if (!await db.Users.AnyAsync()) await Seeder.Run(db);
}

// ------------------------------------------------------------------ pipeline ------------------------------------------------------------------
app.UseForwardedHeaders();
app.Use(async (ctx, next) =>
{
    var h = ctx.Response.Headers;
    h["X-Content-Type-Options"] = "nosniff"; h["X-Frame-Options"] = "SAMEORIGIN"; h["Referrer-Policy"] = "no-referrer";
    h["Cross-Origin-Opener-Policy"] = "same-origin"; h["Cross-Origin-Resource-Policy"] = "same-origin"; h["X-DNS-Prefetch-Control"] = "off";
    if (ctx.Request.IsHttps) h["Strict-Transport-Security"] = "max-age=15552000; includeSubDomains";
    await next();
});

// Errors -> { error, details }
app.Use(async (ctx, next) =>
{
    try { await next(); }
    catch (Exception ex)
    {
        int status; string msg; object? details = null;
        switch (ex)
        {
            case ApiException a: status = a.Status; msg = a.Message; details = a.Details; break;
            case DbUpdateException { InnerException: SqlException { Number: 2601 or 2627 } }: status = 409; msg = "A record with the same unique value already exists"; break;
            case BadHttpRequestException b: status = b.StatusCode; msg = b.StatusCode == 413 ? $"File is too large (max {AppConfig.MaxUploadMb} MB)" : "Invalid request"; break;
            case OperationCanceledException when ctx.RequestAborted.IsCancellationRequested: return;
            default:
                status = 500; msg = "Something went wrong. The error has been logged.";
                var who = (ctx.Items["user"] as User)?.Id.ToString() ?? "-";
                app.Logger.LogError(ex, "Unhandled error {Method} {Path}", ctx.Request.Method, ctx.Request.Path);
                try { await File.AppendAllTextAsync(Path.Combine(AppConfig.LogDir, "error.log"), $"{DateTime.UtcNow:O} {ctx.Request.Method} {ctx.Request.Path}{ctx.Request.QueryString} user={who}\n{ex}\n\n"); } catch { }
                break;
        }
        if (ctx.Response.HasStarted) return;
        ctx.Response.Clear();
        ctx.Response.StatusCode = status;
        await ctx.Response.WriteAsJsonAsync(new { error = msg, details }, Json.Opts);
    }
});
app.UseRateLimiter();

// CSRF defence for cookie auth: state-changing requests must come from our own origin (requests without Origin are allowed).
app.Use(async (ctx, next) =>
{
    if (ctx.Request.Path.StartsWithSegments("/api") && !HttpMethods.IsGet(ctx.Request.Method) && !HttpMethods.IsHead(ctx.Request.Method) && !HttpMethods.IsOptions(ctx.Request.Method))
    {
        var origin = ctx.Request.Headers.Origin.ToString();
        if (!string.IsNullOrEmpty(origin))
        {
            var self = $"{ctx.Request.Scheme}://{ctx.Request.Host}";
            if (!string.Equals(origin, self, StringComparison.OrdinalIgnoreCase) && !AppConfig.ClientOrigins.Contains(origin, StringComparer.OrdinalIgnoreCase))
                throw ApiException.Forbidden("Cross-site request blocked");
        }
    }
    await next();
});

// Authentication for /api (except health, login, logout and the key-protected wake-up URL /api/cron/*)
app.Use(async (ctx, next) =>
{
    var p = ctx.Request.Path;
    if (p.StartsWithSegments("/api") && !p.StartsWithSegments("/api/health") && !p.StartsWithSegments("/api/auth/login") && !p.StartsWithSegments("/api/auth/logout") && !p.StartsWithSegments("/api/cron"))
        await CurrentUser.Authenticate(ctx, ctx.RequestServices.GetRequiredService<AppDb>());
    await next();
});

// Never cache API responses
app.Use(async (ctx, next) =>
{
    if (ctx.Request.Path.StartsWithSegments("/api")) ctx.Response.Headers.CacheControl = "no-store";
    await next();
});

// liveness only (no database call): used by Render's health check so a paused Azure SQL database is not kept awake
app.MapGet("/api/health/live", () => Results.Json(new { ok = true, time = DateTime.UtcNow }, Json.Opts));
app.MapGet("/api/health", async (AppDb db) =>
{
    try { await db.Database.ExecuteSqlRawAsync("SELECT 1"); return Results.Json(new { ok = true, db = "up", time = DateTime.UtcNow }, Json.Opts); }
    catch { return Results.Json(new { ok = false, db = "down" }, Json.Opts, statusCode: 503); }
});
var api = app.MapGroup("/api");
AccountEndpoints.Map(api);
MetaEndpoints.Map(api);
TaskEndpoints.Map(api);
WorkEndpoints.Map(api);
ReportEndpoints.Map(api);
ImportEndpoints.Map(api);
EmailEndpoints.Map(api);
EmailEndpoints.MapCron(app);
api.Map("/{**rest}", () => Results.Json(new { error = "API route not found" }, Json.Opts, statusCode: 404));

// React front end (wwwroot) with SPA fallback
app.UseDefaultFiles();
app.UseStaticFiles(new StaticFileOptions
{
    OnPrepareResponse = c =>
    {
        if (c.File.Name == "index.html") c.Context.Response.Headers.CacheControl = "no-cache";
        else if (c.Context.Request.Path.StartsWithSegments("/assets")) c.Context.Response.Headers.CacheControl = "public, max-age=31536000, immutable";
    },
});
app.MapFallbackToFile("index.html", new StaticFileOptions { OnPrepareResponse = c => c.Context.Response.Headers.CacheControl = "no-cache" });

app.Logger.LogInformation("ProHorizon Task Portal ready on {Urls}", builder.Configuration["Urls"] ?? builder.Configuration["ASPNETCORE_URLS"] ?? "http://localhost:5000");
// refresh optimizer statistics in the background once the app is up (can take a while on a busy server; never blocks start-up)
app.Lifetime.ApplicationStarted.Register(() => _ = Task.Run(async () =>
{
    using var scope = app.Services.CreateScope();
    await AppDb.RefreshStatistics(scope.ServiceProvider.GetRequiredService<AppDb>());
}));
await app.RunAsync();
return 0;
