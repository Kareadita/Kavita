using System;
using System.Collections.Generic;
using System.Linq;
using System.Linq.Expressions;
using Kavita.Common;
using Kavita.Common.Extensions;
using Kavita.Models.DTOs.Filtering.v2;
using Kavita.Models.Entities;
using Kavita.Models.Entities.Enums;
using Kavita.Models.Entities.ReadingLists;
using Microsoft.EntityFrameworkCore;
using static Kavita.Database.Extensions.Filters.FilterQueryBuilder;

namespace Kavita.Database.Extensions.Filters;

/// <summary>
/// The Series filter rules. Each returns the condition a series must meet, or null when it filters nothing
/// </summary>
/// <remarks>
/// Lists from a request go through <c>EF.Parameter</c>, which sends them as one JSON parameter. A plain Contains adds one per
/// value and fails over SQLite's limit of 32,766
/// </remarks>
public static class SeriesFilter
{
    public static Expression<Func<Series, bool>>? HasLanguage(FilterComparison comparison, IList<string> languages)
    {
        if (languages.Count == 0 && comparison is not (FilterComparison.IsEmpty or FilterComparison.IsNotEmpty)) return null;

        return comparison switch
        {
            FilterComparison.IsEmpty => s => s.Metadata.Language == null || s.Metadata.Language == string.Empty,
            FilterComparison.IsNotEmpty => s => s.Metadata.Language != null && s.Metadata.Language != string.Empty,
            FilterComparison.Equal or FilterComparison.Contains => s => EF.Parameter(languages).Contains(s.Metadata.Language),
            FilterComparison.MustContains => s => languages.All(s2 => s2.Equals(s.Metadata.Language)),
            FilterComparison.NotEqual or FilterComparison.NotContains => s => !EF.Parameter(languages).Contains(s.Metadata.Language),
            FilterComparison.Matches => s => EF.Functions.Like(s.Metadata.Language, $"{languages[0]}%"),
            _ => throw new ArgumentOutOfRangeException(nameof(comparison), comparison, null)
        };
    }

    public static Expression<Func<Series, bool>>? HasReleaseYear(FilterComparison comparison, int? releaseYear)
    {
        if (releaseYear == null) return null;

        return comparison switch
        {
            FilterComparison.Equal => s => s.Metadata.ReleaseYear == releaseYear,
            FilterComparison.NotEqual => s => s.Metadata.ReleaseYear != releaseYear,
            FilterComparison.GreaterThan or FilterComparison.IsAfter => s => s.Metadata.ReleaseYear > releaseYear,
            FilterComparison.GreaterThanEqual => s => s.Metadata.ReleaseYear >= releaseYear,
            FilterComparison.LessThan or FilterComparison.IsBefore => s => s.Metadata.ReleaseYear < releaseYear,
            FilterComparison.LessThanEqual => s => s.Metadata.ReleaseYear <= releaseYear,
            FilterComparison.IsInLast => s => s.Metadata.ReleaseYear >= DateTime.Now.Year - (int) releaseYear,
            FilterComparison.IsNotInLast => s => s.Metadata.ReleaseYear < DateTime.Now.Year - (int) releaseYear,
            FilterComparison.IsEmpty => s => s.Metadata.ReleaseYear == 0,
            FilterComparison.IsNotEmpty => s => s.Metadata.ReleaseYear != 0,
            _ => throw new ArgumentOutOfRangeException(nameof(comparison), comparison, null)
        };
    }

    public static Expression<Func<Series, bool>>? HasRating(FilterComparison comparison, float rating, int userId)
    {
        if (rating < 0 || userId <= 0) return null;

        // AppUserRating stores a 5-digit number.
        rating = Math.Clamp(rating, 0f, 5f);

        return comparison switch
        {
            FilterComparison.Equal => s =>
                s.Ratings.Any(r => Math.Abs(r.Rating - rating) <= QueryableExtensions.DefaultTolerance && r.AppUserId == userId),
            FilterComparison.GreaterThan => s => s.Ratings.Any(r => r.Rating > rating && r.AppUserId == userId),
            FilterComparison.GreaterThanEqual => s => s.Ratings.Any(r => r.Rating >= rating && r.AppUserId == userId),
            FilterComparison.LessThan => s => s.Ratings.Any(r => r.Rating < rating && r.AppUserId == userId),
            FilterComparison.LessThanEqual => s => s.Ratings.Any(r => r.Rating <= rating && r.AppUserId == userId),
            FilterComparison.NotEqual => s =>
                s.Ratings.Any(r => Math.Abs(r.Rating - rating) >= QueryableExtensions.DefaultTolerance && r.AppUserId == userId),
            FilterComparison.IsEmpty => s => s.Ratings.All(r => r.AppUserId != userId),
            FilterComparison.IsNotEmpty => s => s.Ratings.Any(r => r.AppUserId == userId),
            _ => throw new ArgumentOutOfRangeException(nameof(comparison), comparison, null)
        };
    }

