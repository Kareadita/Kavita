using System;
using System.Collections.Generic;
using System.Linq;
using System.Linq.Expressions;
using Kavita.Common.Extensions;
using Kavita.Models.DTOs.Filtering.v2;
using Kavita.Models.Entities;
using Kavita.Models.Entities.Enums;
using Kavita.Models.Entities.Person;
using Kavita.Models.Entities.Progress;
using Microsoft.EntityFrameworkCore;
using static Kavita.Database.Extensions.Filters.FilterQueryBuilder;

namespace Kavita.Database.Extensions.Filters;

/// <summary>
/// The v3 Chapter filter rules. Each returns the condition a chapter must meet, or null when it filters nothing
/// </summary>
/// <remarks>
/// Lists from a request go through <c>EF.Parameter</c>, which sends them as one JSON parameter. A plain Contains adds one per
/// value and fails over SQLite's limit of 32,766
/// </remarks>
public static class ChapterFilter
{
    /// <summary>
    /// Compares by day, see <see cref="FilterQueryBuilder.CompareDay{TEntity}"/>
    /// </summary>
    public static Expression<Func<Chapter, bool>>? HasDate(Expression<Func<Chapter, DateTime?>> column, FilterComparison comparison, DateTime? value)
    {
        if (comparison is FilterComparison.IsEmpty or FilterComparison.IsNotEmpty)
        {
            var unset = DateTime.MinValue;
            Expression<Func<DateTime?, bool>> empty = comparison == FilterComparison.IsEmpty
                ? d => d == null || d == unset
                : d => d != null && d != unset;
            return Compose(column, empty);
        }

        if (value == null) return null;

        return CompareDay(column, comparison, value.Value);
    }

    public static Expression<Func<Chapter, bool>>? HasLanguage(FilterComparison comparison, IList<string> languages)
    {
        if (languages.Count == 0 && comparison is not (FilterComparison.IsEmpty or FilterComparison.IsNotEmpty)) return null;

        return comparison switch
        {
            FilterComparison.Equal => c => c.Language == languages[0],
            FilterComparison.NotEqual => c => c.Language != languages[0],
            FilterComparison.Contains => c => EF.Parameter(languages).Contains(c.Language),
            FilterComparison.NotContains => c => !EF.Parameter(languages).Contains(c.Language),
            FilterComparison.Matches => c => EF.Functions.Like(c.Language, languages[0] + "%"),
            FilterComparison.IsEmpty => c => c.Language == null || c.Language == string.Empty,
            FilterComparison.IsNotEmpty => c => c.Language != null && c.Language != string.Empty,
            _ => throw new ArgumentOutOfRangeException(nameof(comparison), comparison, null),
        };
    }

    /// <param name="role">Null for a credit in any role</param>
    public static Expression<Func<Chapter, bool>>? HasPeople(FilterComparison comparison, IList<int> people, PersonRole? role,
        IQueryable<ChapterPeople> credits)
    {
        if (people.Count == 0 && comparison is not (FilterComparison.IsEmpty or FilterComparison.IsNotEmpty)) return null;

        var creditedIds = credits
            .Where(p => (role == null || p.Role == role) && EF.Parameter(people).Contains(p.PersonId))
            .Select(p => p.ChapterId);

        return comparison switch
        {
            FilterComparison.Equal or FilterComparison.Contains => c => creditedIds.Contains(c.Id),
            FilterComparison.NotEqual or FilterComparison.NotContains => c => !creditedIds.Contains(c.Id),
            FilterComparison.MustContains => AllOf<Chapter, int>(people, id =>
            {
                var personIds = credits.Where(p => (role == null || p.Role == role) && p.PersonId == id).Select(p => p.ChapterId);
                return c => personIds.Contains(c.Id);
            }),
            FilterComparison.IsEmpty => c => !c.People.Any(p => role == null || p.Role == role),
            FilterComparison.IsNotEmpty => c => c.People.Any(p => role == null || p.Role == role),
            _ => throw new ArgumentOutOfRangeException(nameof(comparison), comparison, null),
        };
    }

