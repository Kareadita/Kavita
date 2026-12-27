using System;
using System.Collections.Generic;
using System.Diagnostics.Metrics;
using Kavita.API.OpenTelemetry;
using Kavita.Server.Extensions;

namespace Kavita.Server.OpenTelemetry;

public class FolderWatcherMetrics: IFolderWatcherMetrics
{
    private const string WatcherErrorActionKey = "action";
    private const string PollResultKey = "result";

    private readonly Counter<long> _watcherErrors;
    private readonly Histogram<double> _pollDuration;

    public FolderWatcherMetrics(IMeterFactory meterFactory)
    {
        var meter = meterFactory.Create(TelemetryExtensions.KavitaMeterName);

        _watcherErrors = meter.CreateCounter<long>(TelemetryExtensions.KavitaMetricsPrefix + "watcher.errors",
            description: "Errors in the watcher with their action");
        _pollDuration = meter.CreateHistogram(TelemetryExtensions.KavitaMetricsPrefix + "watcher.poll.duration", unit: "s",
            description: "How long polling takes",
            advice: new InstrumentAdvice<double> { HistogramBucketBoundaries = TelemetryExtensions.DurationBuckets.Medium });
    }


    public void WatcherError(string action)
    {
        _watcherErrors.Add(1, new KeyValuePair<string, object?>(WatcherErrorActionKey, action));
    }

    public void PollFinished(PollResult result, TimeSpan ran)
    {
        _pollDuration.Record(ran.TotalSeconds, new KeyValuePair<string, object?>(PollResultKey, result));
    }
}
