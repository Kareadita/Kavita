using System;
using System.Collections.Generic;
using System.Linq;
using Kavita.Common;
using Kavita.Common.Extensions;
using Kavita.Models.DTOs.Filtering.v2;
using Kavita.Models.Entities;
using Kavita.Models.Entities.Enums;
using Microsoft.EntityFrameworkCore;

namespace Kavita.Database.Extensions.Filters;

/// <remarks>
/// Lists from a request go through <c>EF.Parameter</c>, which sends them as one JSON parameter. A plain Contains adds one per
/// value and fails over SQLite's limit of 32,766
/// </remarks>
public static class SeriesFilter
{
    private const float FloatingPointTolerance = 0.001f;

    extension(IQueryable<Series> queryable)
    {
        public IQueryable<Series> HasLanguage(bool condition, FilterComparison comparison, IList<string> languages)
        {
            if (!condition || (languages.Count == 0 && comparison is not (FilterComparison.IsEmpty or FilterComparison.IsNotEmpty))) return queryable;

            return comparison switch
            {
                FilterComparison.IsEmpty => queryable.Where(s => s.Metadata.Language == null || s.Metadata.Language == string.Empty),
                FilterComparison.IsNotEmpty => queryable.Where(s => s.Metadata.Language != null && s.Metadata.Language != string.Empty),
                FilterComparison.Equal => queryable.Where(s => s.Metadata.Language.Equals(languages[0])),
                FilterComparison.Contains => queryable.Where(s => EF.Parameter(languages).Contains(s.Metadata.Language)),
                FilterComparison.MustContains => queryable.Where(s =>
                    languages.All(s2 => s2.Equals(s.Metadata.Language))),
                FilterComparison.NotContains => queryable.Where(s => !EF.Parameter(languages).Contains(s.Metadata.Language)),
                FilterComparison.NotEqual => queryable.Where(s => !s.Metadata.Language.Equals(languages[0])),
                FilterComparison.Matches => queryable.Where(s =>
                    EF.Functions.Like(s.Metadata.Language, $"{languages[0]}%")),
                _ => throw new ArgumentOutOfRangeException(nameof(comparison), comparison, null)
            };
        }

        public IQueryable<Series> HasReleaseYear(bool condition, FilterComparison comparison, int? releaseYear)
        {
            if (!condition || releaseYear == null) return queryable;

            return comparison switch
            {
                FilterComparison.Equal => queryable.Where(s => s.Metadata.ReleaseYear == releaseYear),
                FilterComparison.NotEqual => queryable.Where(s => s.Metadata.ReleaseYear != releaseYear),
                FilterComparison.GreaterThan or FilterComparison.IsAfter => queryable.Where(s =>
                    s.Metadata.ReleaseYear > releaseYear),
                FilterComparison.GreaterThanEqual => queryable.Where(s => s.Metadata.ReleaseYear >= releaseYear),
                FilterComparison.LessThan or FilterComparison.IsBefore => queryable.Where(s =>
                    s.Metadata.ReleaseYear < releaseYear),
                FilterComparison.LessThanEqual => queryable.Where(s => s.Metadata.ReleaseYear <= releaseYear),
                FilterComparison.IsInLast => queryable.Where(s =>
                    s.Metadata.ReleaseYear >= DateTime.Now.Year - (int) releaseYear),
                FilterComparison.IsNotInLast => queryable.Where(s =>
                    s.Metadata.ReleaseYear < DateTime.Now.Year - (int) releaseYear),
                FilterComparison.IsEmpty => queryable.Where(s => s.Metadata.ReleaseYear == 0),
                FilterComparison.IsNotEmpty => queryable.Where(s => s.Metadata.ReleaseYear != 0),
                _ => throw new ArgumentOutOfRangeException(nameof(comparison), comparison, null)
            };
        }

        public IQueryable<Series> HasRating(bool condition, FilterComparison comparison, float rating, int userId)
        {
            if (rating < 0 || !condition || userId <= 0) return queryable;

            // AppUserRating stores a 5-digit number.
            rating = Math.Clamp(rating, 0f, 5f);

            return comparison switch
            {
                FilterComparison.Equal => queryable.Where(s =>
                    s.Ratings.Any(r => Math.Abs(r.Rating - rating) <= FloatingPointTolerance && r.AppUserId == userId)),
                FilterComparison.GreaterThan => queryable.Where(s =>
                    s.Ratings.Any(r => r.Rating > rating && r.AppUserId == userId)),
                FilterComparison.GreaterThanEqual => queryable.Where(s =>
                    s.Ratings.Any(r => r.Rating >= rating && r.AppUserId == userId)),
                FilterComparison.LessThan => queryable.Where(s =>
                    s.Ratings.Any(r => r.Rating < rating && r.AppUserId == userId)),
                FilterComparison.LessThanEqual => queryable.Where(s =>
                    s.Ratings.Any(r => r.Rating <= rating && r.AppUserId == userId)),
                FilterComparison.NotEqual => queryable.Where(s =>
                    s.Ratings.Any(r => Math.Abs(r.Rating - rating) >= FloatingPointTolerance && r.AppUserId == userId)),
                FilterComparison.IsEmpty => queryable.Where(s => s.Ratings.All(r => r.AppUserId != userId)),
                FilterComparison.IsNotEmpty => queryable.Where(s => s.Ratings.Any(r => r.AppUserId == userId)),
                _ => throw new ArgumentOutOfRangeException(nameof(comparison), comparison, null)
            };
        }

