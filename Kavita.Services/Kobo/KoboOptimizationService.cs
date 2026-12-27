using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Abstractions;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Kavita.API.Database;
using Kavita.API.OpenTelemetry;
using Kavita.API.Services;
using Kavita.API.Services.Kobo;
using Kavita.API.Services.Reading;
using Kavita.Common;
using Kavita.Common.Extensions;
using Kavita.Models.DTOs;
using Kavita.Models.Entities.Enums;
using Kavita.Models.Entities.Kobo;
using Kavita.Models.Images;
using Kavita.Models.Kobo;
using Kavita.Services.Images.ImageSteps;
using Microsoft.Extensions.Logging;

namespace Kavita.Services.Kobo;

/// <summary>
/// Handles all things Kobo Optimization (Archive -> Epub Optimization)
/// </summary>
public class KoboOptimizationService(ILocalizationService localizationService,
    IDirectoryService directoryService,
    IKepubifyConverterService kepubifyConverterService,
    IFileSystem fileSystem,
    IEntityNamingService namingService,
    IUnitOfWork unitOfWork,
    IKoboBuildService koboBuildService,
    IReadingProfileService readingProfileService,
    ILogger<KoboOptimizationService> logger,
    IKoboMetrics koboMetrics) : IKoboOptimizationService
{
    // Device Profile, Direction, Steps, Kobo Cover and Cached kepub file all belong here
    // EpubBuilder responsible for turning into an Epub (agnostic to Kobo)


    /// <summary>
    /// Generates a Kobo-compatible file for downloading
    /// </summary>
    public async Task<string> GetKoboDownloadPathAsync(int userId, int chapterId, bool convert, string? koboDeviceId, CancellationToken ct = default)
    {
        var chapter = await unitOfWork.ChapterRepository.GetChapterDtoAsync(chapterId, userId, ct);
        if (chapter?.Files == null || chapter.Files.Count == 0)
        {
            throw new KavitaNotFoundException();
        }

        return chapter.Files.First().Format switch
        {
            MangaFormat.Epub => await GetEpubDownloadPath(chapter, convert, ct),
            MangaFormat.Archive or MangaFormat.Image or MangaFormat.Pdf => await GetImageDownloadPath(userId, chapter, koboDeviceId, ct),
            _ => throw new NotSupportedException()
        };
    }

    private async Task<string> GetEpubDownloadPath(ChapterDto chapter, bool convert, CancellationToken ct)
    {
        if (chapter.Files.Count > 1) throw new NotSupportedException("Kavita doesn't support multi-part epub files");

        var epubPath = chapter.Files.First().FilePath;
        if (!convert)
        {
            koboMetrics.FileDownloaded(chapter.Format, KoboDownloadResult.Original);
            return epubPath;
        }

        // KoboSyncService reads annotations and progress from this kepub, so it must stay on BuildKepubifyPath
        var kepubPath = kepubifyConverterService.BuildKepubifyPath(chapter.Id);
        var cached = fileSystem.File.Exists(kepubPath);
        var path = await ConvertToKepub(epubPath, kepubPath, ct);

        var kepubResult = cached ? KoboDownloadResult.Cached : KoboDownloadResult.Built;
        koboMetrics.FileDownloaded(chapter.Format, path == epubPath ? KoboDownloadResult.Original : kepubResult);
        return path;
    }

    /// <summary>
    /// Collects images from Archive/Image/PDF (pdf -> image) and bundles into a .kepub.epub file with full metadata.
    /// </summary>
    /// <remarks>This does not run Kepubify but always writes as .kepub.epub, which a sideloaded file needs to open in the
    /// right reader. A synced one gets its reader from the declared format instead, see MangaFormat.GetKoboFormat</remarks>
    private async Task<string> GetImageDownloadPath(int userId, ChapterDto chapter, string? koboDeviceId, CancellationToken ct)
    {
        var ids = await unitOfWork.ChapterRepository.GetParentIdsForChapter(chapter.Id, ct);
        if (ids is null) throw new KavitaNotFoundException();

        var (volumeId, seriesId, libraryId) = ids.Value;
        var libraryType = await unitOfWork.ChapterRepository.GetLibraryTypeAsync(chapter.Id, ct);
        var volumeDto = await unitOfWork.VolumeRepository.GetVolumeDtoAsync(volumeId, userId, ct);

        var namingCtx = await LocalizedNamingContext.CreateAsync(namingService, localizationService, userId, libraryType!.Value);
        var title = namingCtx.BuildStandaloneTitle(volumeDto!, chapter);

        var profile = await unitOfWork.KoboDeviceProfileRepository.GetDeviceProfile(userId, koboDeviceId, ct);
        var readingDirection = await GetReadingDirectionFromProfileAsync(profile, libraryId, seriesId, ct);

        var renderSettings = GetRenderer(profile);
        var spreads = new KoboSpreadSettings(profile.ImageSteps.Spreads, profile.Width, profile.Height);
        var cacheKey = BuildCacheKey(chapter, title, readingDirection, namingCtx, renderSettings, spreads);
        var basePath = Path.Join(directoryService.TempDirectory, $"kavita_kobo_u{userId}_c{chapter.Id}_{cacheKey}");
        var kepubPath = $"{basePath}.kepub.epub";

        if (fileSystem.File.Exists(kepubPath))
        {
            koboMetrics.FileDownloaded(chapter.Format, KoboDownloadResult.Cached);
            return kepubPath;
        }

        var request = new KoboBuildRequest(kepubPath, basePath, title, renderSettings, readingDirection, chapter, spreads);
        await koboBuildService.BuildAsync(request, userId, ct);

        koboMetrics.FileDownloaded(chapter.Format, KoboDownloadResult.Built);
        return kepubPath;
    }

    private async Task<ReadingDirection> GetReadingDirectionFromProfileAsync(KoboDeviceProfile profile, int libraryId, int seriesId, CancellationToken ct = default)
    {
        if (profile.ReadingDirectionOverride is { } direction) return direction;

        return (await readingProfileService.GetReadingProfileDtoForSeries(profile.AppUserId, libraryId, seriesId, null, ct: ct)).ReadingDirection;
    }

    internal static ImageRender GetRenderer(KoboDeviceProfile profile)
    {
        List<IImageStep> steps =
        [
            profile.ImageSteps.AllowUpscale
                ? new FitToStep(profile.Width, profile.Height)
                : new FitWithinStep(profile.Width, profile.Height)
        ];
        // NOTE: KCC skips margin cropping for webtoons; a series read with ReaderMode.Webtoon could skip CropMarginsStep
        // here. Left on until users report a problem
        if (profile.ImageSteps.CropMargins != KoboCropMode.Off)
        {
            steps.Add(new CropMarginsStep(profile.ImageSteps.CropMargins == KoboCropMode.MarginsAndPageNumbers));
        }

        if (profile.ImageSteps.Gamma is { } gamma && gamma.IsNot(1f))
        {
            steps.Add(new GammaStep(gamma));
        }

        if (profile.ImageSteps.AutoContrast)
        {
            steps.Add(new AutoContrastStep(profile.ImageSteps.BlackLevel));
        }

        if (profile.IsGreyscale)
        {
            steps.Add(new GreyscaleStep());
        }

        return new ImageRender(EncodeFormat.JPEG, steps, profile.ImageSteps.Quality);
    }

    /// <summary>
    /// Builds a cache key based on everything that may change the underlying compiled file.
    /// </summary>
    private string BuildCacheKey(ChapterDto chapter, string title, ReadingDirection readingDirection,
        LocalizedNamingContext naming, ImageRender render, KoboSpreadSettings spreads)
    {
        IEnumerable<string> parts =
        [
            $"c{chapter.Id}",
            $"v{EpubBuilderService.BuildVersion}",
            chapter.LastModifiedUtc.ToString("O"),
            title,
            readingDirection.ToString(),
            naming.VolumeLabel,
            naming.ChapterLabel,
            naming.IssueLabel,
            naming.BookLabel,
            render.Format.ToString(),
            render.Quality?.ToString() ?? "default",
            spreads.Mode.ToString(),
            ..render.Steps.Select(s => s.ToString() ?? string.Empty)
        ];
        var key = string.Join('|', parts);

        var hash = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(key)))[..16];
        logger.LogDebug("Kobo file {Hash} for chapter {ChapterId} is built from {CacheKey}", hash, chapter.Id, key);

        return hash;
    }

    private async Task<string> ConvertToKepub(string epubPath, string kepubPath, CancellationToken ct)
    {
        var converted = await kepubifyConverterService.ConvertEpubToKepub(epubPath, kepubPath, ct);

        return converted ? kepubPath : epubPath;
    }
}
