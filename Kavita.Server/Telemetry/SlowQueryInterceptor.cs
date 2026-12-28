using System;
using System.Data.Common;
using Kavita.Database.Interceptors;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.Logging;

namespace Kavita.Server.Telemetry;

public sealed class SlowQueryInterceptor(ILogger<SlowQueryInterceptor> logger) : QueryDurationInterceptor
{
    private static readonly TimeSpan SlowQueryThreshold = TimeSpan.FromMilliseconds(500);
    private const int MaxLoggedSqlLength = 2000;

    protected override void QueryFinished(DbCommand command, CommandSource source, TimeSpan ran)
    {
        if (ran < SlowQueryThreshold || source == CommandSource.Migrations) return;

        var sql = command.CommandText;
        if (sql.Length > MaxLoggedSqlLength)
        {
            sql = sql[..MaxLoggedSqlLength] + "...";
        }

        logger.LogWarning("Slow query ({Source}) took {Duration} ms: {Sql}", source, (long) ran.TotalMilliseconds, sql);
    }
}
