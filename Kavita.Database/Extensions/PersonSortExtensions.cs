using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Kavita.Models.DTOs.Filtering.v2.SortFields;
using Kavita.Models.DTOs.JumpBar;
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

    /// <summary>
    /// The jump bar for the same list as <see cref="Sort"/>. Each sort groups by exactly the value it orders by, or the positions are wrong
    /// </summary>
    public static async Task<List<JumpKeyDto>> ToJumpKeysAsync(this IQueryable<BrowsePersonDto> query, PersonSortField? field,
        bool isAscending, int limit, CancellationToken ct = default)
    {
        return field switch
        {
            null or PersonSortField.Name => await query.Select(p => p.Name).ToJumpKeysAsync(isAscending, limit, ct),
            PersonSortField.SeriesCount => await query.Select(p => (float?) p.SeriesCount)
                .ToJumpKeysAsync(JumpKeyExtensions.CountSteps, isAscending, limit, ct: ct),
            PersonSortField.ChapterCount => await query.Select(p => (float?) p.ChapterCount)
                .ToJumpKeysAsync(JumpKeyExtensions.CountSteps, isAscending, limit, ct: ct),
            _ => throw new ArgumentOutOfRangeException(nameof(field), field, null),
        };
    }
}
