using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using AutoMapper;
using AutoMapper.QueryableExtensions;
using Kavita.API.Repositories;
using Kavita.Common.Extensions;
using Kavita.Common.Helpers;
using Kavita.Database.Extensions;
using Kavita.Models.DTOs.Collection;
using Kavita.Models.DTOs.Filtering.v3;
using Kavita.Models.DTOs.Theme;
using Kavita.Models.Entities;
using Kavita.Models.Entities.Enums;
using Kavita.Models.Entities.User;
using Kavita.Models.Extensions;
using Microsoft.EntityFrameworkCore;

namespace Kavita.Database.Repositories;



public class CollectionTagRepository(DataContext context, IMapper mapper) : ICollectionTagRepository
{
    public void Remove(AppUserCollection tag)
    {
        context.AppUserCollection.Remove(tag);
    }

    public void Update(AppUserCollection tag)
    {
        context.Entry(tag).State = EntityState.Modified;
    }

    /// <summary>
    /// Removes any collection tags without any series
    /// </summary>
    /// <param name="ct"></param>
    public async Task<int> RemoveCollectionsWithoutSeries(CancellationToken ct = default)
    {
        return await context.AppUserCollection
            .Where(c => c.Items.Count == 0)
            .ExecuteDeleteAsync(ct);
    }

    public async Task<IEnumerable<AppUserCollection>> GetAllCollectionsAsync(
        CollectionIncludes includes = CollectionIncludes.None, CancellationToken ct = default)
    {
        return await context.AppUserCollection
            .OrderBy(c => c.NormalizedTitle)
            .Includes(includes)
            .ToListAsync(ct);
    }

    public async Task<IEnumerable<AppUserCollectionDto>> GetCollectionDtosAsync(int userId,
        bool includePromoted = false, bool sortByLastModified = false, CancellationToken ct = default)
    {
        var ageRating = await context.AppUser.GetUserAgeRestriction(userId, ct: ct);
        var query = context.AppUserCollection
            .Where(uc => uc.AppUserId == userId || (includePromoted && uc.Promoted))
            .RestrictAgainstAgeRestriction(ageRating);

        query = sortByLastModified ? query.OrderByDescending(l => l.LastModified) : query.OrderBy(l => l.Title.ToUpper());

        var finalQuery = query
            .ProjectTo<AppUserCollectionDto>(mapper.ConfigurationProvider)
            .ToListAsync(ct);

        return await finalQuery;
    }

    public async Task<AppUserCollectionDto?> GetCollectionDtoAsync(int collectionId, int userId, CancellationToken ct = default)
    {
        var ageRating = await context.AppUser.GetUserAgeRestriction(userId, ct: ct);
        return await context.AppUserCollection
            .Where(uc => (uc.AppUserId == userId || uc.Promoted) && uc.Id == collectionId)
            .RestrictAgainstAgeRestriction(ageRating)
            .OrderBy(uc => uc.Title)
            .ProjectTo<AppUserCollectionDto>(mapper.ConfigurationProvider)
            .FirstOrDefaultAsync(ct);
    }

    public async Task<PagedList<FilterOptionDto>> GetFilterOptionsAsync(int userId, string? query, IList<int>? ids, UserParams userParams,
        CancellationToken ct = default)
    {
        var visibleSeriesIds = await context.GetVisibleSeriesIds(userId, ct);
        var normalized = query.ToNormalized();

        var collections = context.AppUserCollection
            .Where(c => c.Promoted || c.AppUserId == userId) // TODO: Refactor this into a CanSeeCollection(userId) extension
            .Where(c => c.Items.Any(s => visibleSeriesIds.Contains(s.Id)))
            .WhereIf(ids != null, c => EF.Parameter(ids!).Contains(c.Id))
            .WhereIf(ids == null && normalized.Length > 0, c => c.NormalizedTitle.Contains(normalized))
            .OrderBy(c => c.NormalizedTitle)
            .ThenBy(c => c.Id)
            .Select(c => new FilterOptionDto(c.Id.ToString(), c.Title));

        return await PagedList<FilterOptionDto>.CreateAsync(collections, userParams, ct);
    }

    public async Task<PagedList<AppUserCollectionDto>> GetCollectionDtosPagedAsync(int userId, UserParams userParams,
        bool includePromoted = false, CancellationToken ct = default)
    {
        var ageRating = await context.AppUser.GetUserAgeRestriction(userId, ct: ct);
        var collections = context.AppUserCollection
            .Where(uc => uc.AppUserId == userId || (includePromoted && uc.Promoted))
            .RestrictAgainstAgeRestriction(ageRating)
            .OrderBy(uc => uc.Title)
            .ProjectTo<AppUserCollectionDto>(mapper.ConfigurationProvider);

        return await PagedList<AppUserCollectionDto>.CreateAsync(collections, userParams, ct);
    }

    public async Task<IEnumerable<AppUserCollectionDto>> GetCollectionDtosBySeriesAsync(int userId, int seriesId,
        bool includePromoted = false, CancellationToken ct = default)
    {
        var ageRating = await context.AppUser.GetUserAgeRestriction(userId, ct: ct);
        return await context.AppUserCollection
            .Where(uc => uc.AppUserId == userId || (includePromoted && uc.Promoted))
            .Where(uc => uc.Items.Any(s => s.Id == seriesId))
            .RestrictAgainstAgeRestriction(ageRating)
            .OrderBy(uc => uc.Title)
            .ProjectTo<AppUserCollectionDto>(mapper.ConfigurationProvider)
            .ToListAsync(ct);
    }

