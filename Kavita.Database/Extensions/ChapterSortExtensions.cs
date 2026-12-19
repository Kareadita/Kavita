using System;
using System.Linq;
using System.Linq.Expressions;
using Kavita.Models.DTOs.Filtering.v3;
using Kavita.Models.Entities;
using Microsoft.EntityFrameworkCore;

namespace Kavita.Database.Extensions;

public static class ChapterSortExtensions
{
    /// <summary>
    /// Orders chapters by the sort field, then by series and chapter order. Null sorts by <see cref="ChapterSortField.Number"/>
    /// </summary>
    public static IQueryable<Chapter> Sort(this IQueryable<Chapter> query, int userId, ChapterSortField? field, bool isAscending = true)
    {
        if (field is null or ChapterSortField.Number)
        {
            return isAscending
                ? query.OrderBy(c => c.Volume.Series.SortName.ToLower()).ThenBy(c => c.Volume.MinNumber)
                    .ThenBy(c => c.SortOrder).ThenBy(c => c.Id)
                : query.OrderByDescending(c => c.Volume.Series.SortName.ToLower()).ThenByDescending(c => c.Volume.MinNumber)
                    .ThenByDescending(c => c.SortOrder).ThenByDescending(c => c.Id);
        }

        var ordered = field switch
        {
            ChapterSortField.ReleaseDate => query.OrderByDirection(c => c.ReleaseDate, isAscending),
            ChapterSortField.DateAdded => query.OrderByDirection(c => c.Created, isAscending),
            ChapterSortField.ReadLast => query.OrderByDirection(c => c.UserProgress
                .Where(p => p.AppUserId == userId)
                .Max(p => (DateTime?) p.LastModified), isAscending),
            ChapterSortField.UserRating => query.OrderByDirection(c => c.Ratings
                .Where(r => r.AppUserId == userId && r.HasBeenRated)
                .Max(r => (float?) r.Rating), isAscending),
            ChapterSortField.Pages => query.OrderByDirection(c => c.Pages, isAscending),
            ChapterSortField.Random => query.OrderBy(c => EF.Functions.Random()),
            _ => throw new ArgumentOutOfRangeException(nameof(field), field, null),
        };

        if (field == ChapterSortField.Random) return ordered;

        // Chapters paged one at a time tie often (same release date, unrated), and ties can repeat or skip across a page boundary
        return ordered
            .ThenBy(c => c.Volume.Series.SortName.ToLower())
            .ThenBy(c => c.Volume.MinNumber)
            .ThenBy(c => c.SortOrder)
            .ThenBy(c => c.Id);
    }

    private static IOrderedQueryable<Chapter> OrderByDirection<TKey>(this IQueryable<Chapter> query,
        Expression<Func<Chapter, TKey>> key, bool isAscending)
    {
        return isAscending ? query.OrderBy(key) : query.OrderByDescending(key);
    }
}
