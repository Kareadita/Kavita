using System;
using System.Collections.Generic;
using System.Diagnostics.Metrics;
using Kavita.API.OpenTelemetry;
using Kavita.Models.Entities.Enums;
using Kavita.Server.Extensions;

namespace Kavita.Server.OpenTelemetry;

public class ScannerMetrics: IScannerMetrics
{
    private const string StepKey = "step";
    private const string LibraryTypeKey = "library.type";
    private const string NewKey = "new";
    private const string OperationKey = "operation";
    private const string FormatKey = "format";
    private const string LibraryScanKey = "library.scan";

    private readonly Histogram<double> _scanStepDuration;
    private readonly Histogram<double> _seriesProcessDuration;
    private readonly Histogram<double> _fileProcessDuration;

    public ScannerMetrics(IMeterFactory meterFactory)
    {
        var meter = meterFactory.Create(TelemetryExtensions.KavitaMeterName);

        _scanStepDuration = meter.CreateHistogram(TelemetryExtensions.KavitaMetricsPrefix + "scan.step.duration", unit: "s",
            description: "Total duration per scan step",
            advice: new InstrumentAdvice<double> { HistogramBucketBoundaries = TelemetryExtensions.DurationBuckets.Medium });
        _seriesProcessDuration = meter.CreateHistogram(TelemetryExtensions.KavitaMetricsPrefix + "scan.series.duration", unit: "s",
            description: "Total duration for processing a series",
            advice: new InstrumentAdvice<double> { HistogramBucketBoundaries = TelemetryExtensions.DurationBuckets.Medium });
        _fileProcessDuration = meter.CreateHistogram(TelemetryExtensions.KavitaMetricsPrefix + "file.duration", unit: "s",
            description: "Total duration for processing a file",
            advice: new InstrumentAdvice<double> { HistogramBucketBoundaries = TelemetryExtensions.DurationBuckets.Short });
    }

    public void StepFinished(ScanStep step, TimeSpan ran, bool libraryScan)
    {
        _scanStepDuration.Record(ran.TotalSeconds, new KeyValuePair<string, object?>(StepKey, step),
            new KeyValuePair<string, object?>(LibraryScanKey, libraryScan));
    }

    public void SeriesFinished(LibraryType libraryType, bool isNew, TimeSpan ran, bool failed)
    {
        _seriesProcessDuration.Record(ran.TotalSeconds, new KeyValuePair<string, object?>(LibraryTypeKey, libraryType),
            new KeyValuePair<string, object?>(NewKey, isNew),
            Outcome(failed));
    }

    public void FileFinished(FileOperation operation, MangaFormat? format, TimeSpan ran, bool failed)
    {
        _fileProcessDuration.Record(ran.TotalSeconds, new KeyValuePair<string, object?>(OperationKey, operation),
            new KeyValuePair<string, object?>(FormatKey, format),
            Outcome(failed));
    }

    private static KeyValuePair<string, object?> Outcome(bool failed) =>
        new(TelemetryExtensions.Outcomes.Key, failed ? TelemetryExtensions.Outcomes.Failed : TelemetryExtensions.Outcomes.Success);
}