    public static Expression<Func<Series, bool>>? HasAgeRating(FilterComparison comparison, IList<AgeRating> ratings)
    {
        if (ratings.Count == 0) return null;

        var firstRating = ratings[0];
        return comparison switch
        {
            FilterComparison.GreaterThan => s => s.Metadata.AgeRating > firstRating,
            FilterComparison.GreaterThanEqual => s => s.Metadata.AgeRating >= firstRating,
            FilterComparison.LessThan => s => s.Metadata.AgeRating < firstRating,
            FilterComparison.LessThanEqual => s => s.Metadata.AgeRating <= firstRating,
            FilterComparison.Equal or FilterComparison.Contains => s => EF.Parameter(ratings).Contains(s.Metadata.AgeRating),
            FilterComparison.NotEqual or FilterComparison.NotContains => s => !EF.Parameter(ratings).Contains(s.Metadata.AgeRating),
            _ => throw new ArgumentOutOfRangeException(nameof(comparison), comparison, null)
        };
    }

    public static Expression<Func<Series, bool>>? HasAverageReadTime(FilterComparison comparison, float avgReadTime)
    {
        if (avgReadTime < 0) return null;

        return CompareNumber<Series>(s => s.AvgHoursToRead, comparison, avgReadTime);
    }

    public static Expression<Func<Series, bool>>? HasPublicationStatus(FilterComparison comparison, IList<PublicationStatus> pubStatues)
    {
        if (pubStatues.Count == 0) return null;

        return comparison switch
        {
            FilterComparison.Equal or FilterComparison.Contains => s => EF.Parameter(pubStatues).Contains(s.Metadata.PublicationStatus),
            FilterComparison.NotEqual or FilterComparison.NotContains => s => !EF.Parameter(pubStatues).Contains(s.Metadata.PublicationStatus),
            _ => throw new ArgumentOutOfRangeException(nameof(comparison), comparison, null)
        };
    }

    public static Expression<Func<Series, bool>> HasReadingProgress(FilterComparison comparison, float readProgress, int userId)
    {
        return CompareNumber<Series>(s => s.Progress
            .Where(p => p.AppUserId == userId)
            .Sum(p => p.PagesRead * 1.0f / s.Pages) * 100f, comparison, readProgress);
    }

    public static Expression<Func<Series, bool>> HasAverageRating(FilterComparison comparison, float rating)
    {
        // -1 is never fetched from Kavita+, 0 is fetched with no ratings (ExternalMetadataService.FetchExternalMetadataForSeries)
        return comparison switch
        {
            FilterComparison.IsEmpty => s => s.ExternalSeriesMetadata == null || s.ExternalSeriesMetadata.AverageExternalRating <= 0,
            FilterComparison.IsNotEmpty => s => s.ExternalSeriesMetadata != null && s.ExternalSeriesMetadata.AverageExternalRating > 0,
            _ => AndAlso<Series>(s => s.ExternalSeriesMetadata != null,
                CompareNumber<Series>(s => s.ExternalSeriesMetadata.AverageExternalRating, comparison, rating)),
        };
    }

