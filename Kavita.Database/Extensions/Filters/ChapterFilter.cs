using System;
using System.Collections.Generic;
using System.Linq;
using System.Linq.Expressions;
using Kavita.Models.DTOs.Filtering.v2;
using Kavita.Models.Entities;
using Kavita.Models.Entities.Enums;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Query;

namespace Kavita.Database.Extensions.Filters;

/// <summary>
/// The v3 Chapter filter rules. Each returns the given query itself when it filters nothing
/// </summary>
/// <remarks>
/// Lists from a request go through <c>EF.Parameter</c>, which sends them as one JSON parameter. A plain Contains adds one per
/// value and fails over SQLite's limit of 32,766
/// </remarks>
public static class ChapterFilter
{
    extension(IQueryable<Chapter> queryable)
    {
        public IQueryable<Chapter> HasText(Expression<Func<Chapter, string?>> column, FilterComparison comparison, string value)
        {
            Expression<Func<string?, bool>> predicate = comparison switch
            {
                FilterComparison.Equal => s => s == value,
                FilterComparison.NotEqual => s => s != value,
                FilterComparison.BeginsWith => s => EF.Functions.Like(s, value + "%"),
                FilterComparison.EndsWith => s => EF.Functions.Like(s, "%" + value),
                FilterComparison.Matches => s => EF.Functions.Like(s, "%" + value + "%"),
                FilterComparison.IsEmpty => s => s == null || s == string.Empty,
                FilterComparison.IsNotEmpty => s => s != null && s != string.Empty,
                _ => throw new ArgumentOutOfRangeException(nameof(comparison), comparison, null),
            };

            return queryable.Where(Compose(column, predicate));
        }

        public IQueryable<Chapter> HasNumber(Expression<Func<Chapter, float>> column, FilterComparison comparison, float value)
        {
            return comparison switch
            {
                FilterComparison.Equal => queryable.WhereEqual(column, value),
                FilterComparison.NotEqual => queryable.WhereNotEqual(column, value),
                FilterComparison.GreaterThan => queryable.WhereGreaterThan(column, value),
                FilterComparison.GreaterThanEqual => queryable.WhereGreaterThanOrEqual(column, value),
                FilterComparison.LessThan => queryable.WhereLessThan(column, value),
                FilterComparison.LessThanEqual => queryable.WhereLessThanOrEqual(column, value),
                _ => throw new ArgumentOutOfRangeException(nameof(comparison), comparison, null),
            };
        }

        /// <summary>
        /// Compares by day: "equal 2024-01-05" matches any time that day, "after" starts the next day
        /// </summary>
        /// <param name="column">Null, or <see cref="DateTime.MinValue"/> (an unset date), never matches a comparison</param>
        public IQueryable<Chapter> HasDate(Expression<Func<Chapter, DateTime?>> column, FilterComparison comparison, DateTime? value)
        {
            var unset = DateTime.MinValue;
            if (comparison is FilterComparison.IsEmpty or FilterComparison.IsNotEmpty)
            {
                Expression<Func<DateTime?, bool>> empty = comparison == FilterComparison.IsEmpty
                    ? d => d == null || d == unset
                    : d => d != null && d != unset;
                return queryable.Where(Compose(column, empty));
            }

            if (value == null) return queryable;

            var day = value.Value.Date;
            var nextDay = day.AddDays(1);
            Expression<Func<DateTime?, bool>> predicate = comparison switch
            {
                FilterComparison.Equal => d => d != unset && d >= day && d < nextDay,
                FilterComparison.NotEqual => d => d != unset && (d < day || d >= nextDay),
                FilterComparison.GreaterThan or FilterComparison.IsAfter => d => d != unset && d >= nextDay,
                FilterComparison.GreaterThanEqual => d => d != unset && d >= day,
                FilterComparison.LessThan or FilterComparison.IsBefore => d => d != unset && d < day,
                FilterComparison.LessThanEqual => d => d != unset && d < nextDay,
                _ => throw new ArgumentOutOfRangeException(nameof(comparison), comparison, null),
            };

            return queryable.Where(Compose(column, predicate));
        }

