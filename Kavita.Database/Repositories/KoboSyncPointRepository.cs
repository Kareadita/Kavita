using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using AutoMapper;
using AutoMapper.QueryableExtensions;
using Kavita.API.Repositories;
using Kavita.Models.DTOs.Kobo;
using Kavita.Models.Entities.Kobo;
using Microsoft.EntityFrameworkCore;

namespace Kavita.Database.Repositories;

public class KoboSyncPointRepository(DataContext context, IMapper mapper): IKoboSyncPointRepository
{
    public void Update(KoboSyncPoint syncPoint)
    {
        context.KoboSyncPoints.Update(syncPoint).State = EntityState.Modified;
    }

    public async Task<KoboSyncPoint> GetSyncPoint(int userId, int? syncPointId, string? koboStoreSyncToken, CancellationToken cancellationToken)
    {
        KoboSyncPoint? syncPoint = null;
        if (syncPointId is not null)
        {
            syncPoint = await context.KoboSyncPoints
                .Where(sp => sp.UserId == userId && sp.Id == syncPointId)
                .FirstOrDefaultAsync(cancellationToken);
        }

        if (syncPoint is null)
        {
            syncPoint = new KoboSyncPoint
            {
                UserId = userId,
                ChapterSyncTime = DateTime.MinValue,
                KoboStoreSyncToken = koboStoreSyncToken,
            };

            context.KoboSyncPoints.Add(syncPoint);
        }
        else if (!string.IsNullOrEmpty(koboStoreSyncToken))
        {
            syncPoint.KoboStoreSyncToken = koboStoreSyncToken;
        }

        return syncPoint;
    }

    public Task<KoboSyncPoint?> GetSyncPoint(int userId, string koboDeviceId, CancellationToken cancellationToken)
    {
        return context.KoboSyncPoints
            .Where(sp => sp.UserId == userId && sp.KoboDeviceId == koboDeviceId)
            .FirstOrDefaultAsync(cancellationToken);
    }

    public Task<KoboSyncPoint?> GetSyncPoint(int userId, int syncPointId, CancellationToken cancellationToken)
    {
        return context.KoboSyncPoints
            .Where(sp => sp.UserId == userId && sp.Id == syncPointId)
            .FirstOrDefaultAsync(cancellationToken);
    }

    public async Task<KoboSyncSourcesDto> GetSyncSourcesAsync(int userId, CancellationToken cancellationToken)
    {
        if (!await context.KoboSyncPoints.AnyAsync(sp => sp.UserId == userId, cancellationToken)) return new KoboSyncSourcesDto();

        var preferences = await context.AppUserPreferences
            .Where(p => p.AppUserId == userId)
            .Select(p => p.KoboSyncPreferences)
            .FirstAsync(cancellationToken);

        var collectionIds = new List<int>();
        if (preferences.CollectionSyncEnabled)
        {
            var selected = preferences.SyncCollections;
            var collections = selected.Count > 0
                ? context.AppUserCollection.Where(c => selected.Contains(c.Id))
                : context.AppUserCollection.Where(c => c.AppUserId == userId || c.Promoted);
            collectionIds = await collections.Select(c => c.Id).ToListAsync(cancellationToken);
        }

        if (preferences.HasManagedCollection && !collectionIds.Contains(preferences.ManagedCollection)
            && await context.AppUserCollection.AnyAsync(c => c.Id == preferences.ManagedCollection && c.AppUserId == userId, cancellationToken))
        {
            collectionIds.Add(preferences.ManagedCollection);
        }

        var readingListIds = new List<int>();
        if (preferences.ReadingListSyncEnabled)
        {
            var selected = preferences.SyncReadingLists;
            var readingLists = selected.Count > 0
                ? context.ReadingList.Where(r => selected.Contains(r.Id))
                : context.ReadingList.Where(r => r.AppUserId == userId);
            readingListIds = await readingLists.Select(r => r.Id).ToListAsync(cancellationToken);
        }

        return new KoboSyncSourcesDto { CollectionIds = collectionIds, ReadingListIds = readingListIds };
    }

    public async Task<List<KoboSyncPointDto>> GetSyncPoints(int userId, CancellationToken cancellationToken)
    {
        var syncPoints = await context.KoboSyncPoints
            .Where(sp => sp.UserId == userId)
            .ProjectTo<KoboSyncPointDto>(mapper.ConfigurationProvider)
            .ToListAsync(cancellationToken);

        var profilesByDeviceId = (await context.KoboDeviceProfile
                .Where(p => p.AppUserId == userId)
                .AsNoTracking()
                .ToListAsync(cancellationToken))
            .ToDictionary(p => p.KoboDeviceId);

        foreach (var syncPoint in syncPoints)
        {
            if (profilesByDeviceId.TryGetValue(syncPoint.DeviceId, out var profile))
            {
                syncPoint.Profile = mapper.Map<KoboDeviceProfileDto>(profile);
            }
        }

        return syncPoints;
    }

    public Task DeleteOthersForDeviceId(int syncPointId, string koboDeviceId, CancellationToken cancellationToken)
    {
        return context.KoboSyncPoints
            .Where(sp => sp.Id != syncPointId && sp.KoboDeviceId == koboDeviceId)
            .ExecuteDeleteAsync(cancellationToken);
    }

    public async Task DeleteSyncPointAsync(int userId, int syncPointId, CancellationToken cancellationToken)
    {
        var deviceId = await context.KoboSyncPoints
            .Where(sp => sp.UserId == userId && sp.Id == syncPointId)
            .Select(sp => sp.KoboDeviceId)
            .FirstOrDefaultAsync(cancellationToken);

        // Delete profile first in case a cancellation comes inbetween
        if (!string.IsNullOrEmpty(deviceId))
        {
            await context.KoboDeviceProfile.Where(p => p.AppUserId == userId && p.KoboDeviceId == deviceId)
                .ExecuteDeleteAsync(cancellationToken);
        }

        await context.KoboSyncPoints
            .Where(sp => sp.UserId == userId && sp.Id == syncPointId)
            .ExecuteDeleteAsync(cancellationToken);
    }
}