    /// <summary>
    /// HasReadingDate but used to filter where last reading point was TODAY() - timeDeltaDays. This allows the user
    /// to build smart filters "Haven't read in a month"
    /// </summary>
    public static Expression<Func<Series, bool>>? HasReadLast(FilterComparison comparison, int timeDeltaDays, int userId)
    {
        if (timeDeltaDays == 0) return null;

        // "Read last less than 30 days" means read within the last 30 days, so the comparison flips against the date
        var flipped = comparison switch
        {
            FilterComparison.IsAfter or FilterComparison.GreaterThan => FilterComparison.LessThan,
            FilterComparison.GreaterThanEqual => FilterComparison.LessThanEqual,
            FilterComparison.IsBefore or FilterComparison.LessThan => FilterComparison.GreaterThan,
            FilterComparison.LessThanEqual => FilterComparison.GreaterThanEqual,
            FilterComparison.Equal or FilterComparison.NotEqual => comparison,
            _ => throw new ArgumentOutOfRangeException(nameof(comparison), comparison, null),
        };

        return HasReadingDate(flipped, DateTime.Now.AddDays(-timeDeltaDays), userId);
    }

    /// <summary>
    /// Compares the day the user last read the series, see <see cref="FilterQueryBuilder.CompareDay{TEntity}"/>
    /// </summary>
    public static Expression<Func<Series, bool>>? HasReadingDate(FilterComparison comparison, DateTime? date, int userId)
    {
        if (!date.HasValue) return null;

        return CompareDay<Series>(s => s.Progress
            .Where(p => p.AppUserId == userId)
            .Max(p => (DateTime?) p.LastModified), comparison, date.Value);
    }

    public static Expression<Func<Series, bool>>? HasTags(FilterComparison comparison, IList<int> tags)
    {
        if (comparison != FilterComparison.IsEmpty && comparison != FilterComparison.IsNotEmpty && tags.Count == 0) return null;

        return comparison switch
        {
            FilterComparison.Equal or FilterComparison.Contains => s => s.Metadata.Tags.Any(t => EF.Parameter(tags).Contains(t.Id)),
            FilterComparison.NotEqual or FilterComparison.NotContains => s => s.Metadata.Tags.All(t => !EF.Parameter(tags).Contains(t.Id)),
            FilterComparison.MustContains => AllOf<Series, int>(tags, id => s => s.Metadata.Tags.Any(t => t.Id == id)),
            FilterComparison.IsEmpty => s => s.Metadata.Tags.Count == 0,
            FilterComparison.IsNotEmpty => s => s.Metadata.Tags.Count > 0,
            _ => throw new ArgumentOutOfRangeException(nameof(comparison), comparison, null)
        };
    }

    /// <param name="role">Null for a credit in any role</param>
    public static Expression<Func<Series, bool>>? HasPeople(FilterComparison comparison, IList<int> people, PersonRole? role)
    {
        if (comparison != FilterComparison.IsEmpty && comparison != FilterComparison.IsNotEmpty && people.Count == 0) return null;

        return comparison switch
        {
            FilterComparison.Equal or FilterComparison.Contains => s =>
                s.Metadata.People.Any(p => EF.Parameter(people).Contains(p.PersonId) && (role == null || p.Role == role)),
            FilterComparison.NotEqual or FilterComparison.NotContains => s =>
                !s.Metadata.People.Any(p => EF.Parameter(people).Contains(p.PersonId) && (role == null || p.Role == role)),
            FilterComparison.MustContains => AllOf<Series, int>(people, id => s =>
                s.Metadata.People.Any(p => p.PersonId == id && (role == null || p.Role == role))),
            FilterComparison.IsEmpty => s => !s.Metadata.People.Any(p => role == null || p.Role == role),
            FilterComparison.IsNotEmpty => s => s.Metadata.People.Any(p => role == null || p.Role == role),
            _ => throw new ArgumentOutOfRangeException(nameof(comparison), comparison, null)
        };
    }

    public static Expression<Func<Series, bool>>? HasGenre(FilterComparison comparison, IList<int> genres)
    {
        if (comparison != FilterComparison.IsEmpty && comparison != FilterComparison.IsNotEmpty && genres.Count == 0) return null;

        return comparison switch
        {
            FilterComparison.Equal or FilterComparison.Contains => s => s.Metadata.Genres.Any(p => EF.Parameter(genres).Contains(p.Id)),
            FilterComparison.NotEqual or FilterComparison.NotContains => s => s.Metadata.Genres.All(p => !EF.Parameter(genres).Contains(p.Id)),
            FilterComparison.MustContains => AllOf<Series, int>(genres, id => s => s.Metadata.Genres.Any(g => g.Id == id)),
            FilterComparison.IsEmpty => s => s.Metadata.Genres.Count == 0,
            FilterComparison.IsNotEmpty => s => s.Metadata.Genres.Count > 0,
            _ => throw new ArgumentOutOfRangeException(nameof(comparison), comparison, null)
        };
    }