    public static Expression<Func<Chapter, bool>>? HasGenre(FilterComparison comparison, IList<int> genreIds, IQueryable<Genre> genres)
    {
        if (genreIds.Count == 0 && comparison is not (FilterComparison.IsEmpty or FilterComparison.IsNotEmpty)) return null;

        var chapterIds = genres.Where(g => EF.Parameter(genreIds).Contains(g.Id)).SelectMany(g => g.Chapters).Select(c => c.Id);

        return comparison switch
        {
            FilterComparison.Equal or FilterComparison.Contains => c => chapterIds.Contains(c.Id),
            FilterComparison.NotEqual or FilterComparison.NotContains => c => !chapterIds.Contains(c.Id),
            FilterComparison.MustContains => AllOf<Chapter, int>(genreIds, id =>
            {
                var genreChapterIds = genres.Where(g => g.Id == id).SelectMany(g => g.Chapters).Select(c => c.Id);
                return c => genreChapterIds.Contains(c.Id);
            }),
            FilterComparison.IsEmpty => c => !c.Genres.Any(),
            FilterComparison.IsNotEmpty => c => c.Genres.Any(),
            _ => throw new ArgumentOutOfRangeException(nameof(comparison), comparison, null),
        };
    }

    public static Expression<Func<Chapter, bool>>? HasTags(FilterComparison comparison, IList<int> tagIds, IQueryable<Tag> tags)
    {
        if (tagIds.Count == 0 && comparison is not (FilterComparison.IsEmpty or FilterComparison.IsNotEmpty)) return null;

        var chapterIds = tags.Where(t => EF.Parameter(tagIds).Contains(t.Id)).SelectMany(t => t.Chapters).Select(c => c.Id);

        return comparison switch
        {
            FilterComparison.Equal or FilterComparison.Contains => c => chapterIds.Contains(c.Id),
            FilterComparison.NotEqual or FilterComparison.NotContains => c => !chapterIds.Contains(c.Id),
            FilterComparison.MustContains => AllOf<Chapter, int>(tagIds, id =>
            {
                var tagChapterIds = tags.Where(t => t.Id == id).SelectMany(t => t.Chapters).Select(c => c.Id);
                return c => tagChapterIds.Contains(c.Id);
            }),
            FilterComparison.IsEmpty => c => !c.Tags.Any(),
            FilterComparison.IsNotEmpty => c => c.Tags.Any(),
            _ => throw new ArgumentOutOfRangeException(nameof(comparison), comparison, null),
        };
    }

    /// <summary>
    /// Only lists the user owns or that are promoted count. A rule on someone else's private list matches nothing
    /// </summary>
    public static Expression<Func<Chapter, bool>>? HasReadingLists(FilterComparison comparison, IList<int> readingLists, int userId)
    {
        if (readingLists.Count == 0 && comparison is not (FilterComparison.IsEmpty or FilterComparison.IsNotEmpty)) return null;

        return comparison switch
        {
            FilterComparison.Equal or FilterComparison.Contains => c => c.ReadingListItems.Any(i =>
                (i.ReadingList.Promoted || i.ReadingList.AppUserId == userId) && EF.Parameter(readingLists).Contains(i.ReadingListId)),
            FilterComparison.NotEqual or FilterComparison.NotContains => c => !c.ReadingListItems.Any(i =>
                (i.ReadingList.Promoted || i.ReadingList.AppUserId == userId) && EF.Parameter(readingLists).Contains(i.ReadingListId)),
            FilterComparison.MustContains => AllOf<Chapter, int>(readingLists, id => c => c.ReadingListItems.Any(i =>
                (i.ReadingList.Promoted || i.ReadingList.AppUserId == userId) && i.ReadingListId == id)),
            FilterComparison.IsEmpty => c => !c.ReadingListItems.Any(i => i.ReadingList.Promoted || i.ReadingList.AppUserId == userId),
            FilterComparison.IsNotEmpty => c => c.ReadingListItems.Any(i => i.ReadingList.Promoted || i.ReadingList.AppUserId == userId),
            _ => throw new ArgumentOutOfRangeException(nameof(comparison), comparison, null),
        };
    }