        public IQueryable<Series> HasAgeRating(bool condition,
            FilterComparison comparison, IList<AgeRating> ratings)
        {
            if (!condition || ratings.Count == 0) return queryable;

            var firstRating = ratings[0];
            return comparison switch
            {
                FilterComparison.Equal => queryable.Where(s => s.Metadata.AgeRating == firstRating),
                FilterComparison.GreaterThan => queryable.Where(s => s.Metadata.AgeRating > firstRating),
                FilterComparison.GreaterThanEqual => queryable.Where(s => s.Metadata.AgeRating >= firstRating),
                FilterComparison.LessThan => queryable.Where(s => s.Metadata.AgeRating < firstRating),
                FilterComparison.LessThanEqual => queryable.Where(s => s.Metadata.AgeRating <= firstRating),
                FilterComparison.Contains => queryable.Where(s => EF.Parameter(ratings).Contains(s.Metadata.AgeRating)),
                FilterComparison.NotContains => queryable.Where(s => !EF.Parameter(ratings).Contains(s.Metadata.AgeRating)),
                FilterComparison.NotEqual => queryable.Where(s => s.Metadata.AgeRating != firstRating),
                _ => throw new ArgumentOutOfRangeException(nameof(comparison), comparison, null)
            };
        }

        public IQueryable<Series> HasAverageReadTime(bool condition, FilterComparison comparison, int avgReadTime)
        {
            if (!condition || avgReadTime < 0) return queryable;

            return comparison switch
            {
                FilterComparison.NotEqual => queryable.WhereNotEqual(s => s.AvgHoursToRead, avgReadTime),
                FilterComparison.Equal => queryable.WhereEqual(s => s.AvgHoursToRead, avgReadTime),
                FilterComparison.GreaterThan => queryable.WhereGreaterThan(s => s.AvgHoursToRead, avgReadTime),
                FilterComparison.GreaterThanEqual => queryable.WhereGreaterThanOrEqual(s => s.AvgHoursToRead,
                    avgReadTime),
                FilterComparison.LessThan => queryable.WhereLessThan(s => s.AvgHoursToRead, avgReadTime),
                FilterComparison.LessThanEqual => queryable.WhereLessThanOrEqual(s => s.AvgHoursToRead, avgReadTime),
                _ => throw new ArgumentOutOfRangeException(nameof(comparison), comparison, null)
            };
        }

        public IQueryable<Series> HasPublicationStatus(bool condition,
            FilterComparison comparison, IList<PublicationStatus> pubStatues)
        {
            if (!condition || pubStatues.Count == 0) return queryable;

            var firstStatus = pubStatues[0];
            return comparison switch
            {
                FilterComparison.Equal => queryable.Where(s => s.Metadata.PublicationStatus == firstStatus),
                FilterComparison.Contains => queryable.Where(s => EF.Parameter(pubStatues).Contains(s.Metadata.PublicationStatus)),
                FilterComparison.NotContains =>
                    queryable.Where(s => !EF.Parameter(pubStatues).Contains(s.Metadata.PublicationStatus)),
                FilterComparison.NotEqual => queryable.Where(s => s.Metadata.PublicationStatus != firstStatus),
                _ => throw new ArgumentOutOfRangeException(nameof(comparison), comparison, null)
            };
        }

