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
using Kavita.Database.Extensions.Filters;
using Kavita.Database.Extensions.Filters.v3;
using Kavita.Models.DTOs;
using Kavita.Models.DTOs.Annotations;
using Kavita.Models.DTOs.Filtering.v3;
using Kavita.Models.DTOs.JumpBar;
using Kavita.Models.DTOs.Reader;
using Kavita.Models.Entities.User;
using Microsoft.EntityFrameworkCore;

namespace Kavita.Database.Repositories;


public class AnnotationRepository(DataContext context, IMapper mapper) : IAnnotationRepository
{
    public void Attach(AppUserAnnotation annotation)
    {
        context.AppUserAnnotation.Attach(annotation);
    }

    public void Update(AppUserAnnotation annotation)
    {
        context.AppUserAnnotation.Entry(annotation).State = EntityState.Modified;
    }

    public void Remove(AppUserAnnotation annotation)
    {
        context.AppUserAnnotation.Remove(annotation);
    }

    public void Remove(IEnumerable<AppUserAnnotation> annotations)
    {
        context.AppUserAnnotation.RemoveRange(annotations);
    }

    public async Task<AnnotationDto?> GetAnnotationDto(int id, CancellationToken ct = default)
    {
        return await context.AppUserAnnotation
            .ProjectTo<AnnotationDto>(mapper.ConfigurationProvider)
            .FirstOrDefaultAsync(a => a.Id == id, ct);
    }

    public async Task<AppUserAnnotation?> GetAnnotation(int id, CancellationToken ct = default)
    {
        return await context.AppUserAnnotation
            .FirstOrDefaultAsync(a => a.Id == id, ct);
    }

    public async Task<IList<AppUserAnnotation>> GetAllAnnotations(CancellationToken ct = default)
    {
        return await context.AppUserAnnotation.ToListAsync(ct);
    }

    public async Task<IList<AppUserAnnotation>> GetAnnotations(int userId, IList<int> ids, CancellationToken ct = default)
    {
        var userPreferences = await context.AppUserPreferences.ToListAsync(ct);
        var libraryIds = context.AppUser.GetLibraryIdsForUser(userId);
        var userRating = await context.AppUser.GetUserAgeRestriction(userId, ct: ct);

        return await context.AppUserAnnotation
            .Where(a => ids.Contains(a.Id))
            .RestrictBySocialPreferences(userId, userPreferences)
            .RestrictAgainstAgeRestriction(userRating, userId)
            .Where(a => libraryIds.Contains(a.LibraryId))
            .ToListAsync(ct);
    }

    public async Task<PagedList<AnnotationDto>> GetAnnotationDtos(int userId, FilterV3RequestDto request,
        UserParams userParams, CancellationToken ct = default)
    {
        var sort = request.Filter.Sort;

        var query = (await FilteredAnnotations(userId, request, ct))
            .AsNoTracking()
            .Sort(sort == null ? null : AnnotationFieldKeys.SortsByKey[sort.Field], sort?.IsAscending ?? true)
            .ApplyLimit(request.Filter.Limit)
            .ProjectTo<AnnotationDto>(mapper.ConfigurationProvider);

        return await PagedList<AnnotationDto>.CreateAsync(query, userParams, ct);
    }

    public async Task<int> GetFilterCountAsync(int userId, FilterV3RequestDto request, CancellationToken ct = default)
    {
        return await (await FilteredAnnotations(userId, request, ct)).CountWithLimitAsync(request.Filter.Limit, ct);
    }

    public async Task<List<JumpKeyDto>> GetFilterJumpKeysAsync(int userId, FilterV3RequestDto request, CancellationToken ct = default)
    {
        var sort = request.Filter.Sort;

        return await (await FilteredAnnotations(userId, request, ct))
            .ToJumpKeysAsync(sort == null ? null : AnnotationFieldKeys.SortsByKey[sort.Field], sort?.IsAscending ?? true, request.Filter.Limit, ct);
    }

    /// <summary>
    /// Annotations matching the filter that the user can see. Sort and limit are the caller's job
    /// </summary>
    private async Task<IQueryable<AppUserAnnotation>> FilteredAnnotations(int userId, FilterV3RequestDto request, CancellationToken ct)
    {
        return AnnotationFilterEngine.Apply(await VisibleAnnotations(userId, ct), request, userId);
    }

    public async Task<PagedList<FilterOptionDto>> GetOwnerFilterOptionsAsync(int userId, string? query, IList<int>? ids,
        UserParams userParams, CancellationToken ct = default)
    {
        var visibleOwnerIds = (await VisibleAnnotations(userId, ct)).Select(a => a.AppUserId);
        var lowered = query?.Trim().ToLowerInvariant() ?? string.Empty;

        var owners = context.AppUser
            .Where(u => u.Id == userId || visibleOwnerIds.Contains(u.Id))
            .WhereIf(ids != null, u => EF.Parameter(ids!).Contains(u.Id))
            .WhereIf(ids == null && lowered.Length > 0, u => u.UserName!.ToLower().Contains(lowered))
            .OrderBy(u => u.UserName)
            .ThenBy(u => u.Id)
            .Select(u => new FilterOptionDto(u.Id.ToString(), u.UserName!));

        return await PagedList<FilterOptionDto>.CreateAsync(owners, userParams, ct);
    }