    public static Expression<Func<Series, bool>>? HasFormat(FilterComparison comparison, IList<MangaFormat> formats)
    {
        if (formats.Count == 0) return null;

        return comparison switch
        {
            FilterComparison.Equal or FilterComparison.Contains => s => EF.Parameter(formats).Contains(s.Format),
            FilterComparison.NotContains or FilterComparison.NotEqual => s => !EF.Parameter(formats).Contains(s.Format),
            _ => throw new ArgumentOutOfRangeException(nameof(comparison), comparison, null)
        };
    }

    /// <summary>
    /// Only collections the user owns or that are promoted count. A rule on someone else's private collection matches nothing
    /// </summary>
    public static Expression<Func<Series, bool>>? HasCollectionTags(FilterComparison comparison, IList<int> collectionTags, int userId)
    {
        if (comparison != FilterComparison.IsEmpty && comparison != FilterComparison.IsNotEmpty && collectionTags.Count == 0) return null;

        return comparison switch
        {
            FilterComparison.Equal or FilterComparison.Contains => s =>
                s.Collections.Any(c => (c.Promoted || c.AppUserId == userId) && EF.Parameter(collectionTags).Contains(c.Id)),
            FilterComparison.NotEqual or FilterComparison.NotContains => s =>
                !s.Collections.Any(c => (c.Promoted || c.AppUserId == userId) && EF.Parameter(collectionTags).Contains(c.Id)),
            FilterComparison.MustContains => AllOf<Series, int>(collectionTags, id => s =>
                s.Collections.Any(c => (c.Promoted || c.AppUserId == userId) && c.Id == id)),
            FilterComparison.IsEmpty => s => !s.Collections.Any(c => c.Promoted || c.AppUserId == userId),
            FilterComparison.IsNotEmpty => s => s.Collections.Any(c => c.Promoted || c.AppUserId == userId),
            _ => throw new ArgumentOutOfRangeException(nameof(comparison), comparison, null)
        };
    }

    public static Expression<Func<Series, bool>>? HasLibrary(FilterComparison comparison, IList<int> libraryIds)
    {
        if (libraryIds.Count == 0) return null;

        return comparison is FilterComparison.Equal or FilterComparison.Contains
            ? s => EF.Parameter(libraryIds).Contains(s.LibraryId)
            : s => !EF.Parameter(libraryIds).Contains(s.LibraryId);
    }

    public static Expression<Func<Series, bool>>? HasSeries(FilterComparison comparison, IList<int> seriesIds)
    {
        if (seriesIds.Count == 0) return null;

        return comparison is FilterComparison.Equal or FilterComparison.Contains
            ? s => seriesIds.Contains(s.Id)
            : s => !seriesIds.Contains(s.Id);
    }

    public static Expression<Func<Series, bool>> HasChapterCount(FilterComparison comparison, float count)
    {
        return CompareNumber<Series>(s => s.Volumes.SelectMany(v => v.Chapters).Count(), comparison, count);
    }

    /// <param name="visibleItems">Items of the reading lists the user can see: their own and promoted ones</param>
    public static Expression<Func<Series, bool>>? HasReadingLists(FilterComparison comparison, IList<int> readingLists,
        IQueryable<ReadingListItem> visibleItems)
    {
        if (readingLists.Count == 0 && comparison is not (FilterComparison.IsEmpty or FilterComparison.IsNotEmpty)) return null;

        return comparison switch
        {
            FilterComparison.Equal or FilterComparison.Contains => s =>
                visibleItems.Any(i => i.SeriesId == s.Id && EF.Parameter(readingLists).Contains(i.ReadingListId)),
            FilterComparison.NotEqual or FilterComparison.NotContains => s =>
                !visibleItems.Any(i => i.SeriesId == s.Id && EF.Parameter(readingLists).Contains(i.ReadingListId)),
            FilterComparison.MustContains => AllOf<Series, int>(readingLists, id => s =>
                visibleItems.Any(i => i.SeriesId == s.Id && i.ReadingListId == id)),
            FilterComparison.IsEmpty => s => !visibleItems.Any(i => i.SeriesId == s.Id),
            FilterComparison.IsNotEmpty => s => visibleItems.Any(i => i.SeriesId == s.Id),
            _ => throw new ArgumentOutOfRangeException(nameof(comparison), comparison, null),
        };
    }

