using System;
using System.Data.Common;
using Kavita.API.OpenTelemetry;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace Kavita.Database.Interceptors;

public sealed class QueryMetricsInterceptor(IDatabaseMetrics metrics) : QueryDurationInterceptor
{
    protected override void QueryFinished(DbCommand command, CommandSource source, TimeSpan ran)
    {
        metrics.QueryExecuted(ToQuerySource(source), ran);
    }

    private static QuerySource ToQuerySource(CommandSource source) => source switch
    {
        CommandSource.LinqQuery => QuerySource.Linq,
        CommandSource.SaveChanges => QuerySource.SaveChanges,
        CommandSource.ExecuteUpdate or CommandSource.ExecuteDelete => QuerySource.BulkUpdate,
        CommandSource.FromSqlQuery or CommandSource.ExecuteSqlRaw => QuerySource.RawSql,
        CommandSource.Migrations => QuerySource.Migration,
        _ => QuerySource.Other,
    };
}
