using System;
using System.Collections.Concurrent;
using System.Diagnostics;
using System.IO.Abstractions;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Kavita.API.OpenTelemetry;
using Kavita.API.Services;
using Kavita.API.Services.Kobo;
using Kavita.Common;
using Kavita.Models.Images;
using Kavita.Models.Kobo;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace Kavita.Services.Kobo;

public class KoboBuildService(IServiceScopeFactory scopeFactory, IHostApplicationLifetime lifetime, IKoboMetrics koboMetrics) : IKoboBuildService
{
    // Each build renders pages on up to 4 threads (EpubBuilderService.MaxParallelRenders), so 2 builds is 8 render threads
    private const int MaxConcurrentBuilds = 2;

    private readonly ConcurrentDictionary<string, Lazy<Task>> _builds = new();
    private readonly SemaphoreSlim _slots = new(MaxConcurrentBuilds, MaxConcurrentBuilds);

    public Task BuildAsync(KoboBuildRequest request, int userId, CancellationToken requestCt)
    {
        // Lazy so GetOrAdd's factory racing on two threads can't start two builds for one path
        var build = _builds.GetOrAdd(request.KepubPath,
            _ => new Lazy<Task>(() => RunBuild(request, userId)));

        return build.Value.WaitAsync(requestCt);
    }

    private async Task RunBuild(KoboBuildRequest request, int userId)
    {
        try
        {
            var ct = lifetime.ApplicationStopping;
            var queuedAt = Stopwatch.GetTimestamp();
            await _slots.WaitAsync(ct);

            try
            {
                koboMetrics.BuildStarted(request.Chapter.Format, Stopwatch.GetElapsedTime(queuedAt));
                await koboMetrics.MeasureBuildAsync(request.Chapter.Format, () => BuildKepub(request, userId, ct));
            }
            finally
            {
                _slots.Release();
            }
        }
        finally
        {
            _builds.TryRemove(request.KepubPath, out _);
        }
    }

    private async Task BuildKepub(KoboBuildRequest request, int userId, CancellationToken ct)
    {
        using var scope = scopeFactory.CreateScope();
        var cacheService = scope.ServiceProvider.GetRequiredService<ICacheService>();
        var localizationService = scope.ServiceProvider.GetRequiredService<ILocalizationService>();
        var epubBuilderService = scope.ServiceProvider.GetRequiredService<IEpubBuilderService>();
        var directoryService = scope.ServiceProvider.GetRequiredService<IDirectoryService>();
        var fileSystem = scope.ServiceProvider.GetRequiredService<IFileSystem>();

        var chapter = request.Chapter;
        if (await cacheService.Ensure(chapter.Id, true, ct) is null)
        {
            throw new KavitaException(await localizationService.TranslateAsync("cache-file-find"));
        }

        // Built under a temp name and moved, so a failed build never leaves a half-written file that the Exists check would serve
        var buildPath = $"{request.BasePath}.{Guid.NewGuid():N}.tmp.epub";
        var options = new BuildEpubOptions(request.Title, cacheService.GetCachedPages(chapter.Id).ToList(), request.Render,
            request.ReadingDirection, chapter, buildPath, request.Spreads);

        try
        {
            await epubBuilderService.BuildEpubAsync(options, userId, ct);
            fileSystem.File.Move(buildPath, request.KepubPath, true);
        }
        catch
        {
            directoryService.DeleteFileQuietly(buildPath);
            throw;
        }
    }
}
