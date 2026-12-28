using System;

namespace Kavita.API.OpenTelemetry;

public enum QuerySource
{
    Linq,
    SaveChanges,
    BulkUpdate,
    RawSql,
    Migration,
    Other,
}

public interface IDatabaseMetrics
{
    void QueryExecuted(QuerySource source, TimeSpan ran);
}
