using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Kavita.Models.DTOs.Filtering;
using Kavita.Models.DTOs.Filtering.v2.SortFields;
using Kavita.Models.DTOs.Filtering.v2.SortOptions;
using Kavita.Models.DTOs.JumpBar;
using Kavita.Models.Entities;

namespace Kavita.Database.Extensions;

public static class SeriesSortExtensions
{
    private static readonly float[] HourSteps = [0, 1, 2, 5, 10, 20, 50, 100];
    private static readonly float[] IssueSteps =[0, 1, 5, 10, 20, 50, 100];
    private static readonly float[] PageSteps = [0, 100, 200, 500, 1_000, 2_000, 5_000, 10_000, 20_000, 50_000];

    /// <summary>
    /// Applies the correct sort based on <see cref="SeriesSortOptionDto"/>
    /// </summary>
    /// <param name="query"></param>
    /// <param name="userId"></param>
    /// <param name="sortOptions"></param>
    /// <param name="seed">Makes <see cref="SeriesSortField.Random"/> give the same order every time</param>
    /// <returns></returns>
    public static IQueryable<Series> Sort(this IQueryable<Series> query, int userId, SeriesSortOptionDto? sortOptions, int? seed = null)
    {
        // If no sort options, default to using SortName
        sortOptions ??= new SeriesSortOptionDto()
        {
            IsAscending = true,
            SortField = SeriesSortField.SortName
        };

        var ordered = sortOptions.SortField switch
        {
            SeriesSortField.CreatedDate => query.DoOrderBy(s => s.Created, sortOptions),
            SeriesSortField.LastModifiedDate => query.DoOrderBy(s => s.LastModified, sortOptions),
            SeriesSortField.LastChapterAdded => query.DoOrderBy(s => s.LastChapterAdded, sortOptions),
            SeriesSortField.TimeToRead => query.DoOrderBy(s => s.AvgHoursToRead, sortOptions),
            SeriesSortField.ReleaseYear => query.DoOrderBy(s => s.Metadata.ReleaseYear, sortOptions),
            SeriesSortField.ReadProgress => query.DoOrderBy(s => s.Progress.Where(p => p.SeriesId == s.Id && p.AppUserId == userId)
                .Select(p => p.LastModifiedUtc)
                .Max(), sortOptions),
            SeriesSortField.AverageRating => query.DoOrderBy(s => s.ExternalSeriesMetadata.AverageExternalRating, sortOptions),
            SeriesSortField.UserRating => query.DoOrderBy(s => s.Ratings.Where(r => r.SeriesId == s.Id && r.AppUserId == userId).Max(r => r.Rating), sortOptions),
            SeriesSortField.CommunityRating => query
                .OrderBy(s => !s.Ratings.Any(r => r.HasBeenRated))
                .ThenDoOrderBy(s => s.Ratings.Where(r => r.HasBeenRated).Average(r => (float?) r.Rating), sortOptions),
            SeriesSortField.MetadataExpires => query
                .OrderBy(s => s.IsBlacklisted || s.ExternalSeriesMetadata == null || s.ExternalSeriesMetadata.ValidUntilUtc <= DateTime.MinValue)
                .ThenDoOrderBy(s => s.ExternalSeriesMetadata.ValidUntilUtc, sortOptions),
            SeriesSortField.Pages => query.DoOrderBy(s => s.Pages, sortOptions),
            SeriesSortField.WordCount => query.DoOrderBy(s => s.WordCount, sortOptions),
            SeriesSortField.Random => query.OrderByRandom(s => s.Id, seed),
            SeriesSortField.UnreadChapterCount => query.DoOrderBy(s => s.Volumes.Sum(
                v => v.Chapters.Count(
                    c => c.UserProgress.Where(p => p.AppUserId == userId)
                        .Select(p => p.PagesRead).FirstOrDefault() == 0
                )), sortOptions),
            SeriesSortField.ChapterCount => query.DoOrderBy(s => s.Volumes.SelectMany(v => v.Chapters).Count(), sortOptions),
            _ => query.DoOrderBy(s => s.SortName.ToLower(), sortOptions),
        };

        if (sortOptions.SortField == SeriesSortField.Random) return ordered;

        // Ties (same release year, unrated) otherwise come back in any order, so a page boundary can repeat or skip a series
        return ordered.ThenBy(s => s.SortName.ToLower()).ThenBy(s => s.Id);
    }

