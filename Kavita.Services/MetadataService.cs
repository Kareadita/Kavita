using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO.Abstractions;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Hangfire;
using Kavita.API.Database;
using Kavita.API.Repositories;
using Kavita.API.Services;
using Kavita.API.Services.Helpers;
using Kavita.API.Services.ReadingLists;
using Kavita.API.Services.SignalR;
using Kavita.Common.Extensions;
using Kavita.Common.Helpers;
using Kavita.Database.Extensions;
using Kavita.Models.Constants;
using Kavita.Models.DTOs.KavitaPlus.Metadata;
using Kavita.Models.DTOs.Metadata;
using Kavita.Models.DTOs.Settings;
using Kavita.Models.DTOs.SignalR;
using Kavita.Models.Entities;
using Kavita.Models.Entities.Enums;
using Kavita.Models.Entities.Interfaces;
using Kavita.Models.Images;
using Kavita.Services.Comparators;
using Kavita.Services.Extensions;
using Kavita.Services.Helpers;
using Kavita.Services.Plus;
using Kavita.Services.Scanner;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Kavita.Services;

/// <summary>
/// Handles everything around Cover/ColorScape management
/// </summary>
public class MetadataService(
    IServiceScopeFactory scopeFactory,
    IUnitOfWork unitOfWork,
    ILogger<MetadataService> logger,
    IEventHub eventHub,
    ICacheHelper cacheHelper,
    IReadingItemService readingItemService,
    IDirectoryService directoryService,
    IImageFileService imageFileService,
    IMediaErrorService mediaErrorService)
    : IMetadataService
{
    private readonly List<SignalRMessageDto> _updateEvents = new List<SignalRMessageDto>();

    /// <summary>
    /// Updates the metadata for a Chapter
    /// </summary>
    /// <param name="chapter"></param>
    /// <param name="forceUpdate">Force updating cover image even if underlying file has not been modified or chapter already has a cover image</param>
    /// <param name="forceColorScape">Force colorscape gen</param>
    /// <param name="ct"></param>
    private async Task<bool> UpdateChapterCoverImageAsync(Chapter? chapter, bool forceUpdate, bool forceColorScape, CancellationToken ct)
    {
        if (chapter == null) return false;

        var firstFile = chapter.Files.MinBy(x => x.Chapter);
        if (firstFile == null) return false;

        await UnlockIfFileMissingAsync(chapter, ct);

        var sourceFile = directoryService.FileSystem.FileInfo.New(firstFile.FilePath);
        if (!cacheHelper.ShouldUpdateCoverImage(CoverPath(chapter), HasCoverSourceChanged(chapter, sourceFile), forceUpdate,
                chapter.CoverImageLocked))
        {
            if (NeedsColorSpace(chapter, forceColorScape))
            {
                await imageFileService.RefreshColorsAsync(chapter, commit: false, ct);
                _updateEvents.Add(MessageFactory.CoverUpdateEvent(chapter.Id, MessageFactoryEntityTypes.Chapter));
            }

            return false;
        }


        logger.LogDebug("[MetadataService] Generating cover image for {File}", firstFile.FilePath);

        await WriteChapterCoverAsync(chapter, firstFile, ct);
        if (sourceFile.Exists)
        {
            chapter.CoverFileWriteTimeUtc = sourceFile.LastWriteTimeUtc;
        }

        unitOfWork.ChapterRepository.Update(chapter);

        _updateEvents.Add(MessageFactory.CoverUpdateEvent(chapter.Id, MessageFactoryEntityTypes.Chapter));
        return true;
    }

    /// <remarks>A cover that cannot be read clears the chapter, so the UI shows its placeholder as it always has</remarks>
    private async Task WriteChapterCoverAsync(Chapter chapter, MangaFile file, CancellationToken ct)
    {
        using var cover = readingItemService.OpenCover(file.FilePath, file.Format);
        if (cover == null)
        {
            await imageFileService.ClearCoverAsync(chapter, commit: false, ct);
            return;
        }

        try
        {
            await imageFileService.SetCoverAsync(chapter, cover.Source,
                new CoverWrite(ImageOrigin.Scan, Lock: chapter.CoverImageLocked), commit: false, ct);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogWarning(ex, "[MetadataService] The cover image in {File} could not be read. Defaulting to no cover image", file.FilePath);
            var producer = file.Format switch
            {
                MangaFormat.Archive => MediaErrorProducer.ArchiveService,
                MangaFormat.Epub or MangaFormat.Pdf => MediaErrorProducer.BookService,
                _ => MediaErrorProducer.Scanner,
            };
            await mediaErrorService.ReportMediaIssueAsync(file.FilePath, producer, MediaErrorReason.CoverFailed, ex, ct);
            await imageFileService.ClearCoverAsync(chapter, commit: false, ct);
        }
    }

    private string CoverPath(IHasCoverImageFile entity) =>
        directoryService.FileSystem.Path.Join(directoryService.CoverImageDirectory, entity.CoverImageFile?.FileName);

    /// <summary>
    /// Points the volume or series at its cover source's row, or clears it when the source has no cover
    /// </summary>
    private async Task ShareOrClearAsync(IHasCoverImageFile target, IHasCoverImageFile source, CancellationToken ct)
    {
        if (source.CoverImageFile == null)
        {
            await imageFileService.ClearCoverAsync(target, commit: false, ct);
            return;
        }

        await imageFileService.ShareCoverAsync(target, source, lockBoth: false, commit: false, ct);
    }

    // Kavita+ covers are not backed up and a Kavita+ refresh skips a locked cover, so unlock to allow K+ to set a cover and regen
    private async Task UnlockIfFileMissingAsync(IHasLockableCoverImageFile entity, CancellationToken ct)
    {
        if (!entity.CoverImageLocked || imageFileService.HasCoverFile(entity)) return;

        await imageFileService.UpdateLockAsync(entity, false, commit: false, ct);
    }

    /// <remarks>A null stamp (no cover made since v0.9.2) counts as changed, so each cover is made once more</remarks>
    private static bool HasCoverSourceChanged(Chapter chapter, IFileInfo source)
    {
        if (!source.Exists) return false;
        return chapter.CoverFileWriteTimeUtc == null ||
               !FolderChangeCheck.IsSameWriteTime(chapter.CoverFileWriteTimeUtc.Value, source.LastWriteTimeUtc);
    }

    private static bool NeedsColorSpace(IHasCoverImageFile entity, bool force)
    {
        var row = entity.CoverImageFile;
        if (row == null) return false;
        if (force) return true;

        return string.IsNullOrEmpty(row.PrimaryColor) || string.IsNullOrEmpty(row.SecondaryColor);
    }



    /// <summary>
    /// Updates the cover image for a Volume
    /// </summary>
    /// <param name="volume"></param>
    /// <param name="forceUpdate">Force updating cover image even if underlying file has not been modified or chapter already has a cover image</param>
    /// <param name="forceColorScape">Force updating colorscape</param>
    private async Task<bool> UpdateVolumeCoverImageAsync(Volume? volume, bool forceUpdate, bool forceColorScape, CancellationToken ct)
    {
        if (volume == null) return false;

        volume.Chapters ??= new List<Chapter>();
        await UnlockIfFileMissingAsync(volume, ct);

        var coverChapter = volume.CoverImageLocked ? null : GetVolumeCoverChapter(volume);
        var coverMoved = coverChapter != null && !ReferenceEquals(coverChapter.CoverImageFile, volume.CoverImageFile);

        if (!cacheHelper.ShouldUpdateCoverImage(CoverPath(volume), false, forceUpdate || coverMoved))
        {
            if (NeedsColorSpace(volume, forceColorScape))
            {
                await imageFileService.RefreshColorsAsync(volume, commit: false, ct);
                _updateEvents.Add(MessageFactory.CoverUpdateEvent(volume.Id, MessageFactoryEntityTypes.Volume));
            }
            return false;
        }

        if (volume.CoverImageLocked)
        {
            await imageFileService.RefreshColorsAsync(volume, commit: false, ct);
        }
        else
        {
            if (coverChapter == null) return false;
            await ShareOrClearAsync(volume, coverChapter, ct);
        }

        _updateEvents.Add(MessageFactory.CoverUpdateEvent(volume.Id, MessageFactoryEntityTypes.Volume));

        return true;
    }

    private static Chapter? GetVolumeCoverChapter(Volume volume) =>
        volume.Chapters.FirstOrDefault(x => x.MinNumber.Is(1f))
        ?? volume.Chapters.MinBy(x => x.SortOrder, ChapterSortComparerDefaultFirst.Default);

    /// <summary>
    /// Updates cover image for Series
    /// </summary>
    /// <param name="series"></param>
    /// <param name="forceUpdate">Force updating cover image even if underlying file has not been modified or chapter already has a cover image</param>
    /// <param name="forceColorScape"></param>
    private async Task UpdateSeriesCoverImageAsync(Series? series, bool forceUpdate, bool forceColorScape, CancellationToken ct)
    {
        if (series == null) return;

        series.Volumes ??= [];
        await UnlockIfFileMissingAsync(series, ct);

        var coverSource = series.GetCoverSource();
        var coverMoved = !series.CoverImageLocked && !ReferenceEquals(coverSource?.CoverImageFile, series.CoverImageFile);

        if (!cacheHelper.ShouldUpdateCoverImage(CoverPath(series), false, forceUpdate || coverMoved, series.CoverImageLocked))
        {
            // Check if we don't have a primary/seconary color
            if (NeedsColorSpace(series, forceColorScape))
            {
                await imageFileService.RefreshColorsAsync(series, commit: false, ct);
                _updateEvents.Add(MessageFactory.CoverUpdateEvent(series.Id, MessageFactoryEntityTypes.Series));
            }

            return;
        }

        if (coverSource == null)
        {
            logger.LogDebug("[SeriesCoverImageBug] Setting Series Cover Image to null: {SeriesId}", series.Id);
            await imageFileService.ClearCoverAsync(series, commit: false, ct);
        }
        else
        {
            await ShareOrClearAsync(series, coverSource, ct);
        }

        _updateEvents.Add(MessageFactory.CoverUpdateEvent(series.Id, MessageFactoryEntityTypes.Series));
    }


    /// <param name="titleSeriesName">Only for a job that refreshes this one series. A library job keeps the library in the row title</param>
    private async Task ProcessSeriesCoverGen(Series series, bool forceUpdate, bool forceColorScape, string? titleSeriesName, CancellationToken ct)
    {
        logger.LogDebug("[MetadataService] Processing cover image generation for series: {SeriesName}", series.OriginalName);
        try
        {
            var totalVolumes = series.Volumes.Count;
            var volumeIndex = 0;
            // Any, not the first in list order: the list is not sorted the way cover selection is
            var anyVolumeUpdated = false;
            foreach (var volume in series.Volumes)
            {
                var anyChapterUpdated = false;
                foreach (var chapter in volume.Chapters)
                {
                    anyChapterUpdated |= await UpdateChapterCoverImageAsync(chapter, forceUpdate, forceColorScape, ct);
                }

                anyVolumeUpdated |= await UpdateVolumeCoverImageAsync(volume, anyChapterUpdated || forceUpdate, forceColorScape, ct);

                await eventHub.SendMessageAsync(MessageFactory.NotificationProgress,
                    MessageFactory.CoverUpdateProgressEvent(series.LibraryId, volumeIndex / (float) totalVolumes, ProgressEventType.Started, series.Name, titleSeriesName), ct: ct);

                volumeIndex++;
            }

            await UpdateSeriesCoverImageAsync(series, anyVolumeUpdated || forceUpdate, forceColorScape, ct);
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "[MetadataService] There was an exception during cover generation for {SeriesName} ", series.Name);
        }
    }


    /// <summary>
    /// Refreshes Cover Images for a whole library
    /// </summary>
    /// <remarks>This can be heavy on memory first run</remarks>
    /// <param name="libraryId"></param>
    /// <param name="forceUpdate">Force updating cover image even if underlying file has not been modified or chapter already has a cover image</param>
    /// <param name="forceColorScape">Force updating colorscape</param>
    /// <param name="ct"></param>
    [DisableConcurrentExecution(timeoutInSeconds: 60 * 60 * 60)]
    [AutomaticRetry(Attempts = 3, OnAttemptsExceeded = AttemptsExceededAction.Delete)]
    public async Task GenerateCoversForLibrary(int libraryId, bool forceUpdate = false, bool forceColorScape = false,
        CancellationToken ct = default)
    {
        var library = await unitOfWork.LibraryRepository.GetLibraryForIdAsync(libraryId, ct: ct);
        if (library == null) return;
        logger.LogInformation("[MetadataService] Beginning cover generation refresh of {LibraryName}", library.Name);

        _updateEvents.Clear();

        var chunkInfo = await unitOfWork.SeriesRepository.GetChunkInfoAsync(library.Id, ct);
        var stopwatch = Stopwatch.StartNew();
        var totalTime = 0L;
        logger.LogInformation("[MetadataService] Refreshing Library {LibraryName} for cover generation. Total Items: {TotalSize}. Total Chunks: {TotalChunks} with {ChunkSize} size", library.Name, chunkInfo.TotalSize, chunkInfo.TotalChunks, chunkInfo.ChunkSize);

        await eventHub.SendMessageAsync(MessageFactory.NotificationProgress,
            MessageFactory.CoverUpdateProgressEvent(library.Id, 0F, ProgressEventType.Started, $"Starting {library.Name}"), ct: ct);

        for (var chunk = 1; chunk <= chunkInfo.TotalChunks; chunk++)
        {
            if (chunkInfo.TotalChunks == 0) continue;
            totalTime += stopwatch.ElapsedMilliseconds;
            stopwatch.Restart();

            logger.LogDebug("[MetadataService] Processing chunk {ChunkNumber} / {TotalChunks} with size {ChunkSize}. Series ({SeriesStart} - {SeriesEnd})",
                chunk, chunkInfo.TotalChunks, chunkInfo.ChunkSize, chunk * chunkInfo.ChunkSize, (chunk + 1) * chunkInfo.ChunkSize);

            var nonLibrarySeries = await unitOfWork.SeriesRepository.GetFullSeriesForLibraryIdAsync(library.Id,
                new UserParams()
                {
                    PageNumber = chunk,
                    PageSize = chunkInfo.ChunkSize
                }, ct);
            logger.LogDebug("[MetadataService] Fetched {SeriesCount} series for refresh", nonLibrarySeries.Count);

            var seriesIndex = 0;
            foreach (var series in nonLibrarySeries)
            {
                var index = chunk * seriesIndex;
                var progress =  Math.Max(0F, Math.Min(1F, index * 1F / chunkInfo.TotalSize));

                await eventHub.SendMessageAsync(MessageFactory.NotificationProgress,
                    MessageFactory.CoverUpdateProgressEvent(library.Id, progress, ProgressEventType.Updated, series.Name), ct: ct);

                try
                {
                    await ProcessSeriesCoverGen(series, forceUpdate, forceColorScape, null, ct);
                }
                catch (Exception ex)
                {
                    logger.LogError(ex, "[MetadataService] There was an exception during cover generation refresh for {SeriesName}", series.Name);
                }
                seriesIndex++;
            }

            await unitOfWork.CommitAsync(ct);
            imageFileService.DeleteReplacedFiles();

            await FlushEvents();

            logger.LogInformation(
                "[MetadataService] Processed {SeriesStart} - {SeriesEnd} out of {TotalSeries} series in {ElapsedScanTime} milliseconds for {LibraryName}",
                chunk * chunkInfo.ChunkSize, (chunk * chunkInfo.ChunkSize) + nonLibrarySeries.Count, chunkInfo.TotalSize, stopwatch.ElapsedMilliseconds, library.Name);
        }

        await eventHub.SendMessageAsync(MessageFactory.NotificationProgress,
            MessageFactory.CoverUpdateProgressEvent(library.Id, 1F, ProgressEventType.Ended, $"Complete"), ct: ct);

        logger.LogInformation("[MetadataService] Updated covers for {SeriesNumber} series in library {LibraryName} in {ElapsedMilliseconds} milliseconds total", chunkInfo.TotalSize, library.Name, totalTime);
    }


    public async Task RemoveAbandonedMetadataKeys(CancellationToken ct = default)
    {
        var sw = Stopwatch.StartNew();
        var tags = await unitOfWork.TagRepository.RemoveAllTagNoLongerAssociated(ct);
        var people = await unitOfWork.PersonRepository.RemoveAllPeopleNoLongerAssociated(ct);
        var genres = await unitOfWork.GenreRepository.RemoveAllGenreNoLongerAssociated(ct: ct);
        var collections = await unitOfWork.CollectionTagRepository.RemoveCollectionsWithoutSeries(ct);
        var progress = await unitOfWork.AppUserProgressRepository.CleanupAbandonedChapters(ct);

        logger.LogDebug("[MetadataService] Removed abandoned rows in {ElapsedMs} ms: {Tags} tags, {People} people, {Genres} genres, {Collections} collections, {Progress} progress",
            sw.ElapsedMilliseconds, tags, people, genres, collections, progress);
    }

    [Queue(TaskSchedulerConstants.ScanQueue)]
    [DisableConcurrentExecution(timeoutInSeconds: 60 * 60 * 60)]
    public async Task RunMetadataMappings(RunMetadataMappingsRequestDto requestDto, CancellationToken cancellationToken = default)
    {
        var settings = await unitOfWork.SettingsRepository.GetMetadataSettingDto(cancellationToken);

        if (!settings.EnableExtendedMetadataProcessing)
        {
            logger.LogWarning("Ignoring re-run mappings request as extended metadata processing is not enabled");
            return;
        }

        var seriesIds = await GetSeriesIdsAsync(requestDto);

        // separate batch size for loading full series info
        const int batchSize = 25;

        var count = seriesIds.Count;
        var totalBatches = (count + batchSize - 1) / batchSize;
        float currentBatch = 0;

        await eventHub.SendMessageAsync(MessageFactory.NotificationProgress, MessageFactory.ReRunMappingsProgressEvent(
            ProgressEventType.Started, 0), ct: cancellationToken);

        try
        {
            foreach (var idBatch in seriesIds.Chunk(batchSize))
            {
                currentBatch++;

                using var scope = scopeFactory.CreateScope();
                var scopedUnitOfWork = scope.ServiceProvider.GetRequiredService<IUnitOfWork>();
                var scopedReadingListService = scope.ServiceProvider.GetRequiredService<IReadingListService>();

                var seriesBatch = await scopedUnitOfWork.DataContext.Series
                    .Where(s => idBatch.Contains(s.Id))
                    .AsSplitQuery()
                    .Include(s => s.Metadata).ThenInclude(m => m.Tags)
                    .Include(s => s.Metadata).ThenInclude(m => m.Genres)
                    .Include(s => s.Volumes).ThenInclude(v => v.Chapters).ThenInclude(c => c.Tags)
                    .Include(s => s.Volumes).ThenInclude(v => v.Chapters).ThenInclude(c => c.Genres)
                    .ToListAsync(cancellationToken);

                foreach (var series in seriesBatch)
                {
                    try
                    {
                        await ReRunMappingsForSeries(scopedUnitOfWork, scopedReadingListService, series, settings);
                    }
                    catch (Exception ex)
                    {
                        logger.LogError(ex, "Failed to re-run mappings for series {SeriesName} ({SeriesId})",
                            series.Name, series.Id);
                    }
                }

                try
                {
                    await scopedUnitOfWork.CommitAsync(cancellationToken);
                }
                catch (Exception ex)
                {
                    logger.LogError(ex, "Failed to save changed to the database. Aborting metadata processing");
                    break;
                }

                await eventHub.SendMessageAsync(MessageFactory.NotificationProgress,
                    MessageFactory.ReRunMappingsProgressEvent(ProgressEventType.Updated, currentBatch / totalBatches),
                    ct: cancellationToken);

                logger.LogDebug("Completed processing on {ProcessedCount}/{TotalCount} series",
                    (currentBatch - 1) * batchSize + idBatch.Length, count);
            }
        }
        finally
        {
            await eventHub.SendMessageAsync(MessageFactory.NotificationProgress,
                MessageFactory.ReRunMappingsProgressEvent(ProgressEventType.Ended, 1), ct: cancellationToken);
        }
    }

    private async Task<List<int>> GetSeriesIdsAsync(RunMetadataMappingsRequestDto requestDto)
    {
        // Max size of IN arrays in sqlite
        const int batchSize = 50;

        var baseQuery = unitOfWork.DataContext.Series.AsQueryable();

        if (requestDto.ExcludedLibraries.Count > 0)
        {
            foreach (var chunk in requestDto.ExcludedLibraries.Chunk(batchSize))
                baseQuery = baseQuery.Where(s => !chunk.Contains(s.LibraryId));
        }

        if (!requestDto.AllLibraries && requestDto.IncludedLibraries.Count > batchSize)
        {
            var result = new HashSet<int>();
            foreach (var chunk in requestDto.IncludedLibraries.Chunk(batchSize))
            {
                var ids = await baseQuery
                    .Where(s => chunk.Contains(s.LibraryId))
                    .Select(s => s.Id)
                    .ToListAsync();
                result.UnionWith(ids);
            }
            return result.ToList();
        }

        return await baseQuery
            .WhereIf(!requestDto.AllLibraries, s => requestDto.IncludedLibraries.Contains(s.LibraryId))
            .AsSplitQuery()
            .Select(s => s.Id)
            .ToListAsync();
    }

    private async Task ReRunMappingsForSeries(IUnitOfWork scopedUnitOfWork, IReadingListService scopedReadingListService,
        Series series, MetadataSettingsDto settings)
    {
        var ageRatingBefore = series.Metadata.AgeRating;

        #region Chapters

        foreach (var chapter in series.Volumes.SelectMany(v => v.Chapters))
        {
            if (chapter == null) continue;

            ExternalMetadataService.GenerateExternalGenreAndTagsList(
                chapter.Genres.Select(g => g.Title).ToList(),
                chapter.Tags.Select(g => g.Title).ToList(),
                settings, out var newTags, out var newGenres);

            try
            {
                await TagHelper.UpdateEntityTags(chapter.Genres, newGenres, scopedUnitOfWork.DataContext.Genre, scopedUnitOfWork);
                await TagHelper.UpdateEntityTags(chapter.Tags, newTags, scopedUnitOfWork.DataContext.Tag, scopedUnitOfWork);
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "Failed to update genres or tags for series {SeriesId} chapter {ChapterId}, skipping", series.Id, chapter.Id);
                continue;
            }

            var allTagsAndGenres = chapter.Genres
                .Select(g => g.Title)
                .Concat(chapter.Tags.Select(t => t.Title));

            chapter.AgeRating = ExternalMetadataService.DetermineAgeRating(allTagsAndGenres, settings.AgeRatingMappings);
        }

        #endregion

        #region Series Metadata

        // We have to use existing series genres & tags incase they're from K+ and never existed on chapters
        var allGenres = series.Metadata.Genres
            .Concat(series.Volumes
                .SelectMany(v => v.Chapters)
                .SelectMany(c => c.Genres))
            .Select(g => g.Title)
            .ToList();
        var allTags = series.Metadata.Tags
            .Concat(series.Volumes
                .SelectMany(v => v.Chapters)
                .SelectMany(c => c.Tags))
            .Select(g => g.Title)
            .ToList();

        ExternalMetadataService.GenerateExternalGenreAndTagsList(
            allGenres,
            allTags,
            settings, out var newSeriesTags, out var newSeriesGenres);

        try
        {
            await TagHelper.UpdateEntityTags(series.Metadata.Genres, newSeriesGenres, scopedUnitOfWork.DataContext.Genre, scopedUnitOfWork);
            await TagHelper.UpdateEntityTags(series.Metadata.Tags, newSeriesTags, scopedUnitOfWork.DataContext.Tag, scopedUnitOfWork);
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Failed to update genres or tags for series {SeriesId}, skipping", series.Id);
        }

        var allSeriesTagsAndGenres = series.Metadata.Genres
            .Select(g => g.Title)
            .Concat(series.Metadata.Tags.Select(t => t.Title));

        series.Metadata.AgeRating = ExternalMetadataService.DetermineAgeRating(allSeriesTagsAndGenres, settings.AgeRatingMappings);

        var mappedRating = series.Metadata.AgeRating;
        var raisedBy = SeriesHelper.RaiseAgeRatingToChapters(series);
        if (raisedBy != null)
        {
            logger.LogInformation("Raised the age rating of {SeriesName} from {From} to {To} to match chapter {Chapter}",
                series.Name, mappedRating, series.Metadata.AgeRating, raisedBy.Range);
        }

        if (series.Metadata.AgeRating != ageRatingBefore)
        {
            await scopedReadingListService.UpdateReadingListAgeRatingForSeries(series.Id, series.Metadata.AgeRating);
        }

        #endregion

        logger.LogTrace("Completed re-running mappings for series {SeriesName} ({SeriesId})", series.Name, series.Id);
    }

    /// <summary>
    /// Refreshes Metadata for a Series. Will always force updates.
    /// </summary>
    /// <param name="serverSetting"></param>
    /// <param name="libraryId"></param>
    /// <param name="seriesId"></param>
    /// <param name="forceUpdate">Overrides any cache logic and forces execution</param>
    /// <param name="forceColorScape">Will ensure that the colorscape is regenerated</param>
    /// <param name="ct"></param>
    public async Task GenerateCoversForSeries(ServerSettingDto serverSetting, int libraryId, int seriesId,
        bool forceUpdate = true, bool forceColorScape = true, CancellationToken ct = default)
    {
        var series = await unitOfWork.SeriesRepository.GetFullSeriesForSeriesIdAsync(seriesId, ct);
        if (series == null)
        {
            logger.LogError("[MetadataService] Series {SeriesId} was not found on Library {LibraryId}", seriesId, libraryId);
            return;
        }

        await GenerateCoversForSeries(series, forceUpdate, forceColorScape, ct);
    }

    /// <summary>
    /// Generate Cover for a Series. This is used by Scan Loop and should not be invoked directly via User Interaction.
    /// </summary>
    /// <param name="series">A full Series, with metadata, chapters, etc</param>
    /// <param name="forceUpdate"></param>
    /// <param name="forceColorScape">Forces just colorscape generation</param>
    /// <param name="ct"></param>
    public async Task GenerateCoversForSeries(Series series, bool forceUpdate = false, bool forceColorScape = true,
        CancellationToken ct = default)
    {
        var sw = Stopwatch.StartNew();
        await eventHub.SendMessageAsync(MessageFactory.NotificationProgress,
            MessageFactory.CoverUpdateProgressEvent(series.LibraryId, 0F, ProgressEventType.Started, series.Name, series.Name), ct: ct);

        await ProcessSeriesCoverGen(series, forceUpdate, forceColorScape, series.Name, ct);


        if (unitOfWork.HasChanges())
        {
            await unitOfWork.CommitAsync(ct);
            logger.LogInformation("[MetadataService] Updated covers for {SeriesName} in {ElapsedMilliseconds} milliseconds", series.Name, sw.ElapsedMilliseconds);
        }

        imageFileService.DeleteReplacedFiles();

        await eventHub.SendMessageAsync(MessageFactory.NotificationProgress,
            MessageFactory.CoverUpdateProgressEvent(series.LibraryId, 1F, ProgressEventType.Ended, series.Name, series.Name), ct: ct);

        await eventHub.SendMessageAsync(MessageFactory.CoverUpdate, MessageFactory.CoverUpdateEvent(series.Id, MessageFactoryEntityTypes.Series), false, ct);
        await FlushEvents();
    }

    private async Task FlushEvents()
    {
        // Send all events out now that entities are saved
        logger.LogDebug("Dispatching {Count} update events", _updateEvents.Count);
        foreach (var updateEvent in _updateEvents)
        {
            await eventHub.SendMessageAsync(MessageFactory.CoverUpdate, updateEvent, false);
        }
        _updateEvents.Clear();
    }
}