        /// <summary>
        ///
        /// </summary>
        /// <remarks>This is more taxing on memory as the percentage calculation must be done in Memory</remarks>
        /// <exception cref="ArgumentOutOfRangeException"></exception>
        public IQueryable<Series> HasReadingProgress(bool condition, FilterComparison comparison, float readProgress, int userId)
        {
            if (!condition) return queryable;

            var subQuery = queryable
                .Select(s => new
                {
                    SeriesId = s.Id,
                    SeriesName = s.Name,
                    Percentage = s.Progress
                        .Where(p => p != null && p.AppUserId == userId)
                        .Sum(p => p != null ? (p.PagesRead * 1.0f / s.Pages) : 0f) * 100f
                })
                .AsSplitQuery();

            switch (comparison)
            {
                case FilterComparison.Equal:
                    subQuery = subQuery.WhereEqual(s => s.Percentage, readProgress);
                    break;
                case FilterComparison.GreaterThan:
                    subQuery = subQuery.WhereGreaterThan(s => s.Percentage, readProgress);
                    break;
                case FilterComparison.GreaterThanEqual:
                    subQuery = subQuery.WhereGreaterThanOrEqual(s => s.Percentage, readProgress);
                    break;
                case FilterComparison.LessThan:
                    subQuery = subQuery.WhereLessThan(s => s.Percentage, readProgress);
                    break;
                case FilterComparison.LessThanEqual:
                    subQuery = subQuery.WhereLessThanOrEqual(s => s.Percentage, readProgress);
                    break;
                case FilterComparison.NotEqual:
                    subQuery = subQuery.WhereNotEqual(s => s.Percentage, readProgress);
                    break;
                default:
                    throw new ArgumentOutOfRangeException(nameof(comparison), comparison, null);
            }

            var ids = subQuery.Select(s => s.SeriesId);
            return queryable.Where(s => ids.Contains(s.Id));
        }

        public IQueryable<Series> HasAverageRating(bool condition, FilterComparison comparison, float rating)
        {
            if (!condition) return queryable;

            // -1 is never fetched from Kavita+, 0 is fetched with no ratings (ExternalMetadataService.FetchExternalMetadataForSeries)
            if (comparison == FilterComparison.IsEmpty)
            {
                return queryable.Where(s => s.ExternalSeriesMetadata == null || s.ExternalSeriesMetadata.AverageExternalRating <= 0);
            }

            if (comparison == FilterComparison.IsNotEmpty)
            {
                return queryable.Where(s => s.ExternalSeriesMetadata != null && s.ExternalSeriesMetadata.AverageExternalRating > 0);
            }

            var subQuery = queryable
                .Where(s => s.ExternalSeriesMetadata != null)
                .Include(s => s.ExternalSeriesMetadata)
                .Select(s => new
                {
                    SeriesId = s.Id,
                    SeriesName = s.Name,
                    AverageRating = s.ExternalSeriesMetadata.AverageExternalRating
                })
                .AsSplitQuery()
                .AsQueryable();

            switch (comparison)
            {
                case FilterComparison.Equal:
                    subQuery = subQuery.WhereEqual(s => s.AverageRating, rating);
                    break;
                case FilterComparison.GreaterThan:
                    subQuery = subQuery.WhereGreaterThan(s => s.AverageRating, rating);
                    break;
                case FilterComparison.GreaterThanEqual:
                    subQuery = subQuery.WhereGreaterThanOrEqual(s => s.AverageRating, rating);
                    break;
                case FilterComparison.LessThan:
                    subQuery = subQuery.WhereLessThan(s => s.AverageRating, rating);
                    break;
                case FilterComparison.LessThanEqual:
                    subQuery = subQuery.WhereLessThanOrEqual(s => s.AverageRating, rating);
                    break;
                case FilterComparison.NotEqual:
                    subQuery = subQuery.WhereNotEqual(s => s.AverageRating, rating);
                    break;
                default:
                    throw new ArgumentOutOfRangeException(nameof(comparison), comparison, null);
            }

            var ids = subQuery.Select(s => s.SeriesId);
            return queryable.Where(s => ids.Contains(s.Id));
        }

        /// <summary>
        /// HasReadingDate but used to filter where last reading point was TODAY() - timeDeltaDays. This allows the user
        /// to build smart filters "Haven't read in a month"
        /// </summary>
        public IQueryable<Series> HasReadLast(bool condition, FilterComparison comparison, int timeDeltaDays, int userId)
        {
            if (!condition || timeDeltaDays == 0) return queryable;

            var subQuery = queryable
                .Include(s => s.Progress)
                .Where(s => s.Progress.Any())
                .Select(s => new
                {
                    SeriesId = s.Id,
                    SeriesName = s.Name,
                    MaxDate = s.Progress.Where(p => p != null && p.AppUserId == userId)
                        .Select(p => (DateTime?) p.LastModified)
                        .DefaultIfEmpty()
                        .Max()
                })
                .Where(s => s.MaxDate != null)
                .AsSplitQuery()
                .AsEnumerable();

            var date = DateTime.Now.AddDays(-timeDeltaDays);

            // We are flipping the logical comparisons such that the read filter in the UI is more natural
            // I.e. return all series where my last read is less than 30 days ago. Should return series read in the last
            // 30 days
            switch (comparison)
            {
                case FilterComparison.Equal:
                    subQuery = subQuery.Where(s => s.MaxDate != null && s.MaxDate.Equals(date));
                    break;
                case FilterComparison.IsAfter:
                case FilterComparison.GreaterThan:
                    subQuery = subQuery.Where(s => s.MaxDate != null && s.MaxDate < date);
                    break;
                case FilterComparison.GreaterThanEqual:
                    subQuery = subQuery.Where(s => s.MaxDate != null && s.MaxDate <= date);
                    break;
                case FilterComparison.IsBefore:
                case FilterComparison.LessThan:
                    subQuery = subQuery.Where(s => s.MaxDate != null && s.MaxDate > date);
                    break;
                case FilterComparison.LessThanEqual:
                    subQuery = subQuery.Where(s => s.MaxDate != null && s.MaxDate >= date);
                    break;
                case FilterComparison.NotEqual:
                    subQuery = subQuery.Where(s => s.MaxDate != null && !s.MaxDate.Equals(date));
                    break;
                default:
                    throw new ArgumentOutOfRangeException(nameof(comparison), comparison, null);
            }

            var ids = subQuery.Select(s => s.SeriesId);
            return queryable.Where(s => ids.Contains(s.Id));
        }

