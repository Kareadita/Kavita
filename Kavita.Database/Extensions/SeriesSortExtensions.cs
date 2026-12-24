using System;
using System.Linq;
using Kavita.Models.DTOs.Filtering;
using Kavita.Models.DTOs.Filtering.v2.SortFields;
using Kavita.Models.DTOs.Filtering.v2.SortOptions;
using Kavita.Models.Entities;

namespace Kavita.Database.Extensions;

public static class SeriesSortExtensions
{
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
            SeriesSortField.Random => query.OrderByRandom(s => s.Id, seed),
            SeriesSortField.UnreadChapterCount => query.DoOrderBy(s => s.Volumes.Sum(
                v => v.Chapters.Count(
                    c => c.UserProgress.Where(p => p.AppUserId == userId)
                        .Select(p => p.PagesRead).FirstOrDefault() == 0
                )), sortOptions),
            _ => query.DoOrderBy(s => s.SortName.ToLower(), sortOptions),
        };

        if (sortOptions.SortField == SeriesSortField.Random) return ordered;

        // Ties (same release year, unrated) otherwise come back in any order, so a page boundary can repeat or skip a series
        return ordered.ThenBy(s => s.SortName.ToLower()).ThenBy(s => s.Id);
    }
}
