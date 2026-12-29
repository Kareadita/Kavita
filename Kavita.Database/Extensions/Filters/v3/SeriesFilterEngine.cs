using System;
using System.Collections.Generic;
using System.Linq;
using System.Linq.Expressions;
using Kavita.Common;
using Kavita.Database.Converters;
using Kavita.Models.DTOs.Filtering.v2;
using Kavita.Models.DTOs.Filtering.v3;
using Kavita.Models.Entities;
using Kavita.Models.Entities.Enums;

namespace Kavita.Database.Extensions.Filters.v3;

/// <summary>
/// Runs a v3 filter against Series
/// </summary>
public static class SeriesFilterEngine
{
    /// <summary>
    /// Applies the scope and the rule tree. Library access, age restriction, sort and limit are the caller's job
    /// </summary>
    public static IQueryable<Series> Apply(IQueryable<Series> query, FilterV3RequestDto request, DataContext context, int userId)
    {
        FilterV3Validator.Validate(request, FilterEntityType.Series);

        return FilterQueryBuilder.ApplyTree(query, request, rule => RuleCondition(rule, context, userId));
    }

    /// <returns>Null when the rule filters nothing</returns>
    internal static Expression<Func<Series, bool>>? RuleCondition(FilterRuleDto rule, DataContext context, int userId)
    {
        var field = SeriesFieldKeys.FieldsByKey[rule.Field];
        if (field == SeriesFilterField.Missing)
        {
            return FilterQueryBuilder.BuildCondition<Series>(ExpandMissing(rule), r => RuleCondition(r, context, userId));
        }

        var comparison = rule.Comparison;
        var value = ConvertValue(field, rule);

        return field switch
        {
            SeriesFilterField.Summary => SeriesFilter.HasSummary(comparison, (string) value),
            SeriesFilterField.SeriesName => SeriesFilter.HasName(comparison, (string) value),
            SeriesFilterField.Path => SeriesFilter.HasPath(comparison, (string) value),
            SeriesFilterField.FilePath => SeriesFilter.HasFilePath(comparison, (string) value),
            SeriesFilterField.PublicationStatus => SeriesFilter.HasPublicationStatus(comparison, (IList<PublicationStatus>) value),
            SeriesFilterField.Languages => SeriesFilter.HasLanguage(comparison, (IList<string>) value),
            SeriesFilterField.AgeRating => SeriesFilter.HasAgeRating(comparison, (IList<AgeRating>) value),
            SeriesFilterField.UserRating => SeriesFilter.HasRating(comparison, (float) value, userId),
            SeriesFilterField.Tags => SeriesFilter.HasTags(comparison, (IList<int>) value),
            SeriesFilterField.Genres => SeriesFilter.HasGenre(comparison, (IList<int>) value),
            SeriesFilterField.CollectionTags => SeriesFilter.HasCollectionTags(comparison, (IList<int>) value, userId),
            SeriesFilterField.Libraries => SeriesFilter.HasLibrary(comparison, (IList<int>) value),
            SeriesFilterField.Series => SeriesFilter.HasSeries(comparison, (IList<int>) value),
            SeriesFilterField.ChapterCount => SeriesFilter.HasChapterCount(comparison, (float) value),
            SeriesFilterField.Pages => FilterQueryBuilder.CompareNumber<Series>(s => s.Pages, comparison, (float) value),
            SeriesFilterField.DateAdded => FilterQueryBuilder.CompareDay<Series>(s => s.Created, comparison, (DateTime) value),
            SeriesFilterField.LastChapterAdded => FilterQueryBuilder.CompareDay<Series>(s => s.LastChapterAdded, comparison, (DateTime) value),
            SeriesFilterField.WantToRead => SeriesFilter.HasWantToRead((bool) value, context.AppUser
                .Where(u => u.Id == userId)
                .SelectMany(u => u.WantToRead)
                .Select(w => w.SeriesId)),
            SeriesFilterField.ReadProgress => SeriesFilter.HasReadingProgress(comparison, (float) value, userId),
            SeriesFilterField.ReadingLists => SeriesFilter.HasReadingLists(comparison, (IList<int>) value, context.ReadingListItem
                .Where(i => i.ReadingList.Promoted || i.ReadingList.AppUserId == userId)),
            SeriesFilterField.Formats => SeriesFilter.HasFormat(comparison, (IList<MangaFormat>) value),
            SeriesFilterField.ReleaseYear => SeriesFilter.HasReleaseYear(comparison, (int) value),
            SeriesFilterField.ReadTime => SeriesFilter.HasAverageReadTime(comparison, (float) value),
            SeriesFilterField.ReadingDate => SeriesFilter.HasReadingDate(comparison, (DateTime) value, userId),
            SeriesFilterField.ReadLast => SeriesFilter.HasReadLast(comparison, (int) value, userId),
            SeriesFilterField.AverageRating => SeriesFilter.HasAverageRating(comparison, (float) value),
            SeriesFilterField.FileSize => SeriesFilter.HasFileSize(comparison, (long) value),
            SeriesFilterField.CommunityRating => SeriesFilter.HasCommunityRating(comparison, (float) value),
            SeriesFilterField.IsMatched => SeriesFilter.HasMatch((bool) value),
            SeriesFilterField.Provider => SeriesFilter.HasProvider(comparison, (IList<MetadataProvider>) value),
            SeriesFilterField.HasExternalReviews => SeriesFilter.HasExternalReviews((bool) value),
            SeriesFilterField.HasRecommendations => SeriesFilter.HasRecommendations((bool) value),
            SeriesFilterField.MatchFailed => SeriesFilter.HasMatchFailed((bool) value),
            SeriesFilterField.MetadataExpires => SeriesFilter.HasMetadataExpires(comparison, (DateTime) value),
            SeriesFilterField.People => SeriesFilter.HasPeople(comparison, (IList<int>) value, null),
            _ when SeriesFieldTable.Rows.GetValueOrDefault(field)?.Role is { } role => SeriesFilter.HasPeople(comparison, (IList<int>) value, role),
            _ => throw new ArgumentOutOfRangeException(nameof(rule), $"Unexpected field: {rule.Field}"),
        };
    }

    private static FilterGroupDto ExpandMissing(FilterRuleDto rule)
    {
        return new FilterGroupDto
        {
            Op = rule.Comparison == FilterComparison.MustContains ? FilterCombination.And : FilterCombination.Or,
            Children = [.. FilterV3Validator.SplitList(rule.Value)
                .Select(key => new FilterRuleDto { Field = key, Comparison = FilterComparison.IsEmpty, Value = string.Empty })],
        };
    }

    private static object ConvertValue(SeriesFilterField field, FilterRuleDto rule)
    {
        if (SeriesFieldTable.Rows.TryGetValue(field, out var row) && row.ValueType == FilterValueType.Date)
        {
            return FilterQueryBuilder.ConvertValue(row, rule);
        }

        try
        {
            return SeriesFilterFieldValueConverter.ConvertValue(field, rule.Value);
        }
        catch (Exception ex) when (ex is FormatException or OverflowException or ArgumentException)
        {
            throw new KavitaException("smart-filter-invalid");
        }
    }
}