        public IQueryable<Series> HasReadingDate(bool condition, FilterComparison comparison, DateTime? date, int userId)
        {
            if (!condition || !date.HasValue) return queryable;

            var subQuery = queryable
                .Include(s => s.Progress)
                .Where(s => s.Progress.Any())
                .Select(s => new
                {
                    SeriesId = s.Id,
                    SeriesName = s.Name,
                    MaxDate = s.Progress.Where(p => p != null && p.AppUserId == userId)
                        .Select(p => (DateTime?) p.LastModified)
                        .DefaultIfEmpty()
                        .Max()
                })
                .Where(s => s.MaxDate != null)
                .AsSplitQuery()
                .AsEnumerable();

            switch (comparison)
            {
                case FilterComparison.Equal:
                    subQuery = subQuery.Where(s => s.MaxDate != null && s.MaxDate.Equals(date));
                    break;
                case FilterComparison.IsAfter:
                case FilterComparison.GreaterThan:
                    subQuery = subQuery.Where(s => s.MaxDate != null && s.MaxDate > date);
                    break;
                case FilterComparison.GreaterThanEqual:
                    subQuery = subQuery.Where(s => s.MaxDate != null && s.MaxDate >= date);
                    break;
                case FilterComparison.IsBefore:
                case FilterComparison.LessThan:
                    subQuery = subQuery.Where(s => s.MaxDate != null && s.MaxDate < date);
                    break;
                case FilterComparison.LessThanEqual:
                    subQuery = subQuery.Where(s => s.MaxDate != null && s.MaxDate <= date);
                    break;
                case FilterComparison.NotEqual:
                    subQuery = subQuery.Where(s => s.MaxDate != null && !s.MaxDate.Equals(date));
                    break;
                default:
                    throw new ArgumentOutOfRangeException(nameof(comparison), comparison, null);
            }

            var ids = subQuery.Select(s => s.SeriesId);
            return queryable.Where(s => ids.Contains(s.Id));
        }

        public IQueryable<Series> HasTags(bool condition, FilterComparison comparison, IList<int> tags)
        {
            if (!condition || (comparison != FilterComparison.IsEmpty && comparison != FilterComparison.IsNotEmpty && tags.Count == 0)) return queryable;

            switch (comparison)
            {
                case FilterComparison.Equal:
                case FilterComparison.Contains:
                    return queryable.Where(s => s.Metadata.Tags.Any(t => EF.Parameter(tags).Contains(t.Id)));
                case FilterComparison.NotEqual:
                case FilterComparison.NotContains:
                    return queryable.Where(s => s.Metadata.Tags.All(t => !EF.Parameter(tags).Contains(t.Id)));
                case FilterComparison.MustContains:
                    // Deconstruct and do a Union of a bunch of where statements since this doesn't translate
                    var queries = new List<IQueryable<Series>>()
                    {
                        queryable
                    };
                    queries.AddRange(tags.Select(gId => queryable.Where(s => s.Metadata.Tags.Any(p => p.Id == gId))));

                    return queries.Aggregate((q1, q2) => q1.Intersect(q2));
                case FilterComparison.IsEmpty:
                    return queryable.Where(s => s.Metadata.Tags.Count == 0);
                case FilterComparison.IsNotEmpty:
                    return queryable.Where(s => s.Metadata.Tags.Count > 0);
                default:
                    throw new ArgumentOutOfRangeException(nameof(comparison), comparison, null);
            }
        }