        public IQueryable<Chapter> HasLanguage(FilterComparison comparison, IList<string> languages)
        {
            if (languages.Count == 0 && comparison is not (FilterComparison.IsEmpty or FilterComparison.IsNotEmpty)) return queryable;

            return comparison switch
            {
                FilterComparison.Equal => queryable.Where(c => c.Language == languages[0]),
                FilterComparison.NotEqual => queryable.Where(c => c.Language != languages[0]),
                FilterComparison.Contains => queryable.Where(c => EF.Parameter(languages).Contains(c.Language)),
                FilterComparison.NotContains => queryable.Where(c => !EF.Parameter(languages).Contains(c.Language)),
                FilterComparison.Matches => queryable.Where(c => EF.Functions.Like(c.Language, languages[0] + "%")),
                FilterComparison.IsEmpty => queryable.Where(c => c.Language == null || c.Language == string.Empty),
                FilterComparison.IsNotEmpty => queryable.Where(c => c.Language != null && c.Language != string.Empty),
                _ => throw new ArgumentOutOfRangeException(nameof(comparison), comparison, null),
            };
        }

        public IQueryable<Chapter> HasPeople(FilterComparison comparison, IList<int> people, PersonRole role)
        {
            if (people.Count == 0 && comparison is not (FilterComparison.IsEmpty or FilterComparison.IsNotEmpty)) return queryable;

            return comparison switch
            {
                FilterComparison.Equal or FilterComparison.Contains => queryable.Where(c =>
                    c.People.Any(p => p.Role == role && EF.Parameter(people).Contains(p.PersonId))),
                FilterComparison.NotEqual or FilterComparison.NotContains => queryable.Where(c =>
                    !c.People.Any(p => p.Role == role && EF.Parameter(people).Contains(p.PersonId))),
                FilterComparison.MustContains => people.Aggregate(queryable, (query, id) =>
                    query.Where(c => c.People.Any(p => p.Role == role && p.PersonId == id))),
                FilterComparison.IsEmpty => queryable.Where(c => !c.People.Any(p => p.Role == role)),
                FilterComparison.IsNotEmpty => queryable.Where(c => c.People.Any(p => p.Role == role)),
                _ => throw new ArgumentOutOfRangeException(nameof(comparison), comparison, null),
            };
        }

        public IQueryable<Chapter> HasGenre(FilterComparison comparison, IList<int> genres)
        {
            if (genres.Count == 0 && comparison is not (FilterComparison.IsEmpty or FilterComparison.IsNotEmpty)) return queryable;

            return comparison switch
            {
                FilterComparison.Equal or FilterComparison.Contains => queryable.Where(c =>
                    c.Genres.Any(g => EF.Parameter(genres).Contains(g.Id))),
                FilterComparison.NotEqual or FilterComparison.NotContains => queryable.Where(c =>
                    !c.Genres.Any(g => EF.Parameter(genres).Contains(g.Id))),
                FilterComparison.MustContains => genres.Aggregate(queryable, (query, id) =>
                    query.Where(c => c.Genres.Any(g => g.Id == id))),
                FilterComparison.IsEmpty => queryable.Where(c => !c.Genres.Any()),
                FilterComparison.IsNotEmpty => queryable.Where(c => c.Genres.Any()),
                _ => throw new ArgumentOutOfRangeException(nameof(comparison), comparison, null),
            };
        }

        public IQueryable<Chapter> HasTags(FilterComparison comparison, IList<int> tags)
        {
            if (tags.Count == 0 && comparison is not (FilterComparison.IsEmpty or FilterComparison.IsNotEmpty)) return queryable;

            return comparison switch
            {
                FilterComparison.Equal or FilterComparison.Contains => queryable.Where(c =>
                    c.Tags.Any(t => EF.Parameter(tags).Contains(t.Id))),
                FilterComparison.NotEqual or FilterComparison.NotContains => queryable.Where(c =>
                    !c.Tags.Any(t => EF.Parameter(tags).Contains(t.Id))),
                FilterComparison.MustContains => tags.Aggregate(queryable, (query, id) =>
                    query.Where(c => c.Tags.Any(t => t.Id == id))),
                FilterComparison.IsEmpty => queryable.Where(c => !c.Tags.Any()),
                FilterComparison.IsNotEmpty => queryable.Where(c => c.Tags.Any()),
                _ => throw new ArgumentOutOfRangeException(nameof(comparison), comparison, null),
            };
        }

