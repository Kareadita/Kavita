using System;
using System.Linq;
using Kavita.Models.DTOs.Filtering.v2.SortFields;
using Kavita.Models.DTOs.Metadata.Browse;

namespace Kavita.Database.Extensions;

public static class PersonSortExtensions
{
    /// <summary>
    /// Orders people by the sort field, then by id. Null sorts by <see cref="PersonSortField.Name"/>
    /// </summary>
    /// <remarks>Sorts the projection, so the counts are the ones the card shows</remarks>
    public static IQueryable<BrowsePersonDto> Sort(this IQueryable<BrowsePersonDto> query, PersonSortField? field, bool isAscending = true)
    {
        var ordered = field switch
        {
            null or PersonSortField.Name => query.OrderByDirection(p => p.Name.ToLower(), isAscending),
            PersonSortField.SeriesCount => query.OrderByDirection(p => p.SeriesCount, isAscending),
            PersonSortField.ChapterCount => query.OrderByDirection(p => p.ChapterCount, isAscending),
            _ => throw new ArgumentOutOfRangeException(nameof(field), field, null),
        };

        return ordered.ThenBy(p => p.Id);
    }
}