        public IQueryable<Series> HasPeople(bool condition, FilterComparison comparison, IList<int> people, PersonRole role)
        {
            if (!condition || (comparison != FilterComparison.IsEmpty && comparison != FilterComparison.IsNotEmpty && people.Count == 0)) return queryable;

            switch (comparison)
            {
                case FilterComparison.Equal:
                case FilterComparison.Contains:
                    return queryable.Where(s => s.Metadata.People.Any(p => EF.Parameter(people).Contains(p.PersonId) && p.Role == role));
                case FilterComparison.NotEqual:
                case FilterComparison.NotContains:
                    return queryable.Where(s => s.Metadata.People.All(p => !EF.Parameter(people).Contains(p.PersonId) || p.Role != role));
                case FilterComparison.MustContains:
                    var queries = new List<IQueryable<Series>>()
                    {
                        queryable
                    };
                    queries.AddRange(people.Select(personId =>
                        queryable.Where(s => s.Metadata.People.Any(p => p.PersonId == personId && p.Role == role))));

                    return queries.Aggregate((q1, q2) => q1.Intersect(q2));
                case FilterComparison.IsEmpty:
                    // Ensure no person with the given role exists
                    return queryable.Where(s => s.Metadata.People.All(p => p.Role != role));
                case FilterComparison.IsNotEmpty:
                    return queryable.Where(s => s.Metadata.People.Any(p => p.Role == role));
                default:
                    throw new ArgumentOutOfRangeException(nameof(comparison), comparison, null);
            }
        }

        public IQueryable<Series> HasGenre(bool condition, FilterComparison comparison, IList<int> genres)
        {
            if (!condition || (comparison != FilterComparison.IsEmpty && comparison != FilterComparison.IsNotEmpty && genres.Count == 0)) return queryable;

            switch (comparison)
            {
                case FilterComparison.Equal:
                case FilterComparison.Contains:
                    return queryable.Where(s => s.Metadata.Genres.Any(p => EF.Parameter(genres).Contains(p.Id)));
                case FilterComparison.NotEqual:
                case FilterComparison.NotContains:
                    return queryable.Where(s => s.Metadata.Genres.All(p => !EF.Parameter(genres).Contains(p.Id)));
                case FilterComparison.MustContains:
                    // Deconstruct and do a Union of a bunch of where statements since this doesn't translate
                    var queries = new List<IQueryable<Series>>()
                    {
                        queryable
                    };
                    queries.AddRange(genres.Select(gId => queryable.Where(s => s.Metadata.Genres.Any(p => p.Id == gId))));

                    return queries.Aggregate((q1, q2) => q1.Intersect(q2));
                case FilterComparison.IsEmpty:
                    return queryable.Where(s => s.Metadata.Genres.Count == 0);
                case FilterComparison.IsNotEmpty:
                    return queryable.Where(s => s.Metadata.Genres.Count > 0);
                default:
                    throw new ArgumentOutOfRangeException(nameof(comparison), comparison, null);
            }
        }

        public IQueryable<Series> HasFormat(bool condition, FilterComparison comparison, IList<MangaFormat> formats)
        {
            if (!condition || formats.Count == 0) return queryable;

            switch (comparison)
            {
                case FilterComparison.Equal:
                case FilterComparison.Contains:
                    return queryable.Where(s => EF.Parameter(formats).Contains(s.Format));
                case FilterComparison.NotContains:
                case FilterComparison.NotEqual:
                    return queryable.Where(s => !EF.Parameter(formats).Contains(s.Format));
                default:
                    throw new ArgumentOutOfRangeException(nameof(comparison), comparison, null);
            }
        }

        /// <summary>
        /// Only collections the user owns or that are promoted count. A rule on someone else's private collection matches nothing
        /// </summary>
        public IQueryable<Series> HasCollectionTags(bool condition, FilterComparison comparison, IList<int> collectionTags, int userId)
        {
            if (!condition || (comparison != FilterComparison.IsEmpty && comparison != FilterComparison.IsNotEmpty && collectionTags.Count == 0)) return queryable;

            return comparison switch
            {
                FilterComparison.Equal or FilterComparison.Contains => queryable.Where(s =>
                    s.Collections.Any(c => (c.Promoted || c.AppUserId == userId) && EF.Parameter(collectionTags).Contains(c.Id))),
                FilterComparison.NotEqual or FilterComparison.NotContains => queryable.Where(s =>
                    !s.Collections.Any(c => (c.Promoted || c.AppUserId == userId) && EF.Parameter(collectionTags).Contains(c.Id))),
                FilterComparison.MustContains => collectionTags.Aggregate(queryable, (query, id) => query.Where(s =>
                    s.Collections.Any(c => (c.Promoted || c.AppUserId == userId) && c.Id == id))),
                FilterComparison.IsEmpty => queryable.Where(s =>
                    !s.Collections.Any(c => c.Promoted || c.AppUserId == userId)),
                FilterComparison.IsNotEmpty => queryable.Where(s =>
                    s.Collections.Any(c => c.Promoted || c.AppUserId == userId)),
                _ => throw new ArgumentOutOfRangeException(nameof(comparison), comparison, null)
            };
        }