    public static Expression<Func<Series, bool>> HasWantToRead(bool isOnList, IQueryable<int> wantToReadSeriesIds)
    {
        return isOnList
            ? s => wantToReadSeriesIds.Contains(s.Id)
            : s => !wantToReadSeriesIds.Contains(s.Id);
    }

    public static Expression<Func<Series, bool>> HasCommunityRating(FilterComparison comparison, float rating)
    {
        rating = Math.Clamp(rating, 0f, 5f);
        var low = rating - QueryableExtensions.DefaultTolerance;
        var high = rating + QueryableExtensions.DefaultTolerance;

        // Average is null when nobody rated, so unrated series never match a number comparison
        return comparison switch
        {
            FilterComparison.Equal => s =>
                s.Ratings.Where(r => r.HasBeenRated).Average(r => (float?) r.Rating) >= low
                && s.Ratings.Where(r => r.HasBeenRated).Average(r => (float?) r.Rating) <= high,
            FilterComparison.NotEqual => s =>
                s.Ratings.Where(r => r.HasBeenRated).Average(r => (float?) r.Rating) < low
                || s.Ratings.Where(r => r.HasBeenRated).Average(r => (float?) r.Rating) > high,
            FilterComparison.GreaterThan => s => s.Ratings.Where(r => r.HasBeenRated).Average(r => (float?) r.Rating) > rating,
            FilterComparison.GreaterThanEqual => s => s.Ratings.Where(r => r.HasBeenRated).Average(r => (float?) r.Rating) >= low,
            FilterComparison.LessThan => s => s.Ratings.Where(r => r.HasBeenRated).Average(r => (float?) r.Rating) < rating,
            FilterComparison.LessThanEqual => s => s.Ratings.Where(r => r.HasBeenRated).Average(r => (float?) r.Rating) <= high,
            FilterComparison.IsEmpty => s => !s.Ratings.Any(r => r.HasBeenRated),
            FilterComparison.IsNotEmpty => s => s.Ratings.Any(r => r.HasBeenRated),
            _ => throw new ArgumentOutOfRangeException(nameof(comparison), comparison, null)
        };
    }

    public static Expression<Func<Series, bool>> HasMatch(bool isMatched)
    {
        return isMatched
            ? QueryableExtensions.MatchedExternalMetadata
            : s => s.IsBlacklisted || s.ExternalSeriesMetadata == null || s.ExternalSeriesMetadata.ValidUntilUtc <= DateTime.MinValue;
    }

    public static Expression<Func<Series, bool>> HasMatchFailed(bool failed)
    {
        return failed
            ? s => s.IsBlacklisted && !s.DontMatch
            : s => !s.IsBlacklisted || s.DontMatch;
    }

    public static Expression<Func<Series, bool>>? HasProvider(FilterComparison comparison, IList<MetadataProvider> providers)
    {
        if (providers.Count == 0) return null;

        return comparison switch
        {
            FilterComparison.Equal or FilterComparison.Contains => AndAlso(QueryableExtensions.MatchedExternalMetadata,
                s => EF.Parameter(providers).Contains(s.ExternalSeriesMetadata.Provider)),
            FilterComparison.NotEqual or FilterComparison.NotContains => s =>
                s.IsBlacklisted || s.ExternalSeriesMetadata == null || s.ExternalSeriesMetadata.ValidUntilUtc <= DateTime.MinValue
                || !EF.Parameter(providers).Contains(s.ExternalSeriesMetadata.Provider),
            _ => throw new ArgumentOutOfRangeException(nameof(comparison), comparison, null)
        };
    }

    public static Expression<Func<Series, bool>> HasExternalReviews(bool hasReviews)
    {
        return hasReviews
            ? s => s.ExternalSeriesMetadata != null && s.ExternalSeriesMetadata.ExternalReviews.Any()
            : s => s.ExternalSeriesMetadata == null || !s.ExternalSeriesMetadata.ExternalReviews.Any();
    }