    /// <summary>
    /// A rating row with <c>HasBeenRated</c> false (a review with no score) is not a rating
    /// </summary>
    public static Expression<Func<Chapter, bool>> HasRating(FilterComparison comparison, float rating, int userId)
    {
        if (comparison == FilterComparison.IsEmpty)
        {
            return c => !c.Ratings.Any(r => r.AppUserId == userId && r.HasBeenRated);
        }

        Expression<Func<Chapter, bool>> rated = c => c.Ratings.Any(r => r.AppUserId == userId && r.HasBeenRated);
        if (comparison == FilterComparison.IsNotEmpty) return rated;

        return AndAlso(rated, CompareNumber<Chapter>(c => c.Ratings.Where(r => r.AppUserId == userId && r.HasBeenRated).Max(r => r.Rating),
            comparison, Math.Clamp(rating, 0f, 5f)));
    }

    public static Expression<Func<Chapter, bool>> HasAverageRating(FilterComparison comparison, float rating)
    {
        // 0 is fetched with no ratings, so it means none
        return comparison switch
        {
            FilterComparison.IsEmpty => c => c.AverageExternalRating <= 0,
            FilterComparison.IsNotEmpty => c => c.AverageExternalRating > 0,
            _ => AndAlso<Chapter>(c => c.AverageExternalRating > 0, CompareNumber<Chapter>(c => c.AverageExternalRating, comparison, rating)),
        };
    }

    /// <summary>
    /// Percent of the chapter's pages the user has read. A chapter with no pages counts as 0%
    /// </summary>
    /// <remarks>
    /// A chapter without a progress row is at 0%, so only the user's opened chapters are summed: the ones that match when 0%
    /// does not, or the ones to leave out when it does
    /// </remarks>
    public static Expression<Func<Chapter, bool>> HasReadProgress(FilterComparison comparison, float percent, int userId,
        IQueryable<Chapter> chapters, IQueryable<AppUserProgress> progress)
    {
        var matches = CompareNumber<Chapter>(c => c.Pages > 0
            ? c.UserProgress.Where(p => p.AppUserId == userId).Sum(p => p.PagesRead) * 100f / c.Pages
            : 0f, comparison, percent);

        var openedIds = progress.Where(p => p.AppUserId == userId).Select(p => p.ChapterId);
        var opened = chapters.Where(c => openedIds.Contains(c.Id));

        if (UnreadMatches(comparison, percent))
        {
            var leftOutIds = opened.Where(Not(matches)).Select(c => c.Id);
            return c => !leftOutIds.Contains(c.Id);
        }

        var matchingIds = opened.Where(matches).Select(c => c.Id);
        return c => matchingIds.Contains(c.Id);
    }

    private static bool UnreadMatches(FilterComparison comparison, float percent)
    {
        return comparison switch
        {
            FilterComparison.Equal => percent.Is(0f),
            FilterComparison.NotEqual => percent.IsNot(0f),
            FilterComparison.GreaterThan => percent < 0f,
            FilterComparison.GreaterThanEqual => percent <= 0f,
            FilterComparison.LessThan => percent > 0f,
            FilterComparison.LessThanEqual => percent >= 0f,
            _ => throw new ArgumentOutOfRangeException(nameof(comparison), comparison, null),
        };
    }

    public static Expression<Func<Chapter, bool>>? HasReadingDate(FilterComparison comparison, DateTime date, int userId)
    {
        return HasDate(c => c.UserProgress.Where(p => p.AppUserId == userId).Max(p => (DateTime?) p.LastModified), comparison, date);
    }

    /// <summary>
    /// "Read last less than 30 days" is chapters read in the last 30 days, so the comparisons are flipped against the date
    /// </summary>
    public static Expression<Func<Chapter, bool>>? HasReadLast(FilterComparison comparison, int days, int userId)
    {
        if (days == 0) return null;

        var flipped = comparison switch
        {
            FilterComparison.LessThan or FilterComparison.IsBefore => FilterComparison.GreaterThan,
            FilterComparison.LessThanEqual => FilterComparison.GreaterThanEqual,
            FilterComparison.GreaterThan or FilterComparison.IsAfter => FilterComparison.LessThan,
            FilterComparison.GreaterThanEqual => FilterComparison.LessThanEqual,
            _ => comparison,
        };

        return HasReadingDate(flipped, DateTime.Now.AddDays(-days), userId);
    }

    public static Expression<Func<Chapter, bool>> HasBookmark(bool hasBookmark, IQueryable<int> bookmarkedChapterIds)
    {
        return hasBookmark
            ? c => bookmarkedChapterIds.Contains(c.Id)
            : c => !bookmarkedChapterIds.Contains(c.Id);
    }
}