        public IQueryable<Series> HasLibrary(bool condition, FilterComparison comparison, IList<int> libraryIds)
        {
            if (!condition || libraryIds.Count == 0) return queryable;

            return comparison is FilterComparison.Equal or FilterComparison.Contains
                ? queryable.Where(s => EF.Parameter(libraryIds).Contains(s.LibraryId))
                : queryable.Where(s => !EF.Parameter(libraryIds).Contains(s.LibraryId));
        }

        public IQueryable<Series> HasWantToRead(bool condition, FilterComparison comparison, bool isOnList, IQueryable<int> wantToReadSeriesIds)
        {
            if (!condition) return queryable;

            return isOnList
                ? queryable.Where(s => wantToReadSeriesIds.Contains(s.Id))
                : queryable.Where(s => !wantToReadSeriesIds.Contains(s.Id));
        }

        public IQueryable<Series> HasCommunityRating(bool condition, FilterComparison comparison, float rating)
        {
            if (!condition) return queryable;

            rating = Math.Clamp(rating, 0f, 5f);
            var low = rating - FloatingPointTolerance;
            var high = rating + FloatingPointTolerance;

            // Average is null when nobody rated, so unrated series never match a number comparison
            return comparison switch
            {
                FilterComparison.Equal => queryable.Where(s =>
                    s.Ratings.Where(r => r.HasBeenRated).Average(r => (float?) r.Rating) >= low
                    && s.Ratings.Where(r => r.HasBeenRated).Average(r => (float?) r.Rating) <= high),
                FilterComparison.NotEqual => queryable.Where(s =>
                    s.Ratings.Where(r => r.HasBeenRated).Average(r => (float?) r.Rating) < low
                    || s.Ratings.Where(r => r.HasBeenRated).Average(r => (float?) r.Rating) > high),
                FilterComparison.GreaterThan => queryable.Where(s => s.Ratings.Where(r => r.HasBeenRated).Average(r => (float?) r.Rating) > rating),
                FilterComparison.GreaterThanEqual => queryable.Where(s => s.Ratings.Where(r => r.HasBeenRated).Average(r => (float?) r.Rating) >= low),
                FilterComparison.LessThan => queryable.Where(s => s.Ratings.Where(r => r.HasBeenRated).Average(r => (float?) r.Rating) < rating),
                FilterComparison.LessThanEqual => queryable.Where(s => s.Ratings.Where(r => r.HasBeenRated).Average(r => (float?) r.Rating) <= high),
                FilterComparison.IsEmpty => queryable.Where(s => !s.Ratings.Any(r => r.HasBeenRated)),
                FilterComparison.IsNotEmpty => queryable.Where(s => s.Ratings.Any(r => r.HasBeenRated)),
                _ => throw new ArgumentOutOfRangeException(nameof(comparison), comparison, null)
            };
        }

        public IQueryable<Series> HasMatch(bool condition, bool isMatched)
        {
            if (!condition) return queryable;

            return isMatched
                ? queryable.WhereMatchedExternalMetadata()
                : queryable.Where(s => s.IsBlacklisted || s.ExternalSeriesMetadata == null
                                                       || s.ExternalSeriesMetadata.ValidUntilUtc <= DateTime.MinValue);
        }

        public IQueryable<Series> HasMatchFailed(bool condition, bool failed)
        {
            if (!condition) return queryable;

            return failed
                ? queryable.Where(s => s.IsBlacklisted && !s.DontMatch)
                : queryable.Where(s => !s.IsBlacklisted || s.DontMatch);
        }

        public IQueryable<Series> HasProvider(bool condition, FilterComparison comparison, IList<MetadataProvider> providers)
        {
            if (!condition || providers.Count == 0) return queryable;

            var matchedOn = queryable.WhereMatchedExternalMetadata()
                .Where(s => EF.Parameter(providers).Contains(s.ExternalSeriesMetadata.Provider))
                .Select(s => s.Id);

            return comparison switch
            {
                FilterComparison.Equal or FilterComparison.Contains => queryable.Where(s => matchedOn.Contains(s.Id)),
                FilterComparison.NotEqual or FilterComparison.NotContains => queryable.Where(s => !matchedOn.Contains(s.Id)),
                _ => throw new ArgumentOutOfRangeException(nameof(comparison), comparison, null)
            };
        }

        public IQueryable<Series> HasExternalReviews(bool condition, bool hasReviews)
        {
            if (!condition) return queryable;

            return hasReviews
                ? queryable.Where(s => s.ExternalSeriesMetadata != null && s.ExternalSeriesMetadata.ExternalReviews.Any())
                : queryable.Where(s => s.ExternalSeriesMetadata == null || !s.ExternalSeriesMetadata.ExternalReviews.Any());
        }

