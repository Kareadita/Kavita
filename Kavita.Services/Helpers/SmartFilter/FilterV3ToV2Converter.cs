using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using Kavita.Database.Extensions.Filters.v3;
using Kavita.Models.DTOs.Filtering.v2;
using Kavita.Models.DTOs.Filtering.v2.FilterFields;
using Kavita.Models.DTOs.Filtering.v2.Requests;
using Kavita.Models.DTOs.Filtering.v2.SortOptions;
using Kavita.Models.DTOs.Filtering.v3;

namespace Kavita.Services.Helpers.SmartFilter;

/// <summary>
/// Converts a v3 filter to v2 for clients that only know v2
/// </summary>
public static class FilterV3ToV2Converter
{
    private static readonly string LibrariesKey = SeriesFieldKeys.Fields[SeriesFilterField.Libraries];

    private static readonly HashSet<string> AnnotationFirstIdOnlyKeys =
    [
        .. new[] { AnnotationFilterField.Owner, AnnotationFilterField.Library, AnnotationFilterField.Series,
            AnnotationFilterField.HighlightSlot, AnnotationFilterField.LikedBy }.Select(f => AnnotationFieldKeys.Fields[f]),
    ];

    /// <summary>
    /// Returns null when v2 cannot hold the filter, such as one with nested groups
    /// </summary>
    public static IFilterDto? Convert(FilterV3Dto filter)
    {
        return filter.Entity switch
        {
            FilterEntityType.Series => ConvertSeries(filter),
            FilterEntityType.ReadingList => ConvertReadingList(filter),
            FilterEntityType.Person => ConvertPerson(filter),
            FilterEntityType.Annotation => ConvertAnnotation(filter),
            _ => null,
        };
    }

    private static AnnotationFilterDto? ConvertAnnotation(FilterV3Dto filter)
    {
        var root = Simplify(filter.Root);
        if (root.Children.Any(child => child is not FilterRuleDto)) return null;

        var rules = root.Children.Cast<FilterRuleDto>().ToList();
        // v2 matched Equal and NotEqual against the first id only
        if (rules.Any(r => AnnotationFirstIdOnlyKeys.Contains(r.Field) && r.Comparison is FilterComparison.Equal or FilterComparison.NotEqual
                           && r.Value.Contains(',')))
        {
            return null;
        }

        // v2 Spoiler could only hide spoilers
        var spoilerKey = AnnotationFieldKeys.Fields[AnnotationFilterField.Spoiler];
        if (rules.Any(r => r.Field == spoilerKey && !string.Equals(r.Value, "false", StringComparison.OrdinalIgnoreCase))) return null;

        return new AnnotationFilterDto
        {
            Name = filter.Name,
            Combination = root.Op,
            Statements = [.. rules.Select(r => new AnnotationFilterStatementDto
            {
                Field = AnnotationFieldKeys.FieldsByKey[r.Field],
                Comparison = r.Comparison,
                Value = r.Field == spoilerKey ? "true" : r.Value,
            })],
            SortOptions = filter.Sort == null
                ? null
                : new AnnotationSortOptionDto { SortField = AnnotationFieldKeys.SortsByKey[filter.Sort.Field], IsAscending = filter.Sort.IsAscending },
            LimitTo = filter.Limit,
        };
    }

    private static PersonFilterDto? ConvertPerson(FilterV3Dto filter)
    {
        var root = Simplify(filter.Root);
        if (root.Children.Any(child => child is not FilterRuleDto)) return null;

        var rules = root.Children.Cast<FilterRuleDto>().ToList();
        // v2 matched Equal and NotEqual against the first library only
        var libraryKey = PersonFieldKeys.Fields[PersonFilterField.Library];
        if (rules.Any(r => r.Field == libraryKey && r.Comparison is FilterComparison.Equal or FilterComparison.NotEqual && r.Value.Contains(',')))
        {
            return null;
        }

        return new PersonFilterDto
        {
            Name = filter.Name,
            Combination = root.Op,
            Statements = [.. rules.Select(r => new PersonFilterStatementDto
            {
                Field = PersonFieldKeys.FieldsByKey[r.Field],
                Comparison = r.Comparison,
                Value = r.Value,
            })],
            SortOptions = filter.Sort == null
                ? null
                : new PersonSortOptionDto { SortField = PersonFieldKeys.SortsByKey[filter.Sort.Field], IsAscending = filter.Sort.IsAscending },
            LimitTo = filter.Limit,
        };
    }

