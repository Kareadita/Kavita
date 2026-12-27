using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Kavita.Models.DTOs.Filtering.v2.SortFields;
using Kavita.Models.DTOs.JumpBar;
using Kavita.Models.Entities.User;

namespace Kavita.Database.Extensions;

public static class AnnotationSortExtensions
{
    /// <summary>
    /// Orders annotations by the sort field, then by id. Null sorts by <see cref="AnnotationSortField.Created"/>
    /// </summary>
    public static IQueryable<AppUserAnnotation> Sort(this IQueryable<AppUserAnnotation> query, AnnotationSortField? field, bool isAscending = true)
    {
        var ordered = field switch
        {
            null or AnnotationSortField.Created => query.OrderByDirection(a => a.CreatedUtc, isAscending),
            AnnotationSortField.Owner => query.OrderByDirection(a => a.AppUser.UserName!.ToLower(), isAscending),
            AnnotationSortField.LastModified => query.OrderByDirection(a => a.LastModifiedUtc, isAscending),
            AnnotationSortField.Color => query.OrderByDirection(a => a.SelectedSlotIndex, isAscending),
            _ => throw new ArgumentOutOfRangeException(nameof(field), field, null),
        };

        return ordered.ThenBy(a => a.Id);
    }

    /// <summary>
    /// The jump bar for the same list as <see cref="Sort"/>. Each sort groups by exactly the value it orders by, or the positions are wrong
    /// </summary>
    /// <returns>Empty when there is nothing to group by</returns>
    public static async Task<List<JumpKeyDto>> ToJumpKeysAsync(this IQueryable<AppUserAnnotation> query, AnnotationSortField? field,
        bool isAscending, int limit, CancellationToken ct = default)
    {
        return field switch
        {
            null or AnnotationSortField.Created => await query.Select(a => (DateTime?) a.CreatedUtc).ToJumpKeysAsync(isAscending, limit, ct: ct),
            AnnotationSortField.Owner => await query.Select(a => a.AppUser.UserName!).ToJumpKeysAsync(isAscending, limit, ct),
            AnnotationSortField.LastModified => await query.Select(a => (DateTime?) a.LastModifiedUtc).ToJumpKeysAsync(isAscending, limit, ct: ct),
            AnnotationSortField.Color => [],
            _ => throw new ArgumentOutOfRangeException(nameof(field), field, null),
        };
    }
}
