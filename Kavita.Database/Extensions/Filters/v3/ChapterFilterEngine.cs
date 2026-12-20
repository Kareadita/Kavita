using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Linq.Expressions;
using Kavita.Common;
using Kavita.Common.Extensions;
using Kavita.Models.DTOs.Filtering.v2;
using Kavita.Models.DTOs.Filtering.v3;
using Kavita.Models.Entities;
using Kavita.Models.Filtering;

namespace Kavita.Database.Extensions.Filters.v3;

/// <summary>
/// Runs a v3 filter against Chapters. A Series rule keeps the chapters whose series matches it
/// </summary>
public static class ChapterFilterEngine
{
    /// <summary>
    /// Applies the scope and the rule tree. Library access, age restriction, sort and limit are the caller's job
    /// </summary>
    public static IQueryable<Chapter> Apply(IQueryable<Chapter> query, FilterV3RequestDto request, DataContext context, int userId)
    {
        FilterV3Validator.Validate(request, FilterEntityType.Chapter);

        return FilterQueryBuilder.ApplyTree(query, request, rule => RuleCondition(rule, context, userId));
    }

    /// <returns>Null when the rule filters nothing</returns>
    private static Expression<Func<Chapter, bool>>? RuleCondition(FilterRuleDto rule, DataContext context, int userId)
    {
        if (!ChapterFieldKeys.FieldsByKey.TryGetValue(rule.Field, out var field))
        {
            return SeriesRuleCondition(rule, context, userId);
        }

        var row = ChapterFieldTable.Rows[field];
        var comparison = rule.Comparison;
        var value = comparison is FilterComparison.IsEmpty or FilterComparison.IsNotEmpty ? null : ConvertValue(row, rule.Value);

        return field switch
        {
            ChapterFilterField.Title => ChapterFilter.HasText(c => c.TitleName, comparison, (string) value!),
            ChapterFilterField.Summary => ChapterFilter.HasText(c => c.Summary, comparison, (string) value!),
            ChapterFilterField.Isbn => ChapterFilter.HasText(c => c.ISBN, comparison, (string) value!),
            ChapterFilterField.StoryArc => ChapterFilter.HasText(c => c.StoryArc, comparison, (string) value!),
            ChapterFilterField.SeriesGroup => ChapterFilter.HasText(c => c.SeriesGroup, comparison, (string) value!),
            ChapterFilterField.ReleaseDate => ChapterFilter.HasDate(c => c.ReleaseDate, comparison, (DateTime?) value),
            ChapterFilterField.DateAdded => ChapterFilter.HasDate(c => c.Created, comparison, (DateTime?) value),
            ChapterFilterField.Language => ChapterFilter.HasLanguage(comparison, (IList<string>?) value ?? []),
            ChapterFilterField.Pages => FilterQueryBuilder.CompareNumber<Chapter>(c => c.Pages, comparison, (float) value!),
            ChapterFilterField.IsSpecial => c => c.IsSpecial == (bool) value!,
            ChapterFilterField.Genres => ChapterFilter.HasGenre(comparison, (IList<int>?) value ?? []),
            ChapterFilterField.Tags => ChapterFilter.HasTags(comparison, (IList<int>?) value ?? []),
            ChapterFilterField.ReadingLists => ChapterFilter.HasReadingLists(comparison, (IList<int>?) value ?? [], userId),
            ChapterFilterField.UserRating => ChapterFilter.HasRating(comparison, (float?) value ?? 0f, userId),
            ChapterFilterField.AverageRating => ChapterFilter.HasAverageRating(comparison, (float?) value ?? 0f),
            ChapterFilterField.ReadProgress => ChapterFilter.HasReadProgress(comparison, (float) value!, userId),
            ChapterFilterField.ReadingDate => ChapterFilter.HasReadingDate(comparison, (DateTime) value!, userId),
            ChapterFilterField.ReadLast => ChapterFilter.HasReadLast(comparison, (int) value!, userId),
            ChapterFilterField.HasBookmark => ChapterFilter.HasBookmark((bool) value!, context.AppUserBookmark
                .Where(b => b.AppUserId == userId)
                .Select(b => b.ChapterId)),
            _ when row.Role is { } role => ChapterFilter.HasPeople(comparison, (IList<int>?) value ?? [], role),
            _ => throw new ArgumentOutOfRangeException(nameof(rule), $"Unexpected field: {rule.Field}"),
        };
    }

    /// <summary>
    /// Keeps the chapters whose series meets the rule
    /// </summary>
    private static Expression<Func<Chapter, bool>>? SeriesRuleCondition(FilterRuleDto rule, DataContext context, int userId)
    {
        var seriesCondition = SeriesFilterEngine.RuleCondition(rule, context, userId);
        if (seriesCondition == null) return null;

        // An IN subquery: joining through c.Volume.Series instead ran about 2x slower on a dev library
        var seriesIds = context.Series.Where(seriesCondition).Select(s => s.Id);
        return c => seriesIds.Contains(c.Volume.SeriesId);
    }

    private static object ConvertValue(FilterFieldDefinition row, string value)
    {
        try
        {
            return row.ValueType switch
            {
                FilterValueType.Text => value,
                FilterValueType.TextList => FilterV3Validator.SplitList(value).ToList(),
                FilterValueType.IdList => FilterV3Validator.SplitList(value).Select(int.Parse).ToList(),
                FilterValueType.Number => string.IsNullOrEmpty(value) ? 0f : value.AsFloat(),
                FilterValueType.Days => int.Parse(value),
                FilterValueType.Date => DateTime.Parse(value, CultureInfo.InvariantCulture),
                FilterValueType.Boolean => bool.Parse(value),
                _ => throw new ArgumentOutOfRangeException(nameof(row), row.ValueType, null),
            };
        }
        catch (Exception ex) when (ex is FormatException or OverflowException or ArgumentException)
        {
            throw new KavitaException("smart-filter-invalid");
        }
    }
}
