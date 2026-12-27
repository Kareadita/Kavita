using System.IO.Compression;
using System.Threading;
using System.Threading.Tasks;
using Kavita.API.Services;
using OpenTelemetry.Metrics;

namespace Kavita.Server.OpenTelemetry;

public class ExportMetricService(MeterProvider meterProvider, IDirectoryService directoryService): IExportMetricService
{
    private const int FlushTimeoutMs = 10_000;

    public async Task WriteMetricsAsync(ZipArchive zip, CancellationToken ct = default)
    {
        meterProvider.ForceFlush(FlushTimeoutMs);
        foreach (var file in directoryService.GetFiles(directoryService.MetricDirectory, @"^metrics-.*\.pb$"))
        {
            var entry = zip.CreateEntry($"metrics/{directoryService.FileSystem.Path.GetFileName(file)}", CompressionLevel.Optimal);

            await using var source = directoryService.FileSystem.File.OpenRead(file);
            await using var target = await entry.OpenAsync(ct);
            await source.CopyToAsync(target, ct);
        }
    }
}
