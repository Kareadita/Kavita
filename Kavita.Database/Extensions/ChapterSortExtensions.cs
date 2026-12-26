using System;
using System.Collections.Generic;
using System.Linq;
using System.Linq.Expressions;
using System.Threading;
using System.Threading.Tasks;
using Kavita.Models.DTOs.Filtering.v3;
using Kavita.Models.DTOs.JumpBar;
using Kavita.Models.Entities;

namespace Kavita.Database.Extensions;

public static class ChapterSortExtensions
{
    private static readonly float[] PageSteps = [0, 20, 30, 50, 100, 150, 200, 250, 300, 500];
    private static readonly float[] HourSteps = [0, 0.5f, 1, 2, 3, 5, 10, 20];

    /// <summary>
    /// Orders chapters by the sort field, then by series and chapter order. Null sorts by <see cref="ChapterSortField.Number"/>
    /// </summary>
    /// <param name="readingListId">The list <see cref="ChapterSortField.ReadingListOrder"/> follows</param>
    /// <param name="seed">Makes <see cref="ChapterSortField.Random"/> give the same order every time</param>
    public static IQueryable<Chapter> Sort(this IQueryable<Chapter> query, int userId, ChapterSortField? field, bool isAscending = true,
        int? readingListId = null, int? seed = null)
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
            ChapterSortField.LastModified => query.OrderByDirection(c => c.LastModified, isAscending),
            ChapterSortField.TimeToRead => query.OrderByDirection(c => c.AvgHoursToRead, isAscending),
            ChapterSortField.WordCount => query.OrderByDirection(c => c.WordCount, isAscending),
            ChapterSortField.AverageRating => query.OrderByDirection(c => c.AverageExternalRating, isAscending),
            ChapterSortField.CommunityRating => query
                .OrderBy(c => !c.Ratings.Any(r => r.HasBeenRated))
                .ThenByDirection(c => c.Ratings.Where(r => r.HasBeenRated).Average(r => (float?) r.Rating), isAscending),
            ChapterSortField.Random => query.OrderByRandom(c => c.Id, seed),
            ChapterSortField.ReadingListOrder when readingListId != null => query.OrderByDirection(c => c.ReadingListItems
                .Where(i => i.ReadingListId == readingListId)
                .Select(i => (int?) i.Order)
                .FirstOrDefault(), isAscending),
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

    /// <summary>
    /// The jump bar for the same list as <see cref="Sort"/>. Each sort groups by exactly the value it orders by, or the positions are wrong
    /// </summary>
    /// <returns>Empty when there is nothing to group by</returns>
    public static async Task<List<JumpKeyDto>> ToJumpKeysAsync(this IQueryable<Chapter> query, int userId, ChapterSortField field,
        bool isAscending, int limit, CancellationToken ct = default)
    {
        return field switch
        {
            ChapterSortField.Number => await query.Select(c => c.Volume.Series.SortName).ToJumpKeysAsync(isAscending, limit, ct),
            ChapterSortField.ReleaseDate => await query.Select(c => (DateTime?) c.ReleaseDate).ToJumpKeysAsync(isAscending, limit, ct: ct),
            ChapterSortField.DateAdded => await query.Select(c => (DateTime?) c.Created).ToJumpKeysAsync(isAscending, limit, ct: ct),
            ChapterSortField.ReadLast => await query
                .Select(c => c.UserProgress.Where(p => p.AppUserId == userId).Max(p => (DateTime?) p.LastModified))
                .ToJumpKeysAsync(isAscending, limit, ct: ct),
            ChapterSortField.UserRating => await query
                .Select(c => c.Ratings.Where(r => r.AppUserId == userId && r.HasBeenRated).Max(r => (float?) r.Rating))
                .ToJumpKeysAsync(JumpKeyExtensions.RatingSteps, isAscending, limit, ct: ct),
            ChapterSortField.Pages => await query.Select(c => (float?) c.Pages).ToJumpKeysAsync(PageSteps, isAscending, limit, ct: ct),
            ChapterSortField.LastModified => await query.Select(c => (DateTime?) c.LastModified).ToJumpKeysAsync(isAscending, limit, ct: ct),
            ChapterSortField.TimeToRead => await query.Select(c => (float?) c.AvgHoursToRead).ToJumpKeysAsync(HourSteps, isAscending, limit, ct: ct),
            // Comics have no words
            ChapterSortField.WordCount => await query.Select(c => c.WordCount > 0 ? (float?) c.WordCount : null)
                .ToJumpKeysAsync(JumpKeyExtensions.WordSteps, isAscending, limit, ct: ct),
            ChapterSortField.AverageRating => await query.Select(c => c.AverageExternalRating > 0 ? (float?) c.AverageExternalRating : null)
                .ToJumpKeysAsync(JumpKeyExtensions.ExternalRatingSteps, isAscending, limit, ct: ct),
            ChapterSortField.CommunityRating => await query
                .Select(c => c.Ratings.Where(r => r.HasBeenRated).Average(r => (float?) r.Rating))
                .ToJumpKeysAsync(JumpKeyExtensions.RatingSteps, isAscending, limit, isMissingLast: true, ct),
            ChapterSortField.Random or ChapterSortField.ReadingListOrder => [],
            _ => throw new ArgumentOutOfRangeException(nameof(field), field, null),
        };
    }
}
