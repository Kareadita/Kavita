using System;
using System.Collections.Generic;
using System.Linq;
using System.Linq.Expressions;
using Kavita.Models.DTOs.Filtering.v2;
using Kavita.Models.Entities.Enums;
using Kavita.Models.Entities.Person;
using Microsoft.EntityFrameworkCore;
using static Kavita.Database.Extensions.Filters.FilterQueryBuilder;

namespace Kavita.Database.Extensions.Filters;

/// <summary>
/// Person conditions. Each looks only at credits on <c>visibleSeriesIds</c>, the series the user can open within their age rating
/// </summary>
public static class PersonFilter
{
    public static Expression<Func<Person, bool>>? HasName(FilterComparison comparison, string name)
    {
        if (string.IsNullOrEmpty(name)) return null;

        return CompareText<Person>(p => p.Name, comparison, name);
    }

    public static Expression<Func<Person, bool>>? HasRole(FilterComparison comparison, IList<PersonRole> roles, IQueryable<int> visibleSeriesIds)
    {
        if (roles.Count == 0) return null;

        return comparison switch
        {
            FilterComparison.Equal or FilterComparison.Contains => p =>
                p.SeriesMetadataPeople.Any(smp => EF.Parameter(roles).Contains(smp.Role) && visibleSeriesIds.Contains(smp.SeriesMetadata.SeriesId)) ||
                p.ChapterPeople.Any(cp => EF.Parameter(roles).Contains(cp.Role) && visibleSeriesIds.Contains(cp.Chapter.Volume.SeriesId)),
            FilterComparison.NotEqual or FilterComparison.NotContains => p =>
                !p.SeriesMetadataPeople.Any(smp => EF.Parameter(roles).Contains(smp.Role) && visibleSeriesIds.Contains(smp.SeriesMetadata.SeriesId)) &&
                !p.ChapterPeople.Any(cp => EF.Parameter(roles).Contains(cp.Role) && visibleSeriesIds.Contains(cp.Chapter.Volume.SeriesId)),
            FilterComparison.MustContains => AllOf<Person, PersonRole>(roles, role => p =>
                p.SeriesMetadataPeople.Any(smp => smp.Role == role && visibleSeriesIds.Contains(smp.SeriesMetadata.SeriesId)) ||
                p.ChapterPeople.Any(cp => cp.Role == role && visibleSeriesIds.Contains(cp.Chapter.Volume.SeriesId))),
            _ => throw new ArgumentOutOfRangeException(nameof(comparison), comparison, null),
        };
    }

    public static Expression<Func<Person, bool>> HasSeriesCount(FilterComparison comparison, float count, IQueryable<int> visibleSeriesIds)
    {
        return CompareNumber<Person>(p => p.SeriesMetadataPeople
            .Where(smp => visibleSeriesIds.Contains(smp.SeriesMetadata.SeriesId))
            .Select(smp => smp.SeriesMetadata.SeriesId)
            .Distinct()
            .Count(), comparison, count);
    }

    public static Expression<Func<Person, bool>> HasChapterCount(FilterComparison comparison, float count, IQueryable<int> visibleSeriesIds)
    {
        return CompareNumber<Person>(p => p.ChapterPeople
            .Where(cp => visibleSeriesIds.Contains(cp.Chapter.Volume.SeriesId))
            .Select(cp => cp.ChapterId)
            .Distinct()
            .Count(), comparison, count);
    }

    public static Expression<Func<Person, bool>>? HasLibrary(FilterComparison comparison, IList<int> libraryIds, IQueryable<int> visibleSeriesIds)
    {
        if (libraryIds.Count == 0) return null;

        return comparison switch
        {
            FilterComparison.Equal or FilterComparison.Contains => p =>
                p.SeriesMetadataPeople.Any(smp => EF.Parameter(libraryIds).Contains(smp.SeriesMetadata.Series.LibraryId) && visibleSeriesIds.Contains(smp.SeriesMetadata.SeriesId)) ||
                p.ChapterPeople.Any(cp => EF.Parameter(libraryIds).Contains(cp.Chapter.Volume.Series.LibraryId) && visibleSeriesIds.Contains(cp.Chapter.Volume.SeriesId)),
            FilterComparison.NotEqual or FilterComparison.NotContains => p =>
                !p.SeriesMetadataPeople.Any(smp => EF.Parameter(libraryIds).Contains(smp.SeriesMetadata.Series.LibraryId) && visibleSeriesIds.Contains(smp.SeriesMetadata.SeriesId)) &&
                !p.ChapterPeople.Any(cp => EF.Parameter(libraryIds).Contains(cp.Chapter.Volume.Series.LibraryId) && visibleSeriesIds.Contains(cp.Chapter.Volume.SeriesId)),
            FilterComparison.MustContains => AllOf<Person, int>(libraryIds, libraryId => p =>
                p.SeriesMetadataPeople.Any(smp => smp.SeriesMetadata.Series.LibraryId == libraryId && visibleSeriesIds.Contains(smp.SeriesMetadata.SeriesId)) ||
                p.ChapterPeople.Any(cp => cp.Chapter.Volume.Series.LibraryId == libraryId && visibleSeriesIds.Contains(cp.Chapter.Volume.SeriesId))),
            _ => throw new ArgumentOutOfRangeException(nameof(comparison), comparison, null),
        };
    }
}
