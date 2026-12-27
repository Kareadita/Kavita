using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Diagnostics.Metrics;
using System.Threading.Tasks;
using Kavita.API.OpenTelemetry;
using Kavita.Models.Entities.Enums;
using Kavita.Server.Extensions;

namespace Kavita.Server.OpenTelemetry;

public class KoboMetrics: IKoboMetrics
{
    private const string FormatKey = "format";
    private const string ResultKey = "result";

    private readonly Histogram<double> _buildDuration;
    private readonly Histogram<double> _buildWaitDuration;
    private readonly Counter<long> _downloads;

    public KoboMetrics(IMeterFactory meterFactory)
    {
        var meter = meterFactory.Create(TelemetryExtensions.KavitaMeterName);

        _buildDuration = meter.CreateHistogram(TelemetryExtensions.KavitaMetricsPrefix + "kobo.build.duration", unit: "s",
            description: "Duration of conversion to kepub",
            advice: new InstrumentAdvice<double> { HistogramBucketBoundaries = TelemetryExtensions.DurationBuckets.Medium});
        _buildWaitDuration = meter.CreateHistogram(TelemetryExtensions.KavitaMetricsPrefix + "kobo.build.wait.duration", unit: "s",
            description: "Duration of waiting time before a conversion to kepub starts",
            advice: new InstrumentAdvice<double> { HistogramBucketBoundaries = TelemetryExtensions.DurationBuckets.Medium});
        _downloads = meter.CreateCounter<long>(TelemetryExtensions.KavitaMetricsPrefix + "kobo.downloads");
    }

    public void BuildStarted(MangaFormat? format, TimeSpan waited)
    {
        _buildWaitDuration.Record(waited.TotalSeconds, new KeyValuePair<string, object?>(FormatKey, format));
    }

    public void BuildFinished(MangaFormat? format, TimeSpan ran, Exception? error)
    {
        _buildDuration.Record(ran.TotalSeconds, new KeyValuePair<string, object?>(FormatKey, format),
            TelemetryExtensions.Outcomes.ForException(error));
    }

    public async Task MeasureBuildAsync(MangaFormat? format, Func<Task> build)
    {
        var startedAt = Stopwatch.GetTimestamp();
        Exception? exception = null;
        try
        {
            await build();
        }
        catch (Exception ex)
        {
            exception = ex;
            throw;
        }
        finally
        {
            BuildFinished(format, Stopwatch.GetElapsedTime(startedAt), exception);
        }
    }

    public void FileDownloaded(MangaFormat? format, KoboDownloadResult result)
    {
        _downloads.Add(1, new KeyValuePair<string, object?>(FormatKey, format),
            new KeyValuePair<string, object?>(ResultKey, result));
    }
}
