using System;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using Kavita.API.Services;
using Microsoft.Extensions.Logging;

namespace Kavita.Server.OpenTelemetry;

public class MetricFileHandler(ILogger<MetricFileHandler> logger, IDirectoryService directoryService): HttpMessageHandler
{
    protected override HttpResponseMessage Send(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        if (request.Content is null) return new HttpResponseMessage(HttpStatusCode.OK);

        var path = Path.Join(directoryService.MetricDirectory, $"metrics-{DateTime.UtcNow:yyyyMMdd-HHmmss-fff}.pb");
        var tmpPath = path + ".tmp";
        try
        {
            using (var file = directoryService.FileSystem.File.Create(tmpPath))
            {
                request.Content.CopyTo(file, null, cancellationToken);
            }

            directoryService.FileSystem.File.Move(tmpPath, path);

            var cutOff = DateTime.UtcNow.AddDays(-1);
            directoryService.DeleteFiles(directoryService
                .GetFiles(directoryService.MetricDirectory, "metrics-*")
                .Where(f => directoryService.FileSystem.File.GetCreationTimeUtc(f) < cutOff));
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Failed to write or cleanup metrics");
        }
        finally
        {
            if (directoryService.FileSystem.File.Exists(tmpPath))
            {
                directoryService.FileSystem.File.Delete(tmpPath);
            }
        }

        return new HttpResponseMessage(HttpStatusCode.OK);
    }

    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        return Task.FromResult(Send(request, cancellationToken));
    }
}