    public static Expression<Func<Series, bool>> HasRecommendations(bool hasRecommendations)
    {
        return hasRecommendations
            ? s => s.ExternalSeriesMetadata != null && s.ExternalSeriesMetadata.ExternalRecommendations.Any()
            : s => s.ExternalSeriesMetadata == null || !s.ExternalSeriesMetadata.ExternalRecommendations.Any();
    }

    /// <summary>
    /// Compares whole days. Only matched series have an expiry
    /// </summary>
    public static Expression<Func<Series, bool>> HasMetadataExpires(FilterComparison comparison, DateTime date)
    {
        var dayStart = DateTime.SpecifyKind(date.Date, DateTimeKind.Utc);
        var nextDay = dayStart.AddDays(1);

        Expression<Func<Series, bool>> expires = comparison switch
        {
            FilterComparison.Equal => s =>
                s.ExternalSeriesMetadata.ValidUntilUtc >= dayStart && s.ExternalSeriesMetadata.ValidUntilUtc < nextDay,
            FilterComparison.NotEqual => s =>
                s.ExternalSeriesMetadata.ValidUntilUtc < dayStart || s.ExternalSeriesMetadata.ValidUntilUtc >= nextDay,
            FilterComparison.GreaterThan or FilterComparison.IsAfter => s => s.ExternalSeriesMetadata.ValidUntilUtc >= nextDay,
            FilterComparison.GreaterThanEqual => s => s.ExternalSeriesMetadata.ValidUntilUtc >= dayStart,
            FilterComparison.LessThan or FilterComparison.IsBefore => s => s.ExternalSeriesMetadata.ValidUntilUtc < dayStart,
            FilterComparison.LessThanEqual => s => s.ExternalSeriesMetadata.ValidUntilUtc < nextDay,
            _ => throw new ArgumentOutOfRangeException(nameof(comparison), comparison, null)
        };

        return AndAlso(QueryableExtensions.MatchedExternalMetadata, expires);
    }

    public static Expression<Func<Series, bool>>? HasName(FilterComparison comparison, string queryString)
    {
        if (string.IsNullOrEmpty(queryString)) return null;

        return comparison switch
        {
            FilterComparison.Equal => s =>
                s.Name.Equals(queryString) || s.OriginalName.Equals(queryString) ||
                s.LocalizedName.Equals(queryString) || s.SortName.Equals(queryString),
            FilterComparison.BeginsWith => s =>
                EF.Functions.Like(s.Name, $"{queryString}%") ||
                EF.Functions.Like(s.OriginalName, $"{queryString}%") ||
                EF.Functions.Like(s.LocalizedName, $"{queryString}%") ||
                EF.Functions.Like(s.SortName, $"{queryString}%"),
            FilterComparison.EndsWith => s =>
                EF.Functions.Like(s.Name, $"%{queryString}") ||
                EF.Functions.Like(s.OriginalName, $"%{queryString}") ||
                EF.Functions.Like(s.LocalizedName, $"%{queryString}") ||
                EF.Functions.Like(s.SortName, $"%{queryString}"),
            FilterComparison.Matches => s =>
                EF.Functions.Like(s.Name, $"%{queryString}%") ||
                EF.Functions.Like(s.OriginalName, $"%{queryString}%") ||
                EF.Functions.Like(s.LocalizedName, $"%{queryString}%") ||
                EF.Functions.Like(s.SortName, $"%{queryString}%"),
            FilterComparison.NotEqual => s =>
                s.Name != queryString || s.OriginalName != queryString || s.LocalizedName != queryString ||
                s.SortName != queryString,
            _ => throw new ArgumentOutOfRangeException(nameof(comparison), comparison, "Filter Comparison is not supported")
        };
    }