    /// <summary>
    /// The jump bar for the same list as <see cref="Sort"/>. Each sort groups by exactly the value it orders by, or the positions are wrong
    /// </summary>
    /// <returns>Empty when there is nothing to group by</returns>
    public static async Task<List<JumpKeyDto>> ToJumpKeysAsync(this IQueryable<Series> query, int userId, SeriesSortField field,
        bool isAscending, int limit, CancellationToken ct = default)
    {
        return field switch
        {
            SeriesSortField.SortName => await query.Select(s => s.SortName).ToJumpKeysAsync(isAscending, limit, ct),
            SeriesSortField.CreatedDate => await query.Select(s => (DateTime?) s.Created).ToJumpKeysAsync(isAscending, limit, ct: ct),
            SeriesSortField.LastModifiedDate => await query.Select(s => (DateTime?) s.LastModified).ToJumpKeysAsync(isAscending, limit, ct: ct),
            SeriesSortField.LastChapterAdded => await query.Select(s => (DateTime?) s.LastChapterAdded).ToJumpKeysAsync(isAscending, limit, ct: ct),
            SeriesSortField.TimeToRead => await query.Select(s => (float?) s.AvgHoursToRead).ToJumpKeysAsync(HourSteps, isAscending, limit, ct: ct),
            SeriesSortField.ReleaseYear => await query.Select(s => s.Metadata.ReleaseYear).ToJumpKeysAsync(isAscending, limit, ct),
            SeriesSortField.ReadProgress => await query
                .Select(s => s.Progress.Where(p => p.SeriesId == s.Id && p.AppUserId == userId).Max(p => (DateTime?) p.LastModifiedUtc))
                .ToJumpKeysAsync(isAscending, limit, ct: ct),
            // -1 is not set
            SeriesSortField.AverageRating => await query
                .Select(s => s.ExternalSeriesMetadata.AverageExternalRating > 0 ? (float?) s.ExternalSeriesMetadata.AverageExternalRating : null)
                .ToJumpKeysAsync(JumpKeyExtensions.ExternalRatingSteps, isAscending, limit, ct: ct),
            SeriesSortField.UserRating => await query
                .Select(s => s.Ratings.Where(r => r.SeriesId == s.Id && r.AppUserId == userId && r.Rating > 0).Max(r => (float?) r.Rating))
                .ToJumpKeysAsync(JumpKeyExtensions.RatingSteps, isAscending, limit, ct: ct),
            SeriesSortField.CommunityRating => await query
                .Select(s => s.Ratings.Where(r => r.HasBeenRated).Average(r => (float?) r.Rating))
                .ToJumpKeysAsync(JumpKeyExtensions.RatingSteps, isAscending, limit, isMissingLast: true, ct),
            SeriesSortField.MetadataExpires => await query
                .Select(s => s.IsBlacklisted || s.ExternalSeriesMetadata == null ? null : (DateTime?) s.ExternalSeriesMetadata.ValidUntilUtc)
                .ToJumpKeysAsync(isAscending, limit, isMissingLast: true, ct),
            SeriesSortField.UnreadChapterCount => await query
                .Select(s => (float?) s.Volumes.Sum(v => v.Chapters.Count(c => c.UserProgress
                    .Where(p => p.AppUserId == userId)
                    .Select(p => p.PagesRead)
                    .FirstOrDefault() == 0)))
                .ToJumpKeysAsync(IssueSteps, isAscending, limit, ct: ct),
            SeriesSortField.ChapterCount => await query.Select(s => (float?) s.Volumes.SelectMany(v => v.Chapters).Count())
                .ToJumpKeysAsync(IssueSteps, isAscending, limit, ct: ct),
            SeriesSortField.Pages => await query.Select(s => (float?) s.Pages).ToJumpKeysAsync(PageSteps, isAscending, limit, ct: ct),
            // Comics have no words
            SeriesSortField.WordCount => await query.Select(s => s.WordCount > 0 ? (float?) s.WordCount : null)
                .ToJumpKeysAsync(JumpKeyExtensions.WordSteps, isAscending, limit, ct: ct),
            SeriesSortField.Random => [],
            _ => throw new ArgumentOutOfRangeException(nameof(field), field, null),
        };
    }
}