        public IQueryable<Series> HasRecommendations(bool condition, bool hasRecommendations)
        {
            if (!condition) return queryable;

            return hasRecommendations
                ? queryable.Where(s => s.ExternalSeriesMetadata != null && s.ExternalSeriesMetadata.ExternalRecommendations.Any())
                : queryable.Where(s => s.ExternalSeriesMetadata == null || !s.ExternalSeriesMetadata.ExternalRecommendations.Any());
        }

        /// <summary>
        /// Compares whole days. Only matched series have an expiry
        /// </summary>
        public IQueryable<Series> HasMetadataExpires(bool condition, FilterComparison comparison, DateTime date)
        {
            if (!condition) return queryable;

            var dayStart = DateTime.SpecifyKind(date.Date, DateTimeKind.Utc);
            var nextDay = dayStart.AddDays(1);
            var matched = queryable.WhereMatchedExternalMetadata();

            return comparison switch
            {
                FilterComparison.Equal => matched.Where(s =>
                    s.ExternalSeriesMetadata.ValidUntilUtc >= dayStart && s.ExternalSeriesMetadata.ValidUntilUtc < nextDay),
                FilterComparison.NotEqual => matched.Where(s =>
                    s.ExternalSeriesMetadata.ValidUntilUtc < dayStart || s.ExternalSeriesMetadata.ValidUntilUtc >= nextDay),
                FilterComparison.GreaterThan or FilterComparison.IsAfter => matched.Where(s => s.ExternalSeriesMetadata.ValidUntilUtc >= nextDay),
                FilterComparison.GreaterThanEqual => matched.Where(s => s.ExternalSeriesMetadata.ValidUntilUtc >= dayStart),
                FilterComparison.LessThan or FilterComparison.IsBefore => matched.Where(s => s.ExternalSeriesMetadata.ValidUntilUtc < dayStart),
                FilterComparison.LessThanEqual => matched.Where(s => s.ExternalSeriesMetadata.ValidUntilUtc < nextDay),
                _ => throw new ArgumentOutOfRangeException(nameof(comparison), comparison, null)
            };
        }

        public IQueryable<Series> HasName(bool condition, FilterComparison comparison, string queryString)
        {
            if (string.IsNullOrEmpty(queryString) || !condition) return queryable;

            return comparison switch
            {
                FilterComparison.Equal => queryable.Where(s =>
                    s.Name.Equals(queryString) || s.OriginalName.Equals(queryString) ||
                    s.LocalizedName.Equals(queryString) || s.SortName.Equals(queryString)),
                FilterComparison.BeginsWith => queryable.Where(s =>
                    EF.Functions.Like(s.Name, $"{queryString}%") ||
                    EF.Functions.Like(s.OriginalName, $"{queryString}%") ||
                    EF.Functions.Like(s.LocalizedName, $"{queryString}%") ||
                    EF.Functions.Like(s.SortName, $"{queryString}%")),
                FilterComparison.EndsWith => queryable.Where(s =>
                    EF.Functions.Like(s.Name, $"%{queryString}") ||
                    EF.Functions.Like(s.OriginalName, $"%{queryString}") ||
                    EF.Functions.Like(s.LocalizedName, $"%{queryString}") ||
                    EF.Functions.Like(s.SortName, $"%{queryString}")),
                FilterComparison.Matches => queryable.Where(s =>
                    EF.Functions.Like(s.Name, $"%{queryString}%") ||
                    EF.Functions.Like(s.OriginalName, $"%{queryString}%") ||
                    EF.Functions.Like(s.LocalizedName, $"%{queryString}%") ||
                    EF.Functions.Like(s.SortName, $"%{queryString}%")),
                FilterComparison.NotEqual => queryable.Where(s =>
                    s.Name != queryString || s.OriginalName != queryString || s.LocalizedName != queryString ||
                    s.SortName != queryString),
                _ => throw new ArgumentOutOfRangeException(nameof(comparison), comparison,
                    "Filter Comparison is not supported")
            };
        }