    public async Task<string?> GetCoverImageAsync(int collectionTagId, CancellationToken ct = default)
    {
        return await context.AppUserCollection
            .Where(c => c.Id == collectionTagId)
            .Select(c => c.CoverImageFile!.FileName)
            .SingleOrDefaultAsync(ct);
    }

    /// <summary>
    /// If any tag exists for that given user's collections
    /// </summary>
    /// <param name="title"></param>
    /// <param name="userId"></param>
    /// <param name="ct"></param>
    /// <returns></returns>
    public async Task<bool> CollectionExists(string title, int userId, CancellationToken ct = default)
    {
        var normalized = title.ToNormalized();
        return await context.AppUserCollection
            .Where(uc => uc.AppUserId == userId)
            .AnyAsync(x => x.NormalizedTitle != null && x.NormalizedTitle.Equals(normalized), ct);
    }

    public async Task<IList<ImageFile>> GetItemCoverFilesAsync(int collectionId, CancellationToken ct = default)
    {
        return await context.AppUserCollection
            .AsNoTracking()
            .Where(c => c.Id == collectionId)
            .SelectMany(c => c.Items.Where(s => s.CoverImageFile != null).Select(s => s.CoverImageFile!))
            .ToListAsync(ct);
    }

    public async Task<IList<int>> GetCompositeCoverIdsAsync(bool onlyMissing, CancellationToken ct = default)
    {
        return await context.AppUserCollection
            .Where(c => !c.CoverImageLocked)
            .Where(c => (c.CoverImageFileId == null && c.Items.Any(i => i.CoverImageFile != null))
                        || (!onlyMissing && c.CoverImageFile!.Origin == ImageOrigin.Composite))
            .Select(c => c.Id)
            .ToListAsync(ct);
    }

    public async Task<IList<AppUserCollection>> GetCollectionsForUserAsync(int userId, bool includePromoted,
        CollectionIncludes includes = CollectionIncludes.None, CancellationToken ct = default)
    {
        return await context.AppUserCollection
            .Where(c => c.AppUserId == userId || (includePromoted && c.Promoted))
            .Includes(includes)
            .ToListAsync(ct);
    }

    public async Task UpdateCollectionAgeRating(AppUserCollection tag, CancellationToken ct = default)
    {
        var maxAgeRating = await context.AppUserCollection
            .Where(t => t.Id == tag.Id)
            .SelectMany(uc => uc.Items.Select(s => s.Metadata))
            .Select(sm => sm.AgeRating)
            .ToListAsync(ct);


        tag.AgeRating = maxAgeRating.Count != 0 ? maxAgeRating.Max() : AgeRating.Unknown;
        await context.SaveChangesAsync(ct);
    }

    public async Task<IEnumerable<AppUserCollection>> GetCollectionsByIds(IEnumerable<int> tags,
        CollectionIncludes includes = CollectionIncludes.None, CancellationToken ct = default)
    {
        return await context.AppUserCollection
            .Where(c => tags.Contains(c.Id))
            .Includes(includes)
            .AsSplitQuery()
            .ToListAsync(ct);
    }

    public async Task<IList<AppUserCollection>> GetAllCollectionsForSyncing(DateTime expirationTime,
        CancellationToken ct = default)
    {
        return await context.AppUserCollection
            .Where(c => c.Source == ScrobbleProvider.Mal)
            .Where(c => c.LastSyncUtc <= expirationTime)
            .Include(c => c.Items)
            .AsSplitQuery()
            .ToListAsync(ct);
    }

    public async Task<ColorScapeDto?> GetColorScapeAsync(int collectionId, CancellationToken ct = default)
    {
        return await context.AppUserCollection
            .Where(s => s.Id == collectionId && s.CoverImageFileId != null)
            .Select(s => new ColorScapeDto(s.CoverImageFile!.PrimaryColor, s.CoverImageFile.SecondaryColor))
            .FirstOrDefaultAsync(ct);
    }

    public async Task<AppUserCollection?> GetCollectionAsync(int tagId,
        CollectionIncludes includes = CollectionIncludes.None, CancellationToken ct = default)
    {
        return await context.AppUserCollection
            .Where(c => c.Id == tagId)
            .Includes(includes)
            .AsSplitQuery()
            .SingleOrDefaultAsync(ct);
    }

    private async Task<AgeRestriction> GetUserAgeRestriction(int userId, CancellationToken ct = default)
    {
        return await context.AppUser
            .AsNoTracking()
            .Where(u => u.Id == userId)
            .Select(u =>
                new AgeRestriction(){
                    AgeRating = u.AgeRestriction,
                    IncludeUnknowns = u.AgeRestrictionIncludeUnknowns
                })
            .SingleAsync(ct);
    }

    public async Task<IEnumerable<AppUserCollectionDto>> SearchTagDtosAsync(string searchQuery, int userId, CancellationToken ct = default)
    {
        var userRating = await GetUserAgeRestriction(userId, ct);
        return await context.AppUserCollection
            .Search(searchQuery, userId, userRating)
            .ProjectTo<AppUserCollectionDto>(mapper.ConfigurationProvider)
            .ToListAsync(ct);
    }
}
