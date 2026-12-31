using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Abstractions;
using System.Linq;
using System.Net.Http;
using System.Net.Http.Json;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;
using AutoMapper;
using AutoMapper.QueryableExtensions;
using HtmlAgilityPack;
using Kavita.API.Database;
using Kavita.API.Repositories;
using Kavita.API.Services;
using Kavita.API.Services.Kobo;
using Kavita.API.Services.Reading;
using Kavita.API.Store;
using Kavita.Common;
using Kavita.Common.Extensions;
using Kavita.Common.Helpers;
using Kavita.Database.Extensions;
using Kavita.Models.Constants;
using Kavita.Models.DTOs;
using Kavita.Models.DTOs.Kobo;
using Kavita.Models.DTOs.Progress;
using Kavita.Models.DTOs.Reader;
using Kavita.Models.Entities;
using Kavita.Models.Entities.Enums;
using Kavita.Models.Entities.Kobo;
using Kavita.Models.Entities.Progress;
using Kavita.Models.Entities.User;
using Kavita.Models.Extensions;
using Kavita.Models.Images;
using Kavita.Services.Extensions;
using Kavita.Services.Helpers;
using Kavita.Services.Helpers.Kobo;
using Kavita.Services.Images.ImageSteps;
using Kavita.Services.Scanner;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Net.Http.Headers;
using VersOne.Epub;

namespace Kavita.Services.Kobo;

internal sealed record KoboChapterSyncData
{
    public required Chapter Chapter { get; init; }
    public AppUserProgress? ReadingProgress { get; init; }
}

internal sealed record SyncAccumulationResult(List<KoboSyncItem> Results, bool Exhausted);

