using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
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

        var root = new FilterGroupDto
        {
            Op = FilterCombination.And,
            Children = [.. request.Scope, request.Filter.Root],
        };

        return FilterQueryBuilder.ApplyTree(root, query, (rule, q) => ApplyRule(q, rule, context, userId));
    }

    private static IQueryable<Chapter> ApplyRule(IQueryable<Chapter> query, FilterRuleDto rule, DataContext context, int userId)
    {
        if (!ChapterFieldKeys.FieldsByKey.TryGetValue(rule.Field, out var field))
        {
            return ApplySeriesRule(query, rule, context, userId);
        }

        var row = ChapterFieldTable.Rows[field];
        var comparison = rule.Comparison;
        var value = comparison is FilterComparison.IsEmpty or FilterComparison.IsNotEmpty ? null : ConvertValue(row, rule.Value);

        return field switch
        {
            ChapterFilterField.Title => query.HasText(c => c.TitleName, comparison, (string) value!),
            ChapterFilterField.Summary => query.HasText(c => c.Summary, comparison, (string) value!),
            ChapterFilterField.Isbn => query.HasText(c => c.ISBN, comparison, (string) value!),
            ChapterFilterField.StoryArc => query.HasText(c => c.StoryArc, comparison, (string) value!),
            ChapterFilterField.SeriesGroup => query.HasText(c => c.SeriesGroup, comparison, (string) value!),
            ChapterFilterField.ReleaseDate => query.HasDate(c => c.ReleaseDate, comparison, (DateTime?) value),
            ChapterFilterField.DateAdded => query.HasDate(c => c.Created, comparison, (DateTime?) value),
            ChapterFilterField.Language => query.HasLanguage(comparison, (IList<string>?) value ?? []),
            ChapterFilterField.Pages => query.HasNumber(c => c.Pages, comparison, (float) value!),
            ChapterFilterField.IsSpecial => query.Where(c => c.IsSpecial == (bool) value!),
            ChapterFilterField.Genres => query.HasGenre(comparison, (IList<int>?) value ?? []),
            ChapterFilterField.Tags => query.HasTags(comparison, (IList<int>?) value ?? []),
            ChapterFilterField.ReadingLists => query.HasReadingLists(comparison, (IList<int>?) value ?? [], userId),
            ChapterFilterField.UserRating => query.HasRating(comparison, (float?) value ?? 0f, userId),
            ChapterFilterField.AverageRating => query.HasAverageRating(comparison, (float?) value ?? 0f),
            ChapterFilterField.ReadProgress => query.HasReadProgress(comparison, (float) value!, userId),
            ChapterFilterField.ReadingDate => query.HasReadingDate(comparison, (DateTime) value!, userId),
            ChapterFilterField.ReadLast => query.HasReadLast(comparison, (int) value!, userId),
            ChapterFilterField.HasBookmark => query.HasBookmark((bool) value!, context.AppUserBookmark
                .Where(b => b.AppUserId == userId)
                .Select(b => b.ChapterId)),
            _ when row.Role is { } role => query.HasPeople(comparison, (IList<int>?) value ?? [], role),
            _ => throw new ArgumentOutOfRangeException(nameof(rule), $"Unexpected field: {rule.Field}"),
        };
    }

    private static IQueryable<Chapter> ApplySeriesRule(IQueryable<Chapter> query, FilterRuleDto rule, DataContext context, int userId)
    {
        IQueryable<Series> allSeries = context.Series;
        var matching = SeriesFilterEngine.ApplyRule(allSeries, rule, context, userId);
        if (ReferenceEquals(matching, allSeries)) return query;

        var seriesIds = matching.Select(s => s.Id);
        return query.Where(c => seriesIds.Contains(c.Volume.SeriesId));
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