    public static Expression<Func<Series, bool>> HasSummary(FilterComparison comparison, string queryString)
    {
        return comparison switch
        {
            FilterComparison.Equal => s => s.Metadata.Summary.Equals(queryString),
            FilterComparison.BeginsWith => s => EF.Functions.Like(s.Metadata.Summary, $"{queryString}%"),
            FilterComparison.EndsWith => s => EF.Functions.Like(s.Metadata.Summary, $"%{queryString}"),
            FilterComparison.Matches => s => EF.Functions.Like(s.Metadata.Summary, $"%{queryString}%"),
            FilterComparison.NotEqual => s => s.Metadata.Summary != queryString,
            FilterComparison.IsEmpty => s => string.IsNullOrEmpty(s.Metadata.Summary),
            FilterComparison.IsNotEmpty => s => !string.IsNullOrEmpty(s.Metadata.Summary),
            _ => throw new ArgumentOutOfRangeException(nameof(comparison), comparison, "Filter Comparison is not supported")
        };
    }

    public static Expression<Func<Series, bool>> HasPath(FilterComparison comparison, string queryString)
    {
        var normalizedPath = queryString.NormalizePath();

        return comparison switch
        {
            FilterComparison.Equal => s => s.FolderPath != null && s.FolderPath.Equals(normalizedPath),
            FilterComparison.BeginsWith => s => s.FolderPath != null && EF.Functions.Like(s.FolderPath, $"{normalizedPath}%"),
            FilterComparison.EndsWith => s => s.FolderPath != null && EF.Functions.Like(s.FolderPath, $"%{normalizedPath}"),
            FilterComparison.Matches => s => s.FolderPath != null && EF.Functions.Like(s.FolderPath, $"%{normalizedPath}%"),
            FilterComparison.NotEqual => s => s.FolderPath != null && s.FolderPath != normalizedPath,
            _ => throw new ArgumentOutOfRangeException(nameof(comparison), comparison, "Filter Comparison is not supported")
        };
    }

    public static Expression<Func<Series, bool>> HasFilePath(FilterComparison comparison, string queryString)
    {
        var normalizedPath = queryString.NormalizePath();

        return comparison switch
        {
            FilterComparison.Equal => s => s.Volumes.Any(v =>
                v.Chapters.Any(c => c.Files.Any(f => f.FilePath != null && f.FilePath.Equals(normalizedPath)))),
            FilterComparison.BeginsWith => s => s.Volumes.Any(v =>
                v.Chapters.Any(c => c.Files.Any(f => f.FilePath != null && EF.Functions.Like(f.FilePath, $"{normalizedPath}%")))),
            FilterComparison.EndsWith => s => s.Volumes.Any(v =>
                v.Chapters.Any(c => c.Files.Any(f => f.FilePath != null && EF.Functions.Like(f.FilePath, $"%{normalizedPath}")))),
            FilterComparison.Matches => s => s.Volumes.Any(v =>
                v.Chapters.Any(c => c.Files.Any(f => f.FilePath != null && EF.Functions.Like(f.FilePath, $"%{normalizedPath}%")))),
            FilterComparison.NotEqual => s => s.Volumes.Any(v =>
                v.Chapters.Any(c => c.Files.Any(f => f.FilePath == null || !f.FilePath.Equals(normalizedPath)))),
            _ => throw new ArgumentOutOfRangeException(nameof(comparison), comparison, "Filter Comparison is not supported")
        };
    }

    public static Expression<Func<Series, bool>>? HasFileSize(FilterComparison comparison, float fileSize)
    {
        if (fileSize == 0f) return null;

        return comparison switch
        {
            FilterComparison.Equal => s => Math.Abs(s.Volumes.Sum(v => v.Chapters.Sum(c => c.Files.Sum(f => f.Bytes))) - fileSize) < QueryableExtensions.DefaultTolerance,
            FilterComparison.LessThan => s => s.Volumes.Sum(v => v.Chapters.Sum(c => c.Files.Sum(f => f.Bytes))) < fileSize,
            FilterComparison.LessThanEqual => s => s.Volumes.Sum(v => v.Chapters.Sum(c => c.Files.Sum(f => f.Bytes))) <= fileSize,
            FilterComparison.GreaterThan => s => s.Volumes.Sum(v => v.Chapters.Sum(c => c.Files.Sum(f => f.Bytes))) > fileSize,
            FilterComparison.GreaterThanEqual => s => s.Volumes.Sum(v => v.Chapters.Sum(c => c.Files.Sum(f => f.Bytes))) >= fileSize,
            _ => throw new ArgumentOutOfRangeException(nameof(comparison), comparison, "Filter Comparison is not supported"),
        };
    }
}