        /// <summary>
        /// Only lists the user owns or that are promoted count. A rule on someone else's private list matches nothing
        /// </summary>
        public IQueryable<Chapter> HasReadingLists(FilterComparison comparison, IList<int> readingLists, int userId)
        {
            if (readingLists.Count == 0 && comparison is not (FilterComparison.IsEmpty or FilterComparison.IsNotEmpty)) return queryable;

            return comparison switch
            {
                FilterComparison.Equal or FilterComparison.Contains => queryable.Where(c => c.ReadingListItems.Any(i =>
                    (i.ReadingList.Promoted || i.ReadingList.AppUserId == userId) && EF.Parameter(readingLists).Contains(i.ReadingListId))),
                FilterComparison.NotEqual or FilterComparison.NotContains => queryable.Where(c => !c.ReadingListItems.Any(i =>
                    (i.ReadingList.Promoted || i.ReadingList.AppUserId == userId) && EF.Parameter(readingLists).Contains(i.ReadingListId))),
                FilterComparison.MustContains => readingLists.Aggregate(queryable, (query, id) => query.Where(c => c.ReadingListItems.Any(i =>
                    (i.ReadingList.Promoted || i.ReadingList.AppUserId == userId) && i.ReadingListId == id))),
                FilterComparison.IsEmpty => queryable.Where(c => !c.ReadingListItems.Any(i =>
                    i.ReadingList.Promoted || i.ReadingList.AppUserId == userId)),
                FilterComparison.IsNotEmpty => queryable.Where(c => c.ReadingListItems.Any(i =>
                    i.ReadingList.Promoted || i.ReadingList.AppUserId == userId)),
                _ => throw new ArgumentOutOfRangeException(nameof(comparison), comparison, null),
            };
        }

        /// <summary>
        /// A rating row with <c>HasBeenRated</c> false (a review with no score) is not a rating
        /// </summary>
        public IQueryable<Chapter> HasRating(FilterComparison comparison, float rating, int userId)
        {
            if (comparison == FilterComparison.IsEmpty)
            {
                return queryable.Where(c => !c.Ratings.Any(r => r.AppUserId == userId && r.HasBeenRated));
            }

            var rated = queryable.Where(c => c.Ratings.Any(r => r.AppUserId == userId && r.HasBeenRated));
            if (comparison == FilterComparison.IsNotEmpty) return rated;

            return rated.HasNumber(c => c.Ratings.Where(r => r.AppUserId == userId && r.HasBeenRated).Max(r => r.Rating),
                comparison, Math.Clamp(rating, 0f, 5f));
        }

        public IQueryable<Chapter> HasAverageRating(FilterComparison comparison, float rating)
        {
            // 0 is fetched with no ratings, so it means none
            return comparison switch
            {
                FilterComparison.IsEmpty => queryable.Where(c => c.AverageExternalRating <= 0),
                FilterComparison.IsNotEmpty => queryable.Where(c => c.AverageExternalRating > 0),
                _ => queryable.Where(c => c.AverageExternalRating > 0).HasNumber(c => c.AverageExternalRating, comparison, rating),
            };
        }

        /// <summary>
        /// Percent of the chapter's pages the user has read. A chapter with no pages counts as 0%
        /// </summary>
        public IQueryable<Chapter> HasReadProgress(FilterComparison comparison, float percent, int userId)
        {
            return queryable.HasNumber(c => c.Pages > 0
                ? c.UserProgress.Where(p => p.AppUserId == userId).Sum(p => p.PagesRead) * 100f / c.Pages
                : 0f, comparison, percent);
        }

        public IQueryable<Chapter> HasReadingDate(FilterComparison comparison, DateTime date, int userId)
        {
            return queryable.HasDate(c => c.UserProgress.Where(p => p.AppUserId == userId).Max(p => (DateTime?) p.LastModified),
                comparison, date);
        }

        /// <summary>
        /// "Read last less than 30 days" is chapters read in the last 30 days, so the comparisons are flipped against the date
        /// </summary>
        public IQueryable<Chapter> HasReadLast(FilterComparison comparison, int days, int userId)
        {
            if (days == 0) return queryable;

            var flipped = comparison switch
            {
                FilterComparison.LessThan or FilterComparison.IsBefore => FilterComparison.GreaterThan,
                FilterComparison.LessThanEqual => FilterComparison.GreaterThanEqual,
                FilterComparison.GreaterThan or FilterComparison.IsAfter => FilterComparison.LessThan,
                FilterComparison.GreaterThanEqual => FilterComparison.LessThanEqual,
                _ => comparison,
            };

            return queryable.HasReadingDate(flipped, DateTime.Now.AddDays(-days), userId);
        }

        public IQueryable<Chapter> HasBookmark(bool hasBookmark, IQueryable<int> bookmarkedChapterIds)
        {
            return hasBookmark
                ? queryable.Where(c => bookmarkedChapterIds.Contains(c.Id))
                : queryable.Where(c => !bookmarkedChapterIds.Contains(c.Id));
        }
    }

    private static Expression<Func<Chapter, bool>> Compose<TValue>(Expression<Func<Chapter, TValue>> column,
        Expression<Func<TValue, bool>> predicate)
    {
        var body = ReplacingExpressionVisitor.Replace(predicate.Parameters[0], column.Body, predicate.Body);
        return Expression.Lambda<Func<Chapter, bool>>(body, column.Parameters);
    }
}
