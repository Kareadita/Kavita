using System;
using System.Collections.Generic;
using System.Diagnostics.Metrics;
using Kavita.API.OpenTelemetry;
using Kavita.Server.Extensions;

namespace Kavita.Server.OpenTelemetry;

public class DatabaseMetrics: IDatabaseMetrics
{
    private const string SourceKey = "source";

    private readonly Histogram<double> _queryDuration;

    public DatabaseMetrics(IMeterFactory meterFactory)
    {
        var meter = meterFactory.Create(TelemetryExtensions.KavitaMeterName);

        _queryDuration = meter.CreateHistogram(TelemetryExtensions.KavitaMetricsPrefix + "db.query.duration", unit: "s",
            description: "Duration of a database query, including reading its rows, by what issued it",
            advice: new InstrumentAdvice<double> { HistogramBucketBoundaries = TelemetryExtensions.DurationBuckets.Short });
    }

    public void QueryExecuted(QuerySource source, TimeSpan ran)
    {
        _queryDuration.Record(ran.TotalSeconds, new KeyValuePair<string, object?>(SourceKey, source));
    }
}