    public async Task<PagedList<FilterOptionDto>> GetSeriesFilterOptionsAsync(int userId, string? query, IList<int>? ids,
        UserParams userParams, CancellationToken ct = default)
    {
        var annotatedSeriesIds = (await VisibleAnnotations(userId, ct)).Select(a => a.SeriesId);
        var normalized = query.ToNormalized();

        var series = context.Series
            .Where(s => annotatedSeriesIds.Contains(s.Id))
            .WhereIf(ids != null, s => EF.Parameter(ids!).Contains(s.Id))
            .WhereIf(ids == null && normalized.Length > 0, s => s.NormalizedName.Contains(normalized))
            .OrderBy(s => s.SortName)
            .ThenBy(s => s.Id)
            .Select(s => new FilterOptionDto(s.Id.ToString(), s.Name));

        return await PagedList<FilterOptionDto>.CreateAsync(series, userParams, ct);
    }

    public async Task<List<SeriesDto>> GetSeriesWithAnnotations(int userId, CancellationToken ct = default)
    {
        var userPreferences = await context.AppUserPreferences.ToListAsync(ct);

        var libraryIds = context.AppUser.GetLibraryIdsForUser(userId);
        var userRating = await context.AppUser.GetUserAgeRestriction(userId, ct: ct);

        var seriesIdsWithAnnotations = await context.AppUserAnnotation
            .RestrictBySocialPreferences(userId, userPreferences)
            .Select(a => a.SeriesId)
            .ToListAsync(ct);

        return await context.Series
            .Where(s => libraryIds.Contains(s.LibraryId) && seriesIdsWithAnnotations.Contains(s.Id))
            .RestrictAgainstAgeRestriction(userRating)
            .ProjectTo<SeriesDto>(mapper.ConfigurationProvider)
            .ToListAsync(ct);

    }

    /// <summary>
    /// Annotations in the user's libraries, from users who share with them, within their age rating (their own always pass the age check)
    /// </summary>
    private async Task<IQueryable<AppUserAnnotation>> VisibleAnnotations(int userId, CancellationToken ct)
    {
        var userLibraries = context.Library.GetUserLibraries(userId);
        var userPreferences = await context.AppUserPreferences.ToListAsync(ct);
        var userRating = await context.AppUser.GetUserAgeRestriction(userId, ct: ct);
        var librarySeriesIds = context.Series
            .Where(s => userLibraries.Contains(s.LibraryId))
            .Select(s => s.Id);

        return context.AppUserAnnotation
            .Where(a => librarySeriesIds.Contains(a.SeriesId))
            .RestrictBySocialPreferences(userId, userPreferences)
            .RestrictAgainstAgeRestriction(userRating, userId);
    }

    public async Task<IList<FullAnnotationDto>> GetFullAnnotations(int userId, IList<int> annotationIds,
        CancellationToken ct = default)
    {
        var userPreferences = await context.AppUserPreferences.ToListAsync(ct);
        var libraryIds = context.AppUser.GetLibraryIdsForUser(userId);
        var userRating = await context.AppUser.GetUserAgeRestriction(userId, ct: ct);

        return await context.AppUserAnnotation
            .AsNoTracking()
            .Where(a => annotationIds.Contains(a.Id))
            .RestrictBySocialPreferences(userId, userPreferences)
            .RestrictAgainstAgeRestriction(userRating, userId)
            .Where(a => libraryIds.Contains(a.LibraryId))
            .ProjectTo<FullAnnotationDto>(mapper.ConfigurationProvider)
            .OrderFullAnnotation()
            .ToListAsync(ct);
    }

    /// <summary>
    /// This does not track!
    /// </summary>
    /// <param name="userId"></param>
    /// <param name="ct"></param>
    /// <returns></returns>
    public async Task<IList<FullAnnotationDto>> GetFullAnnotationsByUserIdAsync(int userId, CancellationToken ct = default)
    {
        var userPreferences = await context.AppUserPreferences.ToListAsync(ct);
        var libraryIds = context.AppUser.GetLibraryIdsForUser(userId);
        var userRating = await context.AppUser.GetUserAgeRestriction(userId, ct: ct);

        return await context.AppUserAnnotation
            .RestrictBySocialPreferences(userId, userPreferences)
            .RestrictAgainstAgeRestriction(userRating, userId)
            .Where(a => libraryIds.Contains(a.LibraryId))
            .ProjectTo<FullAnnotationDto>(mapper.ConfigurationProvider)
            .OrderFullAnnotation()
            .ToListAsync(ct);
    }
}
