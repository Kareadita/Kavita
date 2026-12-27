using System;
using System.Collections.Generic;
using System.Diagnostics.Metrics;
using Kavita.API.OpenTelemetry;
using Kavita.Models.Entities.Enums;
using Kavita.Models.Images;
using Kavita.Server.Extensions;

namespace Kavita.Server.OpenTelemetry;

public class ImageMetrics: IImageMetrics
{
    private const string OperationKey = "operation";
    private const string KindKey = "kind";
    private const string FormatKey = "format";

    private readonly Histogram<double> _duration;

    public ImageMetrics(IMeterFactory meterFactory)
    {
        var meter = meterFactory.Create(TelemetryExtensions.KavitaMeterName);

        _duration = meter.CreateHistogram(TelemetryExtensions.KavitaMetricsPrefix + "image.duration", unit: "s",
            description: "Duration of an image operation, by kind and format",
            advice: new InstrumentAdvice<double> { HistogramBucketBoundaries = TelemetryExtensions.DurationBuckets.Short });
    }

    public void ImageFinished(ImageOperation operation, ImageKind? kind, EncodeFormat? format, TimeSpan ran, Exception? error)
    {
        _duration.Record(ran.TotalSeconds, new KeyValuePair<string, object?>(OperationKey, operation),
            new KeyValuePair<string, object?>(KindKey, kind),
            new KeyValuePair<string, object?>(FormatKey, format),
            TelemetryExtensions.Outcomes.ForException(error));
    }
}
