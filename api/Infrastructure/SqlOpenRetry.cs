using System.Data.Common;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace ProHorizon.TaskPortal.Infrastructure;

/// <summary>
/// Retries opening a SQL connection on transient errors, e.g. Azure SQL "database is not currently available" (40613)
/// while a serverless / free-offer database resumes from auto-pause, which can take up to a minute.
/// Only the connection open is retried, so explicit transactions in the app are unaffected
/// (EF Core's EnableRetryOnFailure would require wrapping every transaction in an execution strategy).
/// </summary>
public sealed class SqlOpenRetry(ILogger<SqlOpenRetry>? log = null) : DbConnectionInterceptor
{
    static readonly HashSet<int> Transient = new()
    {
        40613, 40197, 40501, 40540, 49918, 49919, 49920, 4221, 10928, 10929, 42108, 42109,   // Azure SQL busy / paused / failover
        233, 64, 20, 121, 1205, 10053, 10054, 10060, -2,                                       // network, deadlock, timeout
    };
    static readonly TimeSpan[] Delays = { TimeSpan.FromSeconds(2), TimeSpan.FromSeconds(4), TimeSpan.FromSeconds(8), TimeSpan.FromSeconds(10),
        TimeSpan.FromSeconds(10), TimeSpan.FromSeconds(10), TimeSpan.FromSeconds(10), TimeSpan.FromSeconds(10) };

    static bool IsTransient(SqlException e) => e.Errors.Cast<SqlError>().Any(x => Transient.Contains(x.Number)) || Transient.Contains(e.Number);

    public override async ValueTask<InterceptionResult> ConnectionOpeningAsync(DbConnection connection, ConnectionEventData eventData, InterceptionResult result, CancellationToken cancellationToken = default)
    {
        for (var attempt = 0; ; attempt++)
        {
            try { await connection.OpenAsync(cancellationToken); return InterceptionResult.Suppress(); }
            catch (SqlException e) when (attempt < Delays.Length && IsTransient(e))
            {
                log?.LogWarning("SQL connection attempt {Attempt} failed ({Number}: {Message}); retrying in {Delay}s", attempt + 1, e.Number, e.Message, Delays[attempt].TotalSeconds);
                SqlConnection.ClearPool((SqlConnection)connection);
                await Task.Delay(Delays[attempt], cancellationToken);
            }
        }
    }

    public override InterceptionResult ConnectionOpening(DbConnection connection, ConnectionEventData eventData, InterceptionResult result)
    {
        for (var attempt = 0; ; attempt++)
        {
            try { connection.Open(); return InterceptionResult.Suppress(); }
            catch (SqlException e) when (attempt < Delays.Length && IsTransient(e))
            {
                log?.LogWarning("SQL connection attempt {Attempt} failed ({Number}: {Message}); retrying in {Delay}s", attempt + 1, e.Number, e.Message, Delays[attempt].TotalSeconds);
                SqlConnection.ClearPool((SqlConnection)connection);
                Thread.Sleep(Delays[attempt]);
            }
        }
    }
}
