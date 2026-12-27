using System;
using System.Collections.Generic;
using System.Diagnostics.Metrics;
using Kavita.API.OpenTelemetry;
using Kavita.Server.Extensions;

namespace Kavita.Server.OpenTelemetry;

public class BackgroundJobMetrics: IBackgroundJobMetrics
{
    private const string JobKey = "job.name";

    private readonly Histogram<double> _jobDuration;
    private readonly Histogram<double> _jobWaitDuration;
    private readonly UpDownCounter<long> _runningJobs;

    public BackgroundJobMetrics(IMeterFactory meterFactory)
    {
        var meter = meterFactory.Create(TelemetryExtensions.KavitaMeterName);

        _jobDuration = meter.CreateHistogram(TelemetryExtensions.KavitaMetricsPrefix + "job.duration", unit: "s",
            description: "Duration of a Hangfire job, by job and outcome",
            advice: new InstrumentAdvice<double> { HistogramBucketBoundaries = TelemetryExtensions.DurationBuckets.Long});
        _jobWaitDuration = meter.CreateHistogram(TelemetryExtensions.KavitaMetricsPrefix + "job.wait.duration", unit: "s",
            description: "How long a job was queued before starting",
            advice: new InstrumentAdvice<double> { HistogramBucketBoundaries = TelemetryExtensions.DurationBuckets.Long});
        _runningJobs = meter.CreateUpDownCounter<long>(TelemetryExtensions.KavitaMetricsPrefix + "job.running",
            description: "Number of jobs running");
    }

    public void JobStarted(string job, TimeSpan waited)
    {
        _jobWaitDuration.Record(waited.TotalSeconds, new KeyValuePair<string, object?>(JobKey, job));
        _runningJobs.Add(1, new KeyValuePair<string, object?>(JobKey, job));
    }

    public void JobFinished(string job, TimeSpan ran, Exception? error)
    {
        var outcome = error switch
        {
            null => TelemetryExtensions.Outcomes.Success,
            OperationCanceledException or { InnerException: OperationCanceledException } => TelemetryExtensions.Outcomes.Cancelled,
            _ => TelemetryExtensions.Outcomes.Failed,
        };

        _jobDuration.Record(ran.TotalSeconds, new KeyValuePair<string, object?>(JobKey, job),
            new KeyValuePair<string, object?>(TelemetryExtensions.Outcomes.Key, outcome));
        _runningJobs.Add(-1, new KeyValuePair<string, object?>(JobKey, job));
    }
}