public class KoboSyncService(
    ILogger<KoboSyncService> logger,
    IUnitOfWork unitOfWork,
    IMapper mapper,
    IReaderService readerService,
    IBookService bookService,
    IReadingSessionService readingSessionService,
    IUserContext userContext,
    IHttpContextAccessor httpContextAccessor,
    IHttpClientFactory httpClientFactory,
    IKepubifyConverterService kepubifyConverterService,
    IFileSystem fileSystem,
    ILocalizationService localizationService,
    IDirectoryService directoryService,
    IImagePipeline imagePipeline,
    IEntityNamingService entityNamingService
    ): IKoboSyncService
{
    public const string OnDeckId = "col:on-deck";
    private static readonly TimeSpan ProgressConversionWait = TimeSpan.FromSeconds(30);

    #region Sync

    public async Task<(List<KoboSyncItem>, bool)> GetChangesSinceAsync(int userId, AppUserKoboSyncPreferences syncPreferences, KoboSyncPoint syncPoint, CancellationToken cancellationToken)
    {
        logger.LogTrace("GetChangesSinceAsync: sync point {SyncPointId}, chapter index {ChapterIndex}, progress index {ProgressIndex}",
            syncPoint.Id, syncPoint.ChapterIndex, syncPoint.ProgressSyncedUntilIndex);

        var syncResults = new List<KoboSyncItem>();
        var remaining = syncPreferences.SyncItemLimit;
        var syncStartUtc = DateTime.UtcNow;

        var ageRestriction = await unitOfWork.DataContext.AppUser.GetUserAgeRestriction(userId, cancellationToken);

        var (chapterChanges, chaptersExhausted) = await AccumulateChapterChanges(userId, syncPreferences, syncPoint, remaining, ageRestriction, cancellationToken);
        remaining -= chapterChanges.Count;
        if (chaptersExhausted)
        {
            syncPoint.ChapterIndex = 0;
            syncPoint.ChapterSyncTime = syncStartUtc;
        }

        var (progressChanges, progressExhausted) = await AccumulateProgressChanges(userId, syncPreferences, syncPoint, remaining, ageRestriction, cancellationToken);
        remaining -= progressChanges.Count;
        if (progressExhausted)
        {
            syncPoint.ProgressSyncedUntilIndex = 0;
            syncPoint.ProgressSyncTime = syncStartUtc;
        }

        var (collectionChanges, collectionsExhausted) = await AccumulateCollectionsChanges(userId, syncPreferences, syncPoint, remaining, ageRestriction, cancellationToken);
        remaining -= collectionChanges.Count;
        if (collectionsExhausted)
        {
            syncPoint.CollectionsSyncedUntilIndex = 0;
            syncPoint.CollectionsSyncTime = syncStartUtc;
        }

        var (readingListsChanges, readingListsExhausted) = await AccumulateReadingListChanges(userId, syncPreferences, syncPoint, remaining, ageRestriction, cancellationToken);
        remaining -= readingListsChanges.Count;
        if (readingListsExhausted)
        {
            syncPoint.ReadingListsSyncedUntilIndex = 0;
            syncPoint.ReadingListsSyncTime = syncStartUtc;
        }

        var (onDeckTagChanges, onDeckTagExhausted) = await AccumulateOnDeckCollectionChanges(userId, syncPreferences, syncPoint, remaining, ageRestriction, cancellationToken);

        syncResults.AddRange(chapterChanges);
        syncResults.AddRange(progressChanges);
        syncResults.AddRange(collectionChanges);
        syncResults.AddRange(readingListsChanges);
        syncResults.AddRange(onDeckTagChanges);

        var localChangesExhausted = chaptersExhausted && progressExhausted && collectionsExhausted && readingListsExhausted && onDeckTagExhausted;

        if (unitOfWork.HasChanges())
        {
            await unitOfWork.CommitAsync(cancellationToken);
        }

        logger.LogDebug("GetChangesSinceAsync: Accumulated {TotalChanges} changes ({ChapterChanges} chapter, {ProgressChanges} progress, {CollectionChanges} collection, {ReadingListChanges} reading list)",
            syncResults.Count, chapterChanges.Count, progressChanges.Count, collectionChanges.Count, readingListsChanges.Count);

        return (syncResults, localChangesExhausted);
    }

    private async Task<SyncAccumulationResult> AccumulateChapterChanges(
        int userId,
        AppUserKoboSyncPreferences syncPreferences,
        KoboSyncPoint syncPoint,
        int limit,
        AgeRestriction ageRestriction,
        CancellationToken cancellationToken)
    {
        if (limit <= 0) return new SyncAccumulationResult([], false);

        var alreadySeenChapters = syncPoint.ChapterIds.ToHashSet();

        var eligibleChapters = await KoboEligibleChapters(userId, ageRestriction, syncPreferences, syncPoint)
            .Select(c => new { c.Id, c.LastModifiedUtc, c.Volume.SeriesId })
            .ToListAsync(cancellationToken);
        var eligible = eligibleChapters.ToDictionary(c => c.Id, c => c.LastModifiedUtc);

        var changes = new List<KoboSyncItem>();

        var deletedIds = alreadySeenChapters.Except(eligible.Keys).ToList();
        var deletedBatch = deletedIds.Take(limit).ToList();

        changes.AddRange(deletedBatch.Select(BuildDeletedItem));
        deletedBatch.ForEach(id =>
        {
            syncPoint.ChapterIds.Remove(id);
            syncPoint.ChapterPositions.Remove(id);
        });

        var changedChapters = eligibleChapters
            .Where(c => !alreadySeenChapters.Contains(c.Id) || c.LastModifiedUtc > syncPoint.ChapterSyncTime)
            .ToList();
        var changedIds = changedChapters.Select(c => c.Id).ToList();
        var changedSeriesIds = changedChapters.Select(c => c.SeriesId).Distinct().ToList();

        // Series re-order needs to update all chapters position
        var positionChangedIds = await GetPositionChangedChapterIds(syncPoint, changedSeriesIds, eligible, cancellationToken);

        var pendingIds = changedIds
            .Union(positionChangedIds)
            .OrderBy(id => eligible[id])
            .ThenBy(id => id)
            .Skip(syncPoint.ChapterIndex)
            .ToList();

        if (changes.Count >= limit)
        {
            var hasMore = deletedIds.Count > deletedBatch.Count || pendingIds.Count > 0;
            return new SyncAccumulationResult(changes, !hasMore);
        }

        var idsToFetch = pendingIds.Take(limit - changes.Count).ToList();

        var chapters = await KoboEligibleChapters(userId, ageRestriction, syncPreferences, syncPoint)
            .LeftJoin(unitOfWork.DataContext.AppUserProgresses.Where(p => p.AppUserId == userId),
                c => c.Id,
                p => p.ChapterId,
                (c, p) => new KoboChapterSyncData { Chapter = c, ReadingProgress = p })
            .Where(sync => idsToFetch.Contains(sync.Chapter.Id))
            .ToListAsync(cancellationToken);

        if (chapters.Count == 0)
        {
            syncPoint.ChapterIds = [.. eligible.Keys];
            syncPoint.ChapterPositions = syncPoint.ChapterPositions
                .Where(kv => eligible.ContainsKey(kv.Key))
                .ToDictionary(kv => kv.Key, kv => kv.Value);

            logger.LogTrace("No book changes since {BooksSyncTime}", syncPoint.ChapterSyncTime);
            return new SyncAccumulationResult(changes, true);
        }

        syncPoint.ChapterIndex += chapters.Count;
        logger.LogTrace("Adding {Count} book changes", chapters.Count);

        var sentPositions = await unitOfWork.DataContext.Chapter.GetSeriesPositionsAsync(idsToFetch, cancellationToken);
        foreach (var (chapterId, position) in sentPositions)
        {
            syncPoint.ChapterPositions[chapterId] = position;
        }

        var metadata = await BuildBookMetadata(chapters.Select(s => s.Chapter.Id), cancellationToken);

        foreach (var sync in chapters)
        {
            if (!metadata.TryGetValue(sync.Chapter.Id, out var bookMetadata))
            {
                logger.LogWarning("Kobo sync left out chapter {ChapterId}: no book metadata could be built for it", sync.Chapter.Id);
                continue;
            }

            try
            {
                var entitlement = new KoboBookEntitlementContainerDto
                {
                    BookEntitlement = new KoboBookEntitlementDto(sync.Chapter),
                    BookMetadata = bookMetadata,
                    ReadingState = await BuildKoboReadingStateDto(sync.Chapter, sync.ReadingProgress),
                };

                changes.Add(sync.Chapter.CreatedUtc > syncPoint.ChapterSyncTime || !alreadySeenChapters.Contains(sync.Chapter.Id)
                    ? new KoboSyncItem { NewEntitlement = entitlement }
                    : new KoboSyncItem { ChangedEntitlement = entitlement });
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                logger.LogWarning(ex, "Kobo sync left out chapter {ChapterId}, it could not be built", sync.Chapter.Id);
            }
        }

        var exhausted = pendingIds.Count == idsToFetch.Count;
        if (exhausted)
        {
            syncPoint.ChapterIds = [.. eligible.Keys];
            syncPoint.ChapterPositions = syncPoint.ChapterPositions
                .Where(kv => eligible.ContainsKey(kv.Key))
                .ToDictionary(kv => kv.Key, kv => kv.Value);
        }

        return new SyncAccumulationResult(changes, exhausted);
    }

    private async Task<List<int>> GetPositionChangedChapterIds(KoboSyncPoint syncPoint, List<int> seriesIds,
        Dictionary<int, DateTime> eligible, CancellationToken cancellationToken)
    {
        if (seriesIds.Count == 0) return [];

        // A reorder may change the position of every chapter in the series, so load all positions
        var positions = await unitOfWork.DataContext.Chapter
            .GetSeriesChapterPositionsAsync(seriesIds, cancellationToken);

        // A reading list or collection can sync only part of a series
        return positions
            .Where(kv => eligible.ContainsKey(kv.Key))
            .Where(kv => !syncPoint.ChapterPositions.TryGetValue(kv.Key, out var recorded) || recorded != kv.Value)
            .Select(kv => kv.Key)
            .ToList();
    }

    private static KoboSyncItem BuildDeletedItem(int id) => new()
    {
        ChangedEntitlement = new KoboBookEntitlementContainerDto
        {
            BookEntitlement = KoboBookEntitlementDto.ForDeleted(id.ToString()),
            BookMetadata = KoboBookMetadataDto.DeletedBook(id.ToString()),
            ReadingState = null
        },
    };

    private async Task<SyncAccumulationResult> AccumulateProgressChanges(int userId,
        AppUserKoboSyncPreferences syncPreferences,
        KoboSyncPoint syncPoint,
        int limit,
        AgeRestriction ageRestriction,
        CancellationToken cancellationToken)
    {
        if (limit <= 0) return new SyncAccumulationResult([], false);

        var progressAtIndex = await ProgressSyncQueryable(syncPoint.ProgressSyncTime)
            .Skip(syncPoint.ProgressSyncedUntilIndex - 1)
            .Take(1)
            .Select(p => p.Chapter.Id)
            .FirstOrDefaultAsync(cancellationToken);

        var useIndex = progressAtIndex == syncPoint.ProgressSyncedUntilId;

        var progressToSync = await ProgressSyncQueryable(syncPoint.ProgressSyncTime)
            .SkipIf(useIndex, syncPoint.ProgressSyncedUntilIndex)
            .Take(limit)
            .ToListAsync(cancellationToken);

        if (progressToSync.Count == 0)
        {
            logger.LogTrace("No changes since {ProgressSyncTime}", syncPoint.ProgressSyncTime);
            return new SyncAccumulationResult([], true);
        }

        syncPoint.ProgressSyncedUntilId = progressToSync[^1].Chapter.Id;
        syncPoint.ProgressSyncedUntilIndex += progressToSync.Count;

        logger.LogTrace("Adding {Count} progress update changes", progressToSync.Count);

        List<KoboSyncItem> changes = [];
        foreach (var sync in progressToSync)
        {
            try
            {
                changes.Add(new KoboSyncItem { ChangedReadingState = new KoboWrappedReadingStateDto
                {
                    ReadingState = await BuildKoboReadingStateDto(sync.Chapter,  sync.ReadingProgress),
                }});
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                logger.LogWarning(ex, "Kobo sync left out the reading progress of chapter {ChapterId}, it could not be built", sync.Chapter.Id);
            }
        }

        return new SyncAccumulationResult(changes, progressToSync.Count < limit);

        IOrderedQueryable<KoboChapterSyncData> ProgressSyncQueryable(DateTime after)
        {
            return KoboEligibleChapters(userId, ageRestriction, syncPreferences, syncPoint)
                .Join(unitOfWork.DataContext.AppUserProgresses.Where(p => p.AppUserId == userId),
                    c => c.Id,
                    p => p.ChapterId,
                    (c, p) => new KoboChapterSyncData
                    {
                        Chapter = c,
                        ReadingProgress = p,
                    })
                .Where(sync => sync.ReadingProgress!.LastModifiedUtc > after)
                .OrderBy(sync => sync.ReadingProgress!.LastModifiedUtc);
        }
    }

    private async Task<SyncAccumulationResult> AccumulateCollectionsChanges(int userId,
        AppUserKoboSyncPreferences syncPreferences,
        KoboSyncPoint syncPoint,
        int limit,
        AgeRestriction ageRestriction,
        CancellationToken cancellationToken)
    {
        if (limit <= 0) return new SyncAccumulationResult([], false);

        var alreadySeenCollections = syncPoint.CollectionsIds.ToHashSet();

        Dictionary<int, DateTime> eligible;
        if (syncPreferences.CollectionSyncEnabled)
        {
            eligible = await unitOfWork.DataContext.AppUserCollection
                .Where(col => col.Promoted || col.AppUserId == userId)
                .WhereIf(syncPreferences.SyncCollections.Count > 0, col => syncPreferences.SyncCollections.Contains(col.Id))
                .Select(c => new { c.Id, c.LastModifiedUtc }) // Reduce memory
                .ToDictionaryAsync(c => c.Id, c => c.LastModifiedUtc, cancellationToken);
        }
        else
        {
            eligible = [];
        }

        var changes = new List<KoboSyncItem>();

        var deletedIds = alreadySeenCollections.Except(eligible.Keys).ToList();
        var deletedBatch = deletedIds.Take(limit).ToList();

        changes.AddRange(deletedBatch.Select(id => new KoboSyncItem
        {
            DeletedTag = new KoboWrappedTagDto { Tag = new KoboTagDto { Id = $"col:{id.ToString()}" } }
        }));
        deletedBatch.ForEach(id => syncPoint.CollectionsIds.Remove(id));

        var pendingIds = eligible
            .Where(kv => !alreadySeenCollections.Contains(kv.Key) || kv.Value > syncPoint.CollectionsSyncTime)
            .OrderBy(kv => kv.Value)
            .ThenBy(kv => kv.Key)
            .Skip(syncPoint.CollectionsSyncedUntilIndex)
            .Select(kv => kv.Key)
            .ToList();

        if (changes.Count >= limit)
        {
            var hasMore = deletedIds.Count > deletedBatch.Count || pendingIds.Count > 0;
            return new SyncAccumulationResult(changes, !hasMore);
        }

        var idsToFetch = pendingIds.Take(limit - changes.Count).ToList();

        var collections = await unitOfWork.DataContext.AppUserCollection
            .Where(col => idsToFetch.Contains(col.Id))
            .Includes(CollectionIncludes.Series)
            .ToListAsync(cancellationToken);

        if (collections.Count == 0)
        {
            syncPoint.CollectionsIds = [.. eligible.Keys];

            logger.LogTrace("No collection changes since {CollectionTimeSync}", syncPoint.CollectionsSyncTime);
            return new SyncAccumulationResult(changes, true);
        }

        syncPoint.CollectionsSyncedUntilIndex += collections.Count;
        logger.LogTrace("Adding {Count} collection changes.", collections.Count);

        var seriesIds = collections
            .SelectMany(col => col.Items)
            .Select(s => s.Id)
            .Distinct()
            .ToList();

        var chapters = await unitOfWork.DataContext.Chapter
            .RestrictAgainstAgeRestriction(ageRestriction)
            .RestrictByLibrary(unitOfWork.DataContext.Library.GetUserLibraries(userId))
            .Where(c => EF.Parameter(seriesIds).Contains(c.Volume.SeriesId))
            .GroupBy(c => c.Volume.SeriesId)
            .ToDictionaryAsync(
                g => g.Key,
                g => g.Select(c => c.Id).ToList()
                , cancellationToken);

        foreach (var collection in collections)
        {
            var collectionChapters = collection.Items
                .SelectMany(s => chapters.TryGetValue(s.Id, out var chapter) ? chapter : [])
                .ToList();
            if (collectionChapters.Count == 0) continue;

            var tag = new KoboWrappedTagDto
            {
                Tag = new KoboTagDto
                {
                    Id = $"col:{collection.Id.ToString()}",
                    Created = collection.CreatedUtc,
                    LastModified = collection.LastModifiedUtc,
                    Name = collection.Title,
                    Items = collectionChapters.Select(id => new KoboTagItemDto
                    {
                        RevisionId = id.ToString(),
                    }).ToList(),
                },
            };

            changes.Add(collection.CreatedUtc > syncPoint.CollectionsSyncTime || !alreadySeenCollections.Contains(collection.Id)
                ? new KoboSyncItem { NewTag = tag }
                : new KoboSyncItem { ChangedTag = tag }
            );
        }

        var exhausted = pendingIds.Count == idsToFetch.Count;
        if (exhausted)
        {
            syncPoint.CollectionsIds = [.. eligible.Keys];
        }

        return new SyncAccumulationResult(changes, exhausted);
    }

    private async Task<SyncAccumulationResult> AccumulateReadingListChanges(int userId,
        AppUserKoboSyncPreferences syncPreferences,
        KoboSyncPoint syncPoint,
        int limit,
        AgeRestriction ageRestriction,
        CancellationToken cancellationToken)
    {
        if (limit <= 0) return new SyncAccumulationResult([], false);

        var alreadySeenReadingLists = syncPoint.ReadingListsIds.ToHashSet();

        Dictionary<int, DateTime> eligible;
        if (syncPreferences.ReadingListSyncEnabled)
        {
            eligible = await unitOfWork.DataContext.ReadingList
                .Where(rl => rl.Promoted || rl.AppUserId == userId)
                .RestrictAgainstAgeRestriction(ageRestriction)
                .WhereIf(syncPreferences.SyncReadingLists.Count > 0, rl => syncPreferences.SyncReadingLists.Contains(rl.Id))
                .Select(c => new { c.Id, c.LastModifiedUtc }) // Reduce memory
                .ToDictionaryAsync(c => c.Id, c => c.LastModifiedUtc, cancellationToken);
        }
        else
        {
            eligible = [];
        }

        var changes = new List<KoboSyncItem>();

        var deletedIds = alreadySeenReadingLists.Except(eligible.Keys).ToList();
        var deletedBatch = deletedIds.Take(limit).ToList();

        changes.AddRange(deletedBatch.Select(id => new KoboSyncItem
        {
            DeletedTag = new KoboWrappedTagDto { Tag = new KoboTagDto { Id = $"rl:{id.ToString()}"}}
        }));
        deletedBatch.ForEach(id => syncPoint.ReadingListsIds.Remove(id));

        var pendingIds = eligible
            .Where(kv => !alreadySeenReadingLists.Contains(kv.Key) || kv.Value > syncPoint.ReadingListsSyncTime)
            .OrderBy(kv => kv.Value)
            .ThenBy(kv => kv.Key)
            .Skip(syncPoint.ReadingListsSyncedUntilIndex)
            .Select(kv => kv.Key)
            .ToList();

        if (changes.Count >= limit)
        {
            var hasMore = deletedIds.Count > deletedBatch.Count || pendingIds.Count > 0;
            return new SyncAccumulationResult(changes, !hasMore);
        }

        var idsToFetch = pendingIds.Take(limit - changes.Count).ToList();

        var readingLists = await unitOfWork.DataContext.ReadingList
            .Where(rl => idsToFetch.Contains(rl.Id))
            .Includes(ReadingListIncludes.Items)
            .ToListAsync(cancellationToken);

        if (readingLists.Count == 0)
        {
            syncPoint.ReadingListsIds = [.. eligible.Keys];

            logger.LogTrace("No reading list changes since {ReadingListTimeSync}", syncPoint.ReadingListsSyncTime);
            return new SyncAccumulationResult(changes, true);
        }

        syncPoint.ReadingListsSyncedUntilIndex += readingLists.Count;
        logger.LogTrace("Adding {Count} reading list changes", readingLists.Count);

        var listChapterIds = readingLists.SelectMany(rl => rl.Items).Select(item => item.ChapterId).Distinct().ToList();
        var visibleChapterIds = (await unitOfWork.DataContext.Chapter
            .RestrictAgainstAgeRestriction(ageRestriction)
            .RestrictByLibrary(unitOfWork.DataContext.Library.GetUserLibraries(userId))
            .Where(c => EF.Parameter(listChapterIds).Contains(c.Id))
            .Select(c => c.Id)
            .ToListAsync(cancellationToken)).ToHashSet();

        foreach (var readingList in readingLists)
        {
            var tag = new KoboWrappedTagDto
            {
                Tag = new KoboTagDto
                {
                    Id = $"rl:{readingList.Id.ToString()}",
                    Created = readingList.CreatedUtc,
                    LastModified = readingList.LastModifiedUtc,
                    Name = readingList.Title,
                    Items = readingList.Items.Where(item => visibleChapterIds.Contains(item.ChapterId)).Select(item => new KoboTagItemDto
                    {
                        RevisionId = item.ChapterId.ToString(),
                    }).ToList(),
                },
            };

            changes.Add(readingList.CreatedUtc > syncPoint.ReadingListsSyncTime || !alreadySeenReadingLists.Contains(readingList.Id)
                ? new KoboSyncItem { NewTag = tag }
                : new KoboSyncItem { ChangedTag = tag }
            );
        }

        var exhausted = pendingIds.Count == idsToFetch.Count;
        if (exhausted)
        {
            syncPoint.ReadingListsIds = [.. eligible.Keys];
        }

        return new SyncAccumulationResult(changes, exhausted);
    }

    private async Task<SyncAccumulationResult> AccumulateOnDeckCollectionChanges(int userId,
        AppUserKoboSyncPreferences syncPreferences,
        KoboSyncPoint syncPoint,
        int limit,
        AgeRestriction ageRestriction,
        CancellationToken cancellationToken)
    {
        var changes = new List<KoboSyncItem>();

        if (!syncPreferences.CreateOnDeckCollection)
        {
            if (syncPoint.OnDeckIds.Count > 0)
            {
                if (limit <= 0) return new SyncAccumulationResult([], false);

                syncPoint.OnDeckIds.Clear();
                changes.Add(new KoboSyncItem
                {
                    DeletedTag = new KoboWrappedTagDto {Tag = new KoboTagDto { Id = OnDeckId, }}
                });
            }

            return new SyncAccumulationResult(changes, true);
        }

        var onDeckSeries = await unitOfWork.SeriesRepository
            .GetOnDeckAsync(userId, 0, UserParams.Infinite, cancellationToken);

        var seriesIds = onDeckSeries.Select(series => series.Id).ToList();

       var chapters = (seriesIds.Count > 0
            ? await KoboEligibleChapters(userId, ageRestriction, syncPreferences, syncPoint)
                .Where(c => EF.Parameter(seriesIds).Contains(c.Volume.SeriesId))
                .ApplyDefaultChapterOrdering()
                .LeftJoin(unitOfWork.DataContext.AppUserProgresses
                        .Where(p => p.AppUserId == userId),
                    c => c.Id, p => p.ChapterId,
                    (c, p) => new
                    {
                        c.Id, c.Volume.SeriesId, c.CreatedUtc, c.LastModifiedUtc, c.Pages,
                        PagesRead = p == null ? 0 : p.PagesRead,
                    })
                .ToListAsync(cancellationToken)
            : []).GroupBy(c => c.SeriesId)
           // Return first not fully read chapter
            .Select(g => g.FirstOrDefault(x => x.PagesRead < x.Pages) ?? g.First())
            .ToList();

        if (onDeckSeries.Count == 0 || chapters.Count == 0)
        {
            if (syncPoint.OnDeckIds.Count > 0)
            {
                if (limit <= 0) return new SyncAccumulationResult([], false);

                changes.Add(new KoboSyncItem
                {
                    DeletedTag = new KoboWrappedTagDto {Tag = new KoboTagDto { Id = OnDeckId, }}
                });
            }

            syncPoint.OnDeckIds.Clear();
            return new SyncAccumulationResult(changes, true);
        }

        if (syncPoint.OnDeckIds.ToHashSet().SetEquals(chapters.Select(c => c.Id)))
        {
            return new SyncAccumulationResult(changes, true);
        }

        if (limit <= 0) return new SyncAccumulationResult([], false);

        var tag = new KoboWrappedTagDto
        {
            Tag = new KoboTagDto
            {
                Id = OnDeckId,
                Created = chapters.Min(c => c.CreatedUtc),
                LastModified = chapters.Max(c => c.LastModifiedUtc),
                Name = await localizationService.TranslateAsync(userId, "kobo-sync-on-deck-tag"),
                Items = chapters.Select(item => new KoboTagItemDto
                {
                    RevisionId = item.Id.ToString(),
                }).ToList(),
            },
        };

        changes.Add(syncPoint.OnDeckIds.Count == 0
            ? new KoboSyncItem { NewTag = tag }
            : new KoboSyncItem { ChangedTag = tag });

        syncPoint.OnDeckIds = chapters.Select(c => c.Id).ToList();

        return new SyncAccumulationResult(changes, true);
    }

    private IQueryable<Chapter> KoboEligibleChapters(int userId, AgeRestriction ageRestriction, AppUserKoboSyncPreferences syncPreferences, KoboSyncPoint syncPoint)
    {
        var removedChapterIds = syncPoint.RemovedChapterIds.Select(rc => rc.ChapterId).ToList();

        return unitOfWork.DataContext.Chapter
            .RestrictByLibrary(unitOfWork.DataContext.Library.GetUserLibraries(userId))
            .RestrictAgainstAgeRestriction(ageRestriction)
            .FilterByKoboSyncSettings(syncPreferences, userId)
            .Where(c => !EF.Parameter(removedChapterIds).Contains(c.Id))
            .Includes(ChapterIncludes.Files);
    }

    #endregion

    #region Metadata

    public async Task<Dictionary<int, KoboBookMetadataDto>> BuildBookMetadata(IEnumerable<int> chapterIds, CancellationToken cancellationToken)
    {
        var request = httpContextAccessor.HttpContext?.Request;
        if (request is null)
        {
            throw new KavitaException();
        }

        var serverSettings = await unitOfWork.SettingsRepository.GetSettingsDtoAsync(cancellationToken);
        var instanceUrl = request.GetInstanceUrl(serverSettings);

        var authKey = userContext.AuthKey();
        if (string.IsNullOrEmpty(authKey))
        {
            throw new KavitaException();
        }

        var metadata = await unitOfWork.DataContext.Chapter
            .Where(c => chapterIds.Contains(c.Id))
            .ProjectTo<KoboBookMetadataDto>(mapper.ConfigurationProvider)
            .ToListAsync(cancellationToken);

        var deviceId = request.Headers[KoboHeaders.KoboDeviceId].FirstOrDefault();
        var deviceQuery = string.IsNullOrEmpty(deviceId) ? string.Empty : $"&{KoboHeaders.KoboDeviceIdQuery}={Uri.EscapeDataString(deviceId)}";

        await ApplyTitlesAndSeriesOrderingAsync(metadata, cancellationToken);

        return metadata.ToDictionary(m => m.Id, m =>
        {
            var isEpub = m.Format == MangaFormat.Epub;
            var canKepubify = !isEpub || (m.FileCount == 1 && kepubifyConverterService.KepubifySupported);

            return m with
            {
                DownloadUrls =
                [
                    new KoboDownloadUrlDto
                    {
                        Format = m.Format.GetKoboFormat(canKepubify),
                        Size = m.FileSize,  // This isn't actually valid because we transform the source, gives an estimation
                        Url = $"{instanceUrl}kobo/{authKey}/v1/library/{m.WorkId}/file/epub?convert={canKepubify}{deviceQuery}"
                    }
                ],
            };
        });
    }

    public async Task<KoboBookDetailsDto?> GetKoboBookDetailsAsync(int chapterId, CancellationToken cancellationToken)
    {
        var metadata = await BuildBookMetadata([chapterId], cancellationToken);
        return metadata.TryGetValue(chapterId, out var book) ? mapper.Map<KoboBookDetailsDto>(book) : null;
    }

    public async Task<KoboRecommendationResponseDto> GetKoboRecommendationsAsync(int userId, int chapterId,
        CancellationToken cancellationToken)
    {
        var recommendations = await unitOfWork.ChapterRepository.GetKoboRecommendationAsync(userId, chapterId, cancellationToken);
        if (recommendations.Items.Count == 0) return recommendations;

        var chapterIds = recommendations.Items.Select(i => int.Parse(i.Book.Id)).ToList();
        var naming = await LoadChapterNamingAsync(userId, chapterIds, cancellationToken);
        foreach (var item in recommendations.Items)
        {
            if (naming.TryGetValue(int.Parse(item.Book.Id), out var chapter))
            {
                item.Book.Title = chapter.StandaloneTitle;
            }
        }

        return recommendations;
    }

    private async Task ApplyTitlesAndSeriesOrderingAsync(List<KoboBookMetadataDto> metadata, CancellationToken cancellationToken)
    {
        if (metadata.Count == 0) return;

        var chapterIds = metadata.Select(m => m.Id).ToList();
        var naming = await LoadChapterNamingAsync(userContext.GetUserIdOrThrow(), chapterIds, cancellationToken);
        if (naming.Count == 0) return;

        var seriesIds = naming.Values.Select(n => n.SeriesId).Distinct().ToList();
        var chapterPositions = await unitOfWork.DataContext.Chapter
            .GetSeriesPositionsAsync(chapterIds, cancellationToken);

        var seriesChapterCounts = await unitOfWork.DataContext.Chapter
            .Where(c => seriesIds.Contains(c.Volume.SeriesId))
            .GroupBy(c => c.Volume.SeriesId)
            .ToDictionaryAsync(g => g.Key, g => g.Count(), cancellationToken);

        foreach (var book in metadata)
        {
            if (!naming.TryGetValue(book.Id, out var chapter)) continue;

            try
            {
                ApplyTitleAndSeriesOrdering(book, chapter, seriesChapterCounts, chapterPositions);
            }
            catch (Exception ex)
            {
                logger.LogWarning(ex, "Kobo book {ChapterId} keeps its stored title, its display name could not be built", book.Id);
            }
        }
    }

    private static void ApplyTitleAndSeriesOrdering(KoboBookMetadataDto book, ChapterNaming chapter,
        Dictionary<int, int> seriesChapterCounts, Dictionary<int, int> chapterPositions)
    {
        book.Title = chapter.StandaloneTitle;

        // Null out series for single books
        if (book.LibraryType is LibraryType.Book or LibraryType.LightNovel
            && seriesChapterCounts.TryGetValue(chapter.SeriesId, out var seriesChapterCount)
            && seriesChapterCount == 1
            && chapter.Chapter.IsSpecial)
        {
            book.Series = null;
            return;
        }

        if (book.Series is null || !chapterPositions.TryGetValue(book.Id, out var position)) return;

        var chapterTitle = chapter.Naming.BuildShortChapterTitle(chapter.Volume, chapter.Chapter);
        book.Series.Number = string.IsNullOrEmpty(chapterTitle) ? chapter.Naming.FormatChapterTitle(chapter.Chapter) : chapterTitle;
        book.Series.NumberFloat = position;
    }

    /// <summary>
    /// The volume, chapter and naming context each chapter needs for its display names, loaded in one pass
    /// </summary>
    private async Task<Dictionary<int, ChapterNaming>> LoadChapterNamingAsync(int userId, List<int> chapterIds,
        CancellationToken cancellationToken)
    {
        var chapters = await unitOfWork.DataContext.Chapter
            .Where(c => chapterIds.Contains(c.Id))
            .Select(c => new
            {
                c.Id,
                c.Volume.SeriesId,
                c.VolumeId,
                VolumeName = c.Volume.Name,
                VolumeMinNumber = c.Volume.MinNumber,
                LibraryType = c.Volume.Series.Library.Type,
                c.Range,
                c.Title,
                c.TitleName,
                c.IsSpecial,
            })
            .ToListAsync(cancellationToken);

        if (chapters.Count == 0) return [];

        var volumeIds = chapters.Select(c => c.VolumeId).Distinct().ToList();
        var volumeChapterCounts = await unitOfWork.DataContext.Chapter
            .Where(c => volumeIds.Contains(c.VolumeId))
            .GroupBy(c => c.VolumeId)
            .ToDictionaryAsync(g => g.Key, g => g.Count(), cancellationToken);

        // The naming service reads only these fields and a volume's chapter count
        var volumes = chapters
            .GroupBy(c => c.VolumeId)
            .ToDictionary(g => g.Key, g => new VolumeDto
            {
                Id = g.Key,
                Name = g.First().VolumeName,
                MinNumber = g.First().VolumeMinNumber,
                MaxNumber = g.First().VolumeMinNumber,
                Chapters = [.. Enumerable.Repeat(new ChapterDto(), volumeChapterCounts.GetValueOrDefault(g.Key))],
            });

        var namingContexts = await LocalizedNamingContext
            .CreateAsync(entityNamingService, localizationService, userId, chapters.Select(c => c.LibraryType));

        return chapters.ToDictionary(c => c.Id, c => new ChapterNaming(
            c.SeriesId,
            volumes[c.VolumeId],
            new ChapterDto
            {
                Id = c.Id,
                Range = c.Range,
                Title = c.Title,
                TitleName = c.TitleName,
                IsSpecial = c.IsSpecial,
            },
            namingContexts[c.LibraryType]));
    }


    #endregion

    #region Annotations

    public async Task<IList<KoboAnnotationDto>> GetKoboAnnotationsAsync(int userId, IEnumerable<int> chapterIds, CancellationToken cancellationToken)
    {
        if (!kepubifyConverterService.KepubifySupported)
        {
            return [];
        }

        var highlightSlots = await unitOfWork.DataContext.AppUserPreferences
            .Where(p => p.AppUserId == userId)
            .Select(p => p.BookReaderHighlightSlots)
            .FirstAsync(cancellationToken);

        var annotations = await unitOfWork.DataContext.AppUserAnnotation
            .Where(an => chapterIds.Contains(an.ChapterId) && an.AppUserId == userId)
            .ToListAsync(cancellationToken);

        var koboAnnotations = new List<KoboAnnotationDto>();

        foreach (var grouping in annotations.GroupBy(an => an.ChapterId))
        {
            try
            {
                var koboAnnotation = await EncodeAnnotations(grouping.Key, grouping, highlightSlots, cancellationToken);
                koboAnnotations.AddRange(koboAnnotation);

                logger.LogTrace("Converted {Converted}/{Total} annotations for chapter {ChapterId}",
                    koboAnnotation.Count, grouping.Count(), grouping.Key);
            }
            catch (Exception ex)
            {
                logger.LogWarning(ex, "Failed to convert annotations for chapter {ChapterId}", grouping.Key);
            }
        }

        return koboAnnotations;
    }

    public async Task<IReadOnlyDictionary<int, string>> GetKoboAnnotationETagsAsync(int userId, IEnumerable<int> chapterIds, CancellationToken cancellationToken)
    {
        var ids = chapterIds.Distinct().ToList();

        var rows = await unitOfWork.DataContext.AppUserAnnotation
            .Where(an => an.AppUserId == userId && ids.Contains(an.ChapterId))
            .Select(an => new { an.ChapterId, an.LastModifiedUtc })
            .ToListAsync(cancellationToken);

        var etags = ids.ToDictionary(id => id, _ => BuildKoboAnnotationETag(0, DateTime.MinValue));
        foreach (var grouping in rows.GroupBy(row => row.ChapterId))
        {
            etags[grouping.Key] = BuildKoboAnnotationETag(grouping.Count(), grouping.Max(row => row.LastModifiedUtc));
        }

        return etags;
    }

    // Bump when the served annotation shape or ids change, so devices pull again
    internal const int EtagVersion = 3;

    private static string BuildKoboAnnotationETag(int count, DateTime maxLastModifiedUtc)
    {
        return $"W/\"{EtagVersion}-{count}-{(count == 0 ? 0 : maxLastModifiedUtc.Ticks)}\"";
    }

    public async Task UpdateKoboAnnotationsAsync(int userId, int chapterId, KoboPatchAnnotationsDto patch, CancellationToken cancellationToken)
    {
        if (patch is null) return;

        var annotationDtos = patch.UpdatedAnnotations ?? [];
        var deletedAnnotationIds = patch.DeletedAnnotationIds ?? [];
        if (annotationDtos.Count == 0 && deletedAnnotationIds.Count == 0) return;

        if (!await unitOfWork.UserRepository.HasAccessToChapter(userId, chapterId, cancellationToken))
        {
            logger.LogWarning("User {UserId} does not have access to chapter {ChapterId} for Kobo annotations", userId, chapterId);
            return;
        }

        var annotations = await unitOfWork.DataContext.AppUserAnnotation
            .Where(an => an.ChapterId == chapterId && an.AppUserId == userId)
            .ToListAsync(cancellationToken);

        var changed = false;

        foreach (var deletedId in deletedAnnotationIds)
        {
            var annotation = FindAnnotation(annotations, deletedId);
            if (annotation is null) continue;

            annotations.Remove(annotation);
            unitOfWork.AnnotationRepository.Remove(annotation);
            changed = true;
        }

        if (annotationDtos.Count > 0)
        {
            changed |= await ApplyKoboAnnotationUpdates(userId, chapterId, annotationDtos, annotations, cancellationToken);
        }

        if (changed)
        {
            await unitOfWork.CommitAsync(cancellationToken);
        }
    }

    private async Task<bool> ApplyKoboAnnotationUpdates(int userId, int chapterId, List<KoboAnnotationDto> annotationDtos,
        List<AppUserAnnotation> annotations, CancellationToken cancellationToken)
    {
        var chapter = await unitOfWork.ChapterRepository.GetChapterAsync(chapterId, ct: cancellationToken);
        if (chapter is null || chapter.Files.Count != 1)
        {
            logger.LogWarning("Chapter {ChapterId} must have exactly one file to sync Kobo annotations", chapterId);
            return false;
        }

        var parentIds = await unitOfWork.ChapterRepository.GetParentIdsForChapter(chapterId, cancellationToken);
        if (parentIds is null) return false;

        var epubPath = chapter.Files.First().FilePath;
        var kepubPath = kepubifyConverterService.BuildKepubifyPath(chapterId);

        if (!fileSystem.File.Exists(kepubPath)
            && !await kepubifyConverterService.ConvertEpubToKepub(epubPath, kepubPath, cancellationToken))
        {
            logger.LogWarning("Could not build a kepub for chapter {ChapterId}, Kobo annotations were not synced", chapterId);
            return false;
        }

        var highlightSlots = await unitOfWork.DataContext.AppUserPreferences
            .Where(p => p.AppUserId == userId)
            .Select(p => p.BookReaderHighlightSlots)
            .FirstAsync(cancellationToken);

        ICollection<BookChapterItem> toc = [];
        try
        {
            toc = await bookService.GenerateTableOfContents(chapter, cancellationToken);
        }
        catch (KavitaException)
        {
            /* Swallow */
        }

        var (volumeId, seriesId, libraryId) = parentIds.Value;
        var documentsByFile = new Dictionary<string, (HtmlDocument Kepub, HtmlDocument Reader, int PageNumber)>(StringComparer.Ordinal);
        var changed = false;

        foreach (var dto in annotationDtos)
        {
            var span = dto.Location?.Span;
            var cleanedFilePath = KoboPositionHelper.NormalizeEpubPath(span?.ChapterFilename);

            if (span is null || string.IsNullOrWhiteSpace(cleanedFilePath)
                || string.IsNullOrWhiteSpace(span.StartPath) || string.IsNullOrWhiteSpace(span.EndPath)
                || string.IsNullOrWhiteSpace(dto.HighlightedText))
            {
                logger.LogDebug("Skipping Kobo annotation {AnnotationId}: missing location or highlighted text", dto.Id);
                continue;
            }

            if (!documentsByFile.TryGetValue(cleanedFilePath, out var documents))
            {
                var (kepubDoc, pageNumber) = await bookService.GetDocumentAsync(kepubPath, cleanedFilePath, null);
                if (kepubDoc is null)
                {
                    logger.LogWarning("Kobo annotation {AnnotationId} references unknown file {File} in chapter {ChapterId}",
                        dto.Id, cleanedFilePath.Sanitize(), chapterId);
                    continue;
                }

                var (readerDoc, _) = await bookService.GetDocumentAsync(epubPath, cleanedFilePath, pageNumber);
                if (readerDoc is null)
                {
                    logger.LogWarning("Kobo annotation {AnnotationId} could not be matched to {File} in the original epub",
                        dto.Id, cleanedFilePath.Sanitize());
                    continue;
                }

                documents = (kepubDoc, readerDoc, pageNumber);
                documentsByFile[cleanedFilePath] = documents;
            }

            var startXPath = KoboPositionHelper.Decode(documents.Kepub, documents.Reader, GetKoboSpanId(span.StartPath));
            var endXPath = KoboPositionHelper.Decode(documents.Kepub, documents.Reader, GetKoboSpanId(span.EndPath));
            if (string.IsNullOrEmpty(startXPath) || string.IsNullOrEmpty(endXPath))
            {
                logger.LogDebug("Skipping Kobo annotation {AnnotationId}: could not translate its spans", dto.Id);
                continue;
            }

            var annotation = FindAnnotation(annotations, dto.Id);

            var isNew = annotation is null;
            if (annotation is null)
            {
                annotation = new AppUserAnnotation
                {
                    ChapterId = chapterId,
                    VolumeId = volumeId,
                    SeriesId = seriesId,
                    LibraryId = libraryId,
                    AppUserId = userId,
                    XPath = startXPath,
                };
                annotations.Add(annotation);
                unitOfWork.AnnotationRepository.Attach(annotation);
            }

            annotation.XPath = startXPath;
            annotation.EndingXPath = endXPath;
            annotation.SelectedText = dto.HighlightedText;
            annotation.HighlightCount = dto.HighlightedText.Length;
            annotation.SelectedSlotIndex = GetHighlightSlotIndex(dto.HighlightColor);
            annotation.PageNumber = documents.PageNumber;
            annotation.ChapterTitle = GetChapterTitle(toc, documents.PageNumber);
            annotation.Comment = BuildComment(dto.noteText);
            annotation.CommentHtml = BuildCommentHtml(dto.noteText);
            annotation.CommentPlainText = string.IsNullOrWhiteSpace(dto.noteText) ? null : dto.noteText;
            if (string.IsNullOrEmpty(annotation.KoboId))
            {
                annotation.KoboId = string.IsNullOrEmpty(dto.Id) ? Guid.NewGuid().ToString() : dto.Id;
            }

            if (!isNew)
            {
                unitOfWork.AnnotationRepository.Update(annotation);
            }

            changed = true;
        }

        return changed;
    }

    private static AppUserAnnotation? FindAnnotation(List<AppUserAnnotation> annotations, string? annotationId)
    {
        if (string.IsNullOrEmpty(annotationId)) return null;

        return annotations.FirstOrDefault(a => a.KoboId == annotationId)
               ?? annotations.FirstOrDefault(a => a.Id.ToString() == annotationId);
    }

    private static string GetKoboSpanId(string path)
    {
        var hashIndex = path.LastIndexOf('#');
        var spanId = hashIndex >= 0 ? path[(hashIndex + 1)..] : path;
        return spanId.Replace("\\", string.Empty);
    }

    private static int GetHighlightSlotIndex(string? koboColor)
    {
        if (string.IsNullOrEmpty(koboColor)) return 0;

        // Kobo's colours are fixed. We will just sync to the first 4 slots we have (5th slot will never be used for Kobo
        // created annotations
        return koboColor.ToUpperInvariant() switch
        {
            "#F6F3B3" => 0, // Yellow
            "#E8AFCF" => 1, // Pink
            "#B2E1E8" => 2, // Blue
            "#C6E09E" => 3, // Green
            _ => 0
        };
    }

    private static string GetChapterTitle(ICollection<BookChapterItem> toc, int pageNumber)
    {
        var pageTocs = BookChapterItemHelper.GetTocForPage(toc, pageNumber);
        return pageTocs.Count > 0 ? pageTocs[0].Title : string.Empty;
    }

    private static string? BuildComment(string? noteText)
    {
        if (string.IsNullOrWhiteSpace(noteText)) return null;

        return JsonSerializer.Serialize(new
        {
            ops = new[] { new { insert = noteText + "\n" } }
        });
    }

    private static string? BuildCommentHtml(string? noteText)
    {
        return string.IsNullOrWhiteSpace(noteText) ? null : $"<p>{HtmlEncoder.Default.Encode(noteText)}</p>";
    }

    private async Task<List<KoboAnnotationDto>> EncodeAnnotations(int chapterId, IEnumerable<AppUserAnnotation> annotations, List<HighlightSlot> highlightSlots, CancellationToken cancellationToken)
    {
        var kepubPath = kepubifyConverterService.BuildKepubifyPath(chapterId);
        if (!fileSystem.File.Exists(kepubPath))
        {
            var files = await unitOfWork.ChapterRepository.GetFilesForChapterAsync(chapterId, cancellationToken);
            if (files.Count != 1) return [];

            var epubPath = files[0].FilePath;
            if (!await kepubifyConverterService.ConvertEpubToKepub(epubPath, kepubPath, cancellationToken))
            {
                return [];
            }
        }

        using var kepub = await EpubReader.OpenBookAsync(kepubPath, BookService.LenientBookReaderOptions);
        if (kepub == null) return [];

        var annotationGroups = annotations
            .GroupBy(an => an.PageNumber)
            .ToDictionary(g => g.Key, g => g);

        var koboAnnotations = new List<KoboAnnotationDto>();

        var counter = 0;
        foreach (var fileRef in await kepub.GetReadingOrderAsync())
        {
            if (!annotationGroups.TryGetValue(counter, out var grouping) || fileRef.ContentType != EpubContentType.XHTML_1_1)
            {
                counter++;
                continue;
            }

            var content = await fileRef.ReadContentAsync();

            var doc = new HtmlDocument {OptionFixNestedTags = true};
            doc.LoadHtml(BookService.EscapeTags(content));

            var converted = AnnotationHelper.BuildKoboAnnotations(fileRef.FilePath, doc, grouping, highlightSlots).ToList();
            koboAnnotations.AddRange(converted);

            logger.LogTrace("Converted {Converted}/{Total} annotations for chapter {ChapterId}@{PageNumber}",
                converted.Count, grouping.Count(), chapterId, counter);

            counter++;
        }

        return koboAnnotations;
    }

    #endregion

    #region Progress

    public async Task<KoboReadingStateDto?> GetProgress(int userId, int chapterId, CancellationToken cancellationToken)
    {
        var chapter = await unitOfWork.ChapterRepository.GetChapterAsync(chapterId, ct: cancellationToken);
        if (chapter is null)
        {
            return null;
        }

        var progress = await unitOfWork.AppUserProgressRepository.GetUserProgressAsync(chapterId, userId, cancellationToken);
        return await BuildKoboReadingStateDto(chapter, progress);
    }

    public async Task<KoboStateUpdateResultDto> SaveProgress(int userId, int chapterId, KoboReadingStateDto readingStateDto,
        CancellationToken cancellationToken)
    {
        try
        {
            await SaveProgressInner(userId, chapterId, readingStateDto, cancellationToken);
        }
        catch(Exception ex)
        {
            logger.LogError(ex, "Failed to update progress from Kobo");

            return new KoboStateUpdateResultDto
            {
                RequestResult = KoboRequestResult.Failure,
                UpdateResults =
                [
                    new KoboReadingStateUpdateResultDto(KoboRequestResult.Failure)
                    {
                        EntitlementId = chapterId.ToString(),
                    }
                ]
            };
        }

        return new KoboStateUpdateResultDto
        {
            RequestResult = KoboRequestResult.Success,
            UpdateResults =
            [
                new KoboReadingStateUpdateResultDto(KoboRequestResult.Success, KoboRequestResult.Ignored,
                    KoboRequestResult.Success)
                {
                    EntitlementId = chapterId.ToString(),
                }
            ]
        };
    }

    public async Task SyncXPathToKoboSpan(int progressId, CancellationToken cancellationToken)
    {
        if (!kepubifyConverterService.KepubifySupported)
        {
            logger.LogTrace("KoboSpan will not be synced, as kepubify is not supported");
            return;
        }

        var progress = await unitOfWork.DataContext.AppUserProgresses.FirstOrDefaultAsync(p => p.Id  == progressId, cancellationToken);
        if (progress == null || string.IsNullOrEmpty(progress.BookScrollId)) return;

        var chapter = await unitOfWork.ChapterRepository.GetChapterAsync(progress.ChapterId, ct: cancellationToken);
        if (chapter == null || chapter.Files.Count == 0) return;

        if (chapter.Files.First().Format != MangaFormat.Epub)
        {
            return;
        }

        var epubPath = chapter.Files.First().FilePath;
        var kepubPath = kepubifyConverterService.BuildKepubifyPath(chapter.Id);
        if (!fileSystem.File.Exists(kepubPath) && !await kepubifyConverterService.ConvertEpubToKepub(epubPath, kepubPath, cancellationToken)) return;

        var (readerDoc, _) = await bookService.GetDocumentAsync(epubPath, string.Empty, progress.PagesRead);
        if (readerDoc == null) return;

        var (kepubDoc, _) = await bookService.GetDocumentAsync(kepubPath, string.Empty, progress.PagesRead);
        if (kepubDoc == null) return;

        progress.KoboSpan = KoboPositionHelper.Encode(readerDoc, kepubDoc, progress.BookScrollId);

        logger.LogTrace("Sync KoboSpan with XPath. {XPath} => {KoboSpan}", progress.BookScrollId.Sanitize(), progress.KoboSpan.Sanitize());

        await unitOfWork.CommitAsync(cancellationToken);
    }


    private async Task SaveProgressInner(int userId, int chapterId, KoboReadingStateDto readingStateDto, CancellationToken cancellationToken)
    {
        var chapter = await unitOfWork.ChapterRepository.GetChapterAsync(chapterId, ct: cancellationToken);
        if (chapter == null) throw new KavitaNotFoundException();

        var parentIds = await unitOfWork.ChapterRepository.GetParentIdsForChapter(chapterId, cancellationToken);
        if (parentIds is null)
        {
            throw new KavitaNotFoundException();
        }

        var userProgressDto = await unitOfWork.AppUserProgressRepository.GetUserProgressDtoAsync(chapterId, userId, cancellationToken);
        if (userProgressDto == null)
        {
            userProgressDto = new ProgressDto
            {
                VolumeId = parentIds.Value.VolumeId,
                ChapterId = chapterId,
                PageNum = 0,
                SeriesId = parentIds.Value.SeriesId,
                LibraryId = parentIds.Value.LibraryId,
            };
        }

        var startPage = userProgressDto.PageNum;

        await UpdateProgressDto(userProgressDto, readingStateDto, chapter, cancellationToken);

        var success = await readerService.SaveReadingProgress(userProgressDto, userId, false, cancellationToken);
        if (!success)
        {
            throw new KavitaException(await localizationService.TranslateAsync(userId, "generic-read-progress"));
        }

        await readingSessionService.GenerateReadingSessionForChapters(userId, parentIds.Value.SeriesId,
            new Dictionary<int, int> { [chapterId] = startPage }, cancellationToken);
    }

    /// <summary>
    /// Sets <see cref="ProgressDto.PageNum"/>, <see cref="ProgressDto.KoboSpan"/>
    /// <see cref="ProgressDto.BookScrollId"/> is set as best as possible. Requires opening both the epub and kepub, the epub will be converted
    /// if required. While this might be a bit expensive; the conversion is cached and the kobo only sends syncs on book close
    /// (TODO: Confirm, I might have seen syncs when opening some menu's)
    /// </summary>
    /// <param name="progress"></param>
    /// <param name="readingState"></param>
    /// <param name="chapter"></param>
    /// <param name="cancellationToken"></param>
    /// <exception cref="KavitaException"></exception>
    private async Task UpdateProgressDto(ProgressDto progress, KoboReadingStateDto readingState, Chapter chapter, CancellationToken cancellationToken)
    {
        if (readingState.StatusInfo.Status == KoboReadStatus.Finished)
        {
            progress.PageNum = chapter.Pages;
            progress.BookScrollId = null;
            progress.KoboSpan = null;
            return;
        }

        var file = KoboPositionHelper.NormalizeEpubPath(readingState.CurrentBookmark.Location?.Source);
        // Start of book
        if (string.IsNullOrEmpty(file))
        {
            progress.PageNum = 0;
            progress.BookScrollId = null;
            progress.KoboSpan = null;
            return;
        }

        if (chapter.Files.First().Format != MangaFormat.Epub)
        {
            if (KoboEpubHelper.TryGetPage(file, out var page))
            {
                progress.PageNum = page;
                progress.BookScrollId = null;
                progress.KoboSpan = null;
            }
            return;
        }

        if (!kepubifyConverterService.KepubifySupported)
        {
            logger.LogTrace("Kepubify is not supported, progress will be chapter at best");
            await SetFallbackProgress();
            return;
        }

        if (chapter.Files.Count != 1)
        {
            throw new KavitaException();
        }

        var kepubPath = kepubifyConverterService.BuildKepubifyPath(chapter.Id);
        if (!fileSystem.File.Exists(kepubPath) && !await WaitForKepub(chapter.Files.First().FilePath, kepubPath, cancellationToken))
        {
            await SetFallbackProgress();
            return;
        }

        var (kepubDoc, pageNum) = await bookService.GetDocumentAsync(kepubPath, file, null);
        if (kepubDoc == null)
        {
            logger.LogWarning("Failed to find {File} in kepub", file.Sanitize());
            await SetFallbackProgress();
            return;
        }

        var (readerDoc, _) = await bookService.GetDocumentAsync(chapter.Files.First().FilePath, file, pageNum);
        if (readerDoc == null)
        {
            logger.LogWarning("Original epub could not be opened, not saving xpath");
            await SetFallbackProgress();
            return;
        }

        progress.PageNum = pageNum;
        progress.KoboSpan = readingState.CurrentBookmark.Location?.Value;
        if (progress.KoboSpan is not null)
        {
            progress.BookScrollId = KoboPositionHelper.Decode(kepubDoc, readerDoc, progress.KoboSpan);
            logger.LogTrace("Synced XPath with KoboSpan. {KoboSpan} => {XPath}", progress.KoboSpan.Sanitize(), progress.BookScrollId.Sanitize());
        }

        return;

        async Task SetFallbackProgress()
        {
            var pageNum = await bookService.GetPageForFile(chapter.Files.First().FilePath, file);
            if (pageNum is null)
            {
                throw new KavitaException();
            }

            progress.PageNum = pageNum.Value;
            // Reset if we can't translate
            progress.BookScrollId = null;
            progress.KoboSpan = readingState.CurrentBookmark.Location?.Value;
        }
    }

    private async Task<bool> WaitForKepub(string epubPath, string kepubPath, CancellationToken cancellationToken)
    {
        using var wait = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        wait.CancelAfter(ProgressConversionWait);

        try
        {
            return await kepubifyConverterService.ConvertEpubToKepub(epubPath, kepubPath, wait.Token);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return false;
        }
    }

    /// <summary>
    /// Prevent duplicate book opens during syncing
    /// </summary>
    private readonly Dictionary<int, KoboReadingStateDto> _cachedReadingStateDtos = [];

    private async Task<KoboReadingStateDto> BuildKoboReadingStateDto(Chapter chapter, AppUserProgress? progress)
    {
        if (_cachedReadingStateDtos.TryGetValue(chapter.Id, out var readingStateDto))
        {
            return readingStateDto;
        }

        if (progress is null)
        {
            var created = chapter.CreatedUtc;
            return new KoboReadingStateDto
            {
                EntitlementId = chapter.Id.ToString(),
                Created = created,
                LastModified = created,
                PriorityTimestamp = created,
                CurrentBookmark = new KoboBookmarkDto { LastModified = created, },
                Statistics = new KoboStatisticsDto { LastModified = created },
                StatusInfo = new KoboStatusInfoDto
                {
                    LastModified = created,
                    Status = KoboReadStatus.ReadyToRead,
                    TimesStartedReading = 0,
                }
            };
        }


        // A zero page chapter would give NaN, which System.Text.Json refuses to write
        var currentProgress = chapter.Pages > 0
            ? Math.Min(100f, (float) Math.Ceiling((progress.PagesRead / (float)chapter.Pages) * 100))
            : 0f;
        KoboReadStatus readStatus;
        if (progress.PagesRead == 0)
        {
            readStatus = KoboReadStatus.ReadyToRead;
        }
        else if (progress.PagesRead >= chapter.Pages)
        {
            readStatus = KoboReadStatus.Finished;
        }
        else
        {
            readStatus = KoboReadStatus.Reading;
        }

        var state = new KoboReadingStateDto
        {
            EntitlementId = chapter.Id.ToString(),
            Created = progress.CreatedUtc,
            LastModified = progress.LastModifiedUtc,
            PriorityTimestamp = progress.LastModifiedUtc,
            CurrentBookmark = new KoboBookmarkDto
            {
                LastModified = progress.LastModifiedUtc,
                ProgressPercent = currentProgress,
                ContentSourceProgressPercent = 0, // We cannot track this
                Location = await GetKoboPosition(progress, chapter)
            },
            Statistics = new KoboStatisticsDto { LastModified = progress.LastModifiedUtc, },
            StatusInfo = new KoboStatusInfoDto
            {
                LastModified = progress.LastModifiedUtc,
                Status = readStatus,
            }
        };

        _cachedReadingStateDtos[chapter.Id] = state;
        return state;
    }

    private async Task<KoboLocationDto> GetKoboPosition(AppUserProgress? progress, Chapter chapter)
    {
        if (progress == null || progress.PagesRead == 0 || chapter.Files.Count <= 0)
        {
            return new KoboLocationDto();
        }

        if (chapter.Files.First().Format is MangaFormat.Archive or MangaFormat.Image or MangaFormat.Pdf)
        {
            return new KoboLocationDto
            {
                // Kobo v6 ignores if no KoboSpan is given. This maps to nothing but makes it work!
                Value = "kobo.1.1",
                Source = KoboEpubHelper.GetPath(progress.PagesRead)
            };
        }

        var source = await bookService.GetFileForPage(chapter.Files.First().FilePath, progress.PagesRead);

        return new KoboLocationDto
        {
            Value = string.IsNullOrEmpty(progress.KoboSpan) ? string.Empty : progress.KoboSpan,
            Source = source,
        };
    }

    #endregion

    #region Proxy

    private static readonly IReadOnlySet<string> IncludeHeaders = new HashSet<string>
    {
        HeaderNames.Authorization,
        HeaderNames.UserAgent,
        HeaderNames.Accept,
        HeaderNames.AcceptLanguage,
        HeaderNames.ContentType,
    };

    private static bool IsKoboHeader(string header) =>
        header.StartsWith("x-kobo-", StringComparison.OrdinalIgnoreCase)
        && !header.Equals(KoboHeaders.KoboSyncToken, StringComparison.OrdinalIgnoreCase);

    private HttpContext Context => httpContextAccessor.HttpContext!;
    private HttpClient KoboHttpClient => httpClientFactory.CreateClient("Kobo");
    private Task<AppUserKoboSyncPreferences> KoboSyncSettings => unitOfWork.UserRepository.GetKoboSyncPreferences(userContext.GetUserIdOrThrow(), Context.RequestAborted);

    /// <summary>
    /// Defaults to <see cref="KoboHttpClient"/>
    /// </summary>
    /// <param name="httpClient"></param>
    /// <param name="body"></param>
    /// <returns></returns>
    public async Task<ActionResult> ProxyRequestIfEnabled(HttpClient? httpClient = null, object? body = null)
    {
        if ((await KoboSyncSettings).ForwardToKoboStore)
        {
            await ProxyRequest(null, Context.RequestAborted, body: body, httpClient: httpClient);
            return new EmptyResult();
        }

        return new NotFoundResult();
    }

    public async Task<(JsonNode?, bool)> ProxyRequest(KoboSyncPoint? syncPoint, CancellationToken ct, bool copyResponse = true, object? body = null, HttpClient? httpClient = null, bool writeResponseOnError = true)
    {
        var client = httpClient ?? KoboHttpClient;
        var request = Context.Request;
        var response = Context.Response;

        var targetUrl = KoboStoreUrl.Build(request.Path, request.QueryString, client.BaseAddress);
        var safeTargetUrl = targetUrl.AbsoluteUri.Sanitize();

        logger.LogTrace("Going to proxy request to {TargetUrl} for {UserId}", safeTargetUrl, userContext.GetUserIdOrThrow());

        using var upstreamRequest = new HttpRequestMessage(new HttpMethod(request.Method), targetUrl);

        upstreamRequest.CopyRequest(request, header => IncludeHeaders.Contains(header) || IsKoboHeader(header), body);

        upstreamRequest.Headers.Remove(KoboHeaders.KoboSyncToken);

        // Add back if requested (Need to remove first so it doesn't have 2 values)
        if (!string.IsNullOrEmpty(syncPoint?.KoboStoreSyncToken))
        {
            upstreamRequest.Headers.TryAddWithoutValidation(KoboHeaders.KoboSyncToken, syncPoint.KoboStoreSyncToken);
        }

#if DEBUG
        await logger.LogProxyRequest(upstreamRequest, ct);
#endif

        using var upstreamResponse = await client.SendAsync(upstreamRequest, HttpCompletionOption.ResponseHeadersRead, ct);

#if DEBUG
        await logger.LogProxyResponse(upstreamResponse, ct);
#endif

        logger.LogTrace("Proxied {Method} {Url} returned {StatusCode} {ContentType}",
            request.Method.Sanitize(), safeTargetUrl, (int) upstreamResponse.StatusCode, upstreamResponse.Content.Headers.ContentType?.MediaType?.Sanitize());

        if (!upstreamResponse.IsSuccessStatusCode && !writeResponseOnError)
        {
            logger.LogWarning("Failed to proxy request to {Method} {Url}: {StatusCode} {ReasonPhrase}", request.Method, safeTargetUrl, upstreamResponse.StatusCode, upstreamResponse.ReasonPhrase);
            return (null, false);
        }

        // Copy sync tokens from Kobo Servers back over
        if (syncPoint is not null)
        {
            if (upstreamResponse.Headers.TryGetValues(KoboHeaders.KoboSync, out var koboSyncHeader))
            {
                response.Headers[KoboHeaders.KoboSync] = koboSyncHeader.FirstOrDefault();
            }

            if (upstreamResponse.Headers.TryGetValues(KoboHeaders.KoboSyncToken, out var koboSyncTokens))
            {
                var koboSyncTokenValue = koboSyncTokens.FirstOrDefault();
                if (!string.IsNullOrEmpty(koboSyncTokenValue))
                {
                    syncPoint.KoboStoreSyncToken = koboSyncTokenValue;
                    if (unitOfWork.HasChanges())
                    {
                        await unitOfWork.CommitAsync(ct);
                    }
                }
            }

            response.Headers[KoboHeaders.KoboSyncToken] = KoboSyncTokenHelper.Encode(syncPoint.Id);
        }

        if (!upstreamResponse.IsSuccessStatusCode || copyResponse)
        {
            if (!upstreamResponse.IsSuccessStatusCode)
            {
                logger.LogWarning("Failed to proxy request to {Method} {Url}: {StatusCode} {ReasonPhrase}", request.Method, safeTargetUrl, upstreamResponse.StatusCode, upstreamResponse.ReasonPhrase);
            }

            response.Headers.XContentTypeOptions = "nosniff";
            response.Headers.Append(HeaderNames.ContentSecurityPolicy, "sandbox");

            await response.CopyResponse(upstreamResponse, IsKoboHeader, ct);
            return (null, true);
        }

        return (await upstreamResponse.Content.ReadFromJsonAsync<JsonNode>(ct), false);
    }

    #endregion

    #region Cover

    public async Task<byte[]?> GetBookCoverAsync(int chapterId, string width, string height, string? quality, bool isGreyScale, CancellationToken ct = default)
    {
        var coverInfo = await unitOfWork.DataContext.Chapter
            .Where(c => c.Id == chapterId)
            .Select(c => new
            {
                ChapterCoverImage = c.CoverImageFile!.FileName,
                VolumeCoverImage = c.Volume.CoverImageFile!.FileName,
                c.MinNumber,
                c.IsSpecial
            })
            .FirstOrDefaultAsync(ct);

        if (coverInfo is null)
        {
            return null;
        }

        var coverPath = !coverInfo.IsSpecial && coverInfo.MinNumber.Is(Parser.DefaultChapterNumber)
            ? coverInfo.VolumeCoverImage
            : coverInfo.ChapterCoverImage;

        if (string.IsNullOrEmpty(coverPath))
        {
            return null;
        }

        var fullPath = Path.Join(directoryService.CoverImageDirectory, coverPath);
        if (!fileSystem.File.Exists(fullPath)) return null;

        var render = GetKoboRender(width, height, quality, isGreyScale);
        return await Task.Run(() => imagePipeline.Render(new ImageSource.FromFile(fullPath), render).Data, ct);
    }

    internal static ImageRender GetKoboRender(string width, string height, string? quality, bool isGreyScale)
    {
        var parsedWidth = ParseDimension(width);
        var parsedHeight = ParseDimension(height);
        var q = int.TryParse(quality, out var parsedQ) ? Math.Clamp(parsedQ, 1, 100) : 85;

        List<IImageStep> steps = [new FitWithinStep(parsedWidth, parsedHeight)];
        if (isGreyScale)
        {
            steps.Add(new GreyscaleStep());
        }

        return new ImageRender(EncodeFormat.JPEG, steps, q);
    }

    private static int ParseDimension(string? value)
    {
        // 1,000,000 leaves a side that did not parse (or is out of range) unbounded, since FitWithinStep never enlarges
        const int unbounded = 1_000_000;
        return int.TryParse(value, out var v) && v is > 0 and <= unbounded ? v : unbounded;
    }

    #endregion

    private sealed record ChapterNaming(int SeriesId, VolumeDto Volume, ChapterDto Chapter, LocalizedNamingContext Naming)
    {
        public string StandaloneTitle => Naming.BuildStandaloneTitle(Volume, Chapter);
    }
}