        public IQueryable<Series> HasSummary(bool condition, FilterComparison comparison, string queryString)
        {
            if (!condition) return queryable;

            return comparison switch
            {
                FilterComparison.Equal => queryable.Where(s => s.Metadata.Summary.Equals(queryString)),
                FilterComparison.BeginsWith => queryable.Where(s =>
                    EF.Functions.Like(s.Metadata.Summary, $"{queryString}%")),
                FilterComparison.EndsWith => queryable.Where(s =>
                    EF.Functions.Like(s.Metadata.Summary, $"%{queryString}")),
                FilterComparison.Matches => queryable.Where(s =>
                    EF.Functions.Like(s.Metadata.Summary, $"%{queryString}%")),
                FilterComparison.NotEqual => queryable.Where(s => s.Metadata.Summary != queryString),
                FilterComparison.IsEmpty => queryable.Where(s => string.IsNullOrEmpty(s.Metadata.Summary)),
                FilterComparison.IsNotEmpty => queryable.Where(s => !string.IsNullOrEmpty(s.Metadata.Summary)),
                _ => throw new ArgumentOutOfRangeException(nameof(comparison), comparison,
                    "Filter Comparison is not supported")
            };
        }

        public IQueryable<Series> HasPath(bool condition, FilterComparison comparison, string queryString)
        {
            if (!condition) return queryable;

            var normalizedPath = queryString.NormalizePath();

            return comparison switch
            {
                FilterComparison.Equal => queryable.Where(s =>
                    s.FolderPath != null && s.FolderPath.Equals(normalizedPath)),
                FilterComparison.BeginsWith => queryable.Where(s =>
                    s.FolderPath != null && EF.Functions.Like(s.FolderPath, $"{normalizedPath}%")),
                FilterComparison.EndsWith => queryable.Where(s =>
                    s.FolderPath != null && EF.Functions.Like(s.FolderPath, $"%{normalizedPath}")),
                FilterComparison.Matches => queryable.Where(s =>
                    s.FolderPath != null && EF.Functions.Like(s.FolderPath, $"%{normalizedPath}%")),
                FilterComparison.NotEqual =>
                    queryable.Where(s => s.FolderPath != null && s.FolderPath != normalizedPath),
                _ => throw new ArgumentOutOfRangeException(nameof(comparison), comparison,
                    "Filter Comparison is not supported")
            };
        }

        public IQueryable<Series> HasFilePath(bool condition, FilterComparison comparison, string queryString)
        {
            if (!condition) return queryable;

            var normalizedPath = queryString.NormalizePath();

            return comparison switch
            {
                FilterComparison.Equal => queryable.Where(s => s.Volumes.Any(v =>
                    v.Chapters.Any(c => c.Files.Any(f => f.FilePath != null && f.FilePath.Equals(normalizedPath))))),
                FilterComparison.BeginsWith => queryable.Where(s => s.Volumes.Any(v =>
                    v.Chapters.Any(c =>
                        c.Files.Any(f => f.FilePath != null && EF.Functions.Like(f.FilePath, $"{normalizedPath}%"))))),
                FilterComparison.EndsWith => queryable.Where(s => s.Volumes.Any(v =>
                    v.Chapters.Any(c =>
                        c.Files.Any(f => f.FilePath != null && EF.Functions.Like(f.FilePath, $"%{normalizedPath}"))))),
                FilterComparison.Matches => queryable.Where(s => s.Volumes.Any(v =>
                    v.Chapters.Any(c =>
                        c.Files.Any(f => f.FilePath != null && EF.Functions.Like(f.FilePath, $"%{normalizedPath}%"))))),
                FilterComparison.NotEqual => queryable.Where(s => s.Volumes.Any(v =>
                    v.Chapters.Any(c => c.Files.Any(f => f.FilePath == null || !f.FilePath.Equals(normalizedPath))))),
                _ => throw new ArgumentOutOfRangeException(nameof(comparison), comparison,
                    "Filter Comparison is not supported")
            };
        }

        public IQueryable<Series> HasFileSize(bool condition, FilterComparison comparison, float fileSize)
        {
            if (fileSize == 0f || !condition) return queryable;

            return comparison switch
            {
                FilterComparison.Equal => queryable.Where(s => Math.Abs(s.Volumes.Sum(v => v.Chapters.Sum(c => c.Files.Sum(f => f.Bytes))) - fileSize) < FloatingPointTolerance),
                FilterComparison.LessThan => queryable.Where(s => s.Volumes.Sum(v => v.Chapters.Sum(c => c.Files.Sum(f => f.Bytes))) < fileSize),
                FilterComparison.LessThanEqual => queryable.Where(s => s.Volumes.Sum(v => v.Chapters.Sum(c => c.Files.Sum(f => f.Bytes))) <= fileSize),
                FilterComparison.GreaterThan => queryable.Where(s => s.Volumes.Sum(v => v.Chapters.Sum(c => c.Files.Sum(f => f.Bytes))) > fileSize),
                FilterComparison.GreaterThanEqual => queryable.Where(s => s.Volumes.Sum(v => v.Chapters.Sum(c => c.Files.Sum(f => f.Bytes))) >= fileSize),
                _ => throw new ArgumentOutOfRangeException(nameof(comparison), comparison, "Filter Comparison is not supported"),
            };
        }
    }
}
