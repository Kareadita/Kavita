using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Kavita.API.OpenTelemetry;
using Kavita.Common;
using Kavita.Common.EnvironmentInfo;
using Kavita.Server.OpenTelemetry;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.AspNetCore.Server.Kestrel.Core;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using OpenTelemetry.Exporter;
using OpenTelemetry.Metrics;
using OpenTelemetry.Resources;

namespace Kavita.Server.Extensions;

public static class TelemetryExtensions
{

    public const string KavitaMeterName = "Kavita";
    public const string KavitaMetricsPrefix = "kavita.server.";
    private const string MetricsPortKey = "Metrics:Port";
    private const string OtelMetricExporterHttpClientName = "OtlpMetricExporter";
    private const int HourMs = 60 * 60 * 1000;

    private static readonly string[] BuiltInMeters =
    [
        "Microsoft.AspNetCore.Hosting",
        "Microsoft.AspNetCore.Server.Kestrel",
        "Microsoft.AspNetCore.Diagnostics",
        "Microsoft.AspNetCore.RateLimiting",
        "Microsoft.AspNetCore.Http.Connections",
        "System.Runtime",
        "Microsoft.EntityFrameworkCore",
    ];

    public static IServiceCollection AddKavitaTelemetry(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddMetrics()
            .AddSingleton<IScannerMetrics, ScannerMetrics>()
            .AddSingleton<IBackgroundJobMetrics, BackgroundJobMetrics>()
            .AddSingleton<IKavitaPlusMetrics, KavitaPlusMetrics>()
            .AddSingleton<IFolderWatcherMetrics, FolderWatcherMetrics>()
            .AddSingleton<IKoboMetrics, KoboMetrics>()
            .AddSingleton<IImageMetrics, ImageMetrics>()
            .AddSingleton<IDatabaseMetrics, DatabaseMetrics>();

        services.AddTransient<MetricFileHandler>();
        services.AddHttpClient(OtelMetricExporterHttpClientName)
            .ConfigurePrimaryHttpMessageHandler<MetricFileHandler>()
            .RemoveAllLoggers();

        services.AddOpenTelemetry()
            .ConfigureResource(rsc => rsc.AddService(BuildInfo.AppName,
                serviceVersion: BuildInfo.Version.ToString(), autoGenerateServiceInstanceId: false))
            .WithMetrics(metrics =>
            {
                metrics.AddMeter(KavitaMeterName)
                    .AddMeter(BuiltInMeters)
                    // Do not include server address for connections as it's PII
                    .AddView(instrument => instrument.Meter.Name == "Microsoft.AspNetCore.Server.Kestrel"
                        ? new MetricStreamConfiguration { ExcludedTagKeys = ["server.address"] }
                        : null)
                    .AddOtlpExporter((exporter, reader) =>
                    {
                        exporter.Protocol = OtlpExportProtocol.HttpProtobuf;
                        reader.PeriodicExportingMetricReaderOptions.ExportIntervalMilliseconds = HourMs;
                    });

                if (configuration.MetricsPort() is not null)
                {
                    metrics.AddPrometheusExporter();
                }
            });

        return services;
    }

    public static IApplicationBuilder UseKavitaMetrics(this IApplicationBuilder applicationBuilder, IConfiguration configuration)
    {
        var port = configuration.MetricsPort();
        if (!port.HasValue) return applicationBuilder;

        return applicationBuilder.MapWhen(ctx => ctx.Connection.LocalPort == port.Value, app =>
        {
            app.Use((ctx, next) =>
            {
                ctx.Features.Get<IHttpMetricsTagsFeature>()?.MetricsDisabled = true;
                return next(ctx);
            });
            app.UseOpenTelemetryPrometheusScrapingEndpoint();
            app.Run(ctx =>
            {
                ctx.Response.StatusCode = StatusCodes.Status404NotFound;
                return Task.CompletedTask;
            });
        });
    }

    public static void ConfigureKavitaMetrics(this KestrelServerOptions options, IConfiguration configuration)
    {
        var port = configuration.MetricsPort();
        if (!port.HasValue) return;

        options.ListenAnyOrIpAddresses(port.Value, lo => lo.Protocols = HttpProtocols.Http1AndHttp2);
    }

    private static int? MetricsPort(this IConfiguration configuration)
    {
        var port = configuration.GetValue<int?>(MetricsPortKey);
        if (port is null or < 1 or > 65535 || port == Configuration.Port) return null;

        return port;
    }

    internal static class DurationBuckets
    {
        /// <summary>10 ms to 1 minute</summary>
        public static readonly IReadOnlyList<double> Short =
            [0.01, 0.025, 0.05, 0.1, 0.25, 0.5, 1, 2.5, 5, 10, 30, 60];

        /// <summary>100 ms to 10 minutes</summary>
        public static readonly IReadOnlyList<double> Medium =
            [0.1, 0.25, 0.5, 1, 2.5, 5, 10, 30, 60, 120, 300, 600];

        /// <summary>100 ms to 4 hours</summary>
        public static readonly IReadOnlyList<double> Long =
            [0.1, 0.5, 1, 5, 15, 30, 60, 300, 900, 1800, 3600, 7200, 14400];
    }

    internal static class Outcomes
    {
        public const string Key = "outcome";
        public const string Success = "success";
        public const string Failed = "failed";
        public const string Cancelled = "cancelled";

        public static KeyValuePair<string, object?> ForException(Exception? exception)
        {
            var outcome = exception switch
            {
                null => Success,
                OperationCanceledException or { InnerException: OperationCanceledException } => Cancelled,
                _ => Failed,
            };

            return new KeyValuePair<string, object?>(Key, outcome);
        }

    }
}