    private static ReadingListFilterDto? ConvertReadingList(FilterV3Dto filter)
    {
        var root = Simplify(filter.Root);
        if (root.Children.Any(child => child is not FilterRuleDto)) return null;

        var rules = root.Children.Cast<FilterRuleDto>().ToList();
        // v2 parses one provider
        var providerKey = ReadingListFieldKeys.Fields[ReadingListFilterField.Provider];
        if (rules.Any(r => r.Field == providerKey && r.Value.Contains(','))) return null;

        return new ReadingListFilterDto
        {
            Name = filter.Name,
            Combination = root.Op,
            Statements = [.. rules.Select(r => new ReadingListFilterStatementDto
            {
                Field = ReadingListFieldKeys.FieldsByKey[r.Field],
                Comparison = r.Comparison,
                Value = r.Value,
            })],
            SortOptions = filter.Sort == null
                ? null
                : new ReadingListSortOptionDto { SortField = ReadingListFieldKeys.SortsByKey[filter.Sort.Field], IsAscending = filter.Sort.IsAscending },
            LimitTo = filter.Limit,
        };
    }

    private static SeriesFilterV2Dto? ConvertSeries(FilterV3Dto filter)
    {
        if (HasV3OnlyField(filter.Root)) return null;
        if (filter.Sort != null && SeriesFieldTable.V3OnlySorts.Contains(SeriesFieldKeys.SortsByKey[filter.Sort.Field])) return null;

        var root = Simplify(filter.Root);
        var v2 = Flatten(filter, root);

        // v2 applies Want to Read, collections and libraries outside the Or, so read it back to see if it still means the same
        var readBack = Simplify(FilterV2ToV3Converter.Convert(v2).Root);

        return ToComparable(readBack) == ToComparable(root) ? v2 : null;
    }

    private static bool HasV3OnlyField(FilterGroupDto group)
    {
        return group.Children.Any(child => child switch
        {
            FilterGroupDto nested => HasV3OnlyField(nested),
            FilterRuleDto rule => SeriesFieldTable.ByKey[rule.Field].V3Only,
            _ => false,
        });
    }

    private static SeriesFilterV2Dto Flatten(FilterV3Dto filter, FilterGroupDto root)
    {
        var statements = root.Children
            .SelectMany(child => child is FilterGroupDto group ? group.Children : [child])
            .OfType<FilterRuleDto>()
            .Select(rule => ToStatement(SeriesFieldKeys.FieldsByKey[rule.Field], rule.Comparison, rule.Value))
            .ToList();

        if (filter.CollapseSeriesRelationships is { } collapse)
        {
            statements.Add(ToStatement(SeriesFilterField.CollapseSeriesRelationships, FilterComparison.Equal, collapse ? "true" : "false"));
        }

        // With one rule And and Or match the same, but the user's choice counts once they add a second
        var combination = root.Children.Count <= 1 ? filter.Root.Op : root.Op;

        return new SeriesFilterV2Dto
        {
            Name = filter.Name,
            Combination = root.Children.OfType<FilterGroupDto>().Any() ? FilterCombination.Or : combination,
            Statements = statements,
            SortOptions = filter.Sort == null
                ? null
                : new SeriesSortOptionDto { SortField = SeriesFieldKeys.SortsByKey[filter.Sort.Field], IsAscending = filter.Sort.IsAscending },
            LimitTo = filter.Limit,
        };
    }

    private static SeriesFilterStatementDto ToStatement(SeriesFilterField field, FilterComparison comparison, string value)
    {
        return new SeriesFilterStatementDto { Field = field, Comparison = comparison, Value = value };
    }

    /// <summary>
    /// Removes groups that do not affect the result: empty ones, ones with a single child, and an And inside an And
    /// </summary>
    private static FilterGroupDto Simplify(FilterGroupDto group)
    {
        var children = new List<FilterNodeDto>();
        foreach (var child in group.Children)
        {
            if (child is not FilterGroupDto nested)
            {
                children.Add(child);
                continue;
            }

            var simplified = Simplify(nested);
            if (simplified.Children.Count <= 1 || simplified.Op == group.Op)
            {
                children.AddRange(simplified.Children);
            }
            else
            {
                children.Add(simplified);
            }
        }

        if (children is [FilterGroupDto only]) return only;

        return new FilterGroupDto { Op = children.Count <= 1 ? FilterCombination.And : group.Op, Children = children };
    }

    private static string ToComparable(FilterNodeDto node)
    {
        return node switch
        {
            FilterGroupDto group => $"{group.Op}({string.Join(',', group.Children.Select(ToComparable).Order(StringComparer.Ordinal))})",
            FilterRuleDto rule => JsonSerializer.Serialize(new[] { rule.Field, ComparisonFor(rule).ToString(), rule.Value }),
            _ => throw new ArgumentOutOfRangeException(nameof(node), node, null),
        };
    }

    // Libraries treats these pairs as the same, and the v2 converter only writes the Contains one
    private static FilterComparison ComparisonFor(FilterRuleDto rule)
    {
        if (rule.Field != LibrariesKey) return rule.Comparison;

        return rule.Comparison is FilterComparison.Equal or FilterComparison.Contains ? FilterComparison.Contains : FilterComparison.NotContains;
    }
}
