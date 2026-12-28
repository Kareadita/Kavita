using System;
using System.IO;
using System.Linq;
using HtmlAgilityPack;
using Kavita.Database;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Serilog;

namespace Kavita.Server.Telemetry;

public static class ExtendedTelemetryExtensions
{
    private const string Marker = "data-kavita-faro";
    private const string SdkScript =
        $"""<script {Marker} defer src="https://unpkg.com/@grafana/faro-web-sdk@2.18.0/dist/bundle/faro-web-sdk.iife.js" integrity="sha384-6+2sj58G0mZTSj70nxvOayo2YsOPmKZHlQfESDKFhK5PdqX8V3L5PoeqhPpek/+p" crossorigin="anonymous" referrerpolicy="no-referrer"></script>""";


    public static IServiceCollection AddExtendedTelemetry(this IServiceCollection services, IConfiguration configuration)
    {
        Log.Fatal("Extended telemetry is being enabled. This is behind a build flag, you are not running a standard Kavita build!");
        services.Configure<TelemetryOptions>(configuration.GetSection(TelemetryOptions.SectionName));
        services.AddHttpClient(FaroForwarder.HttpClientName).RemoveAllLoggers();
        services.AddSingleton<FaroForwarder>();
        services.AddHostedService(sp => sp.GetRequiredService<FaroForwarder>());

        services.ConfigureDbContext<DataContext>((sp, options) =>
            options.AddInterceptors(ActivatorUtilities.CreateInstance<SlowQueryInterceptor>(sp)));

        return services;
    }
    public static void ReplaceFaroScripts(this IHost host)
    {
        var options = host.Services.GetRequiredService<IOptions<TelemetryOptions>>().Value;
        var logger = host.Services.GetRequiredService<ILogger<Program>>();

        var indexHtmlPath = Path.Combine(Directory.GetCurrentDirectory(), "wwwroot", "index.html");
        if (!File.Exists(indexHtmlPath)) return;

        try
        {
            var htmlDoc = new HtmlDocument();
            htmlDoc.Load(indexHtmlPath);

            var head = htmlDoc.DocumentNode.SelectSingleNode("/html/head");
            if (head is null) return;

            foreach (var script in head.SelectNodes($"./script[@{Marker}]")?.ToList() ?? [])
            {
                script.Remove();
            }

            if (options.Targets.Any(alloy => alloy.FaroUrl is not null))
            {
                var build = typeof(ExtendedTelemetryExtensions).Assembly.ManifestModule.ModuleVersionId.ToString("N");

                head.AppendChild(HtmlNode.CreateNode(SdkScript));
                head.AppendChild(HtmlNode.CreateNode($"""<script {Marker} defer src="api/telemetry/faro.js?v={build}"></script>"""));
            }

            htmlDoc.Save(indexHtmlPath);
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Failed to update the Faro scripts in index.html");
        }
    }
}
