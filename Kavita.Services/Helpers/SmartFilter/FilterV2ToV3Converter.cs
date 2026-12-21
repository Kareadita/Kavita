using System;
using System.Collections.Generic;
using System.Linq;
using Kavita.Common;
using Kavita.Database.Extensions.Filters.v3;
using Kavita.Models.DTOs.Filtering.v2;
using Kavita.Models.DTOs.Filtering.v2.FilterFields;
using Kavita.Models.DTOs.Filtering.v2.Requests;
using Kavita.Models.DTOs.Filtering.v3;
using Kavita.Models.Entities.Enums;

namespace Kavita.Services.Helpers.SmartFilter;

/// <summary>
/// Converts a v2 filter to v3, rewriting the fields v2 applied outside And/Or so the result matches what the user meant
/// </summary>
public static class FilterV2ToV3Converter
{
    private static readonly HashSet<SeriesFilterField> AlwaysAndFields =
        [SeriesFilterField.WantToRead, SeriesFilterField.CollectionTags, SeriesFilterField.Libraries];

    /// <summary>
    /// True when <see cref="Convert(SeriesFilterV2Dto)"/> turns the filter's Or into an And around the rules v2 always required
    /// </summary>
    public static bool RewritesOr(SeriesFilterV2Dto filter)
    {
        return filter.Combination == FilterCombination.Or && filter.Statements.Count > 1 && filter.Statements.Any(s => AlwaysAndFields.Contains(s.Field));
    }

    /// <summary>
    /// The filter's entity is on v3, so it is stored as v3
    /// </summary>
    public static bool IsConvertible(IFilterDto filter) =>
        filter is SeriesFilterV2Dto or ReadingListFilterDto or PersonFilterDto or AnnotationFilterDto;

    public static FilterV3Dto Convert(IFilterDto filter)
    {
        return filter switch
        {
            SeriesFilterV2Dto series => Convert(series),
            ReadingListFilterDto readingList => Convert(readingList),
            PersonFilterDto person => Convert(person),
            AnnotationFilterDto annotation => Convert(annotation),
            _ => throw new KavitaException("smart-filter-entity-not-supported"),
        };
    }

    /// <summary>
    /// v2 has no groups, so each statement becomes one rule. v2 Spoiler true meant "hide spoilers" and false filtered nothing,
    /// so true becomes "spoiler is false" and false is dropped
    /// </summary>
    public static FilterV3Dto Convert(AnnotationFilterDto filter)
    {
        var statements = filter.Statements?.ToList() ?? [];
        if (statements.Any(s => s.Value == null || !Enum.IsDefined(s.Field) || !Enum.IsDefined(s.Comparison))
            || filter.SortOptions != null && !Enum.IsDefined(filter.SortOptions.SortField))
        {
            throw new KavitaException("smart-filter-invalid");
        }

        var rules = new List<FilterNodeDto>();
        foreach (var statement in statements)
        {
            if (statement.Field != AnnotationFilterField.Spoiler)
            {
                rules.Add(AnnotationFieldKeys.Rule(statement.Field, statement.Comparison, statement.Value));
                continue;
            }

            if (!bool.TryParse(statement.Value, out var hideSpoilers)) throw new KavitaException("smart-filter-invalid");
            if (hideSpoilers)
            {
                rules.Add(AnnotationFieldKeys.Rule(AnnotationFilterField.Spoiler, FilterComparison.Equal, "false"));
            }
        }

        return new FilterV3Dto
        {
            Name = filter.Name,
            Entity = FilterEntityType.Annotation,
            Root = new FilterGroupDto { Op = filter.Combination, Children = rules },
            Sort = filter.SortOptions == null
                ? null
                : AnnotationFieldKeys.Sort(filter.SortOptions.SortField, filter.SortOptions.IsAscending),
            Limit = filter.LimitTo,
        };
    }

    /// <summary>
    /// v2 has no groups and nothing applied outside And/Or, so each statement becomes one rule
    /// </summary>
    public static FilterV3Dto Convert(PersonFilterDto filter)
    {
        var statements = filter.Statements?.ToList() ?? [];
        if (statements.Any(s => s.Value == null || !Enum.IsDefined(s.Field) || !Enum.IsDefined(s.Comparison))
            || filter.SortOptions != null && !Enum.IsDefined(filter.SortOptions.SortField))
        {
            throw new KavitaException("smart-filter-invalid");
        }

        return new FilterV3Dto
        {
            Name = filter.Name,
            Entity = FilterEntityType.Person,
            Root = new FilterGroupDto
            {
                Op = filter.Combination,
                Children = [.. statements.Select(s => PersonFieldKeys.Rule(s.Field, s.Comparison,
                    s.Field == PersonFilterField.Role ? RoleIds(s.Value) : s.Value))],
            },
            Sort = filter.SortOptions == null
                ? null
                : PersonFieldKeys.Sort(filter.SortOptions.SortField, filter.SortOptions.IsAscending),
            Limit = filter.LimitTo,
        };
    }

    /// <summary>
    /// v2 parsed roles with <see cref="Enum.Parse{TEnum}(string)"/>, so "Writer" was as valid as "3". v3 takes numbers only
    /// </summary>
    private static string RoleIds(string value)
    {
        var roles = value.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(token => Enum.TryParse<PersonRole>(token, true, out var role) && Enum.IsDefined(role)
                ? (int) role
                : throw new KavitaException("smart-filter-invalid"));

        return string.Join(',', roles);
    }

    /// <summary>
    /// v2 has no groups and nothing applied outside And/Or, so each statement becomes one rule
    /// </summary>
    public static FilterV3Dto Convert(ReadingListFilterDto filter)
    {
        var statements = filter.Statements?.ToList() ?? [];
        if (statements.Any(s => s.Value == null || !Enum.IsDefined(s.Field) || !Enum.IsDefined(s.Comparison))
            || filter.SortOptions != null && !Enum.IsDefined(filter.SortOptions.SortField))
        {
            throw new KavitaException("smart-filter-invalid");
        }

        return new FilterV3Dto
        {
            Name = filter.Name,
            Entity = FilterEntityType.ReadingList,
            Root = new FilterGroupDto
            {
                Op = filter.Combination,
                Children = [.. statements.Select(s => ReadingListFieldKeys.Rule(s.Field, s.Comparison, s.Value))],
            },
            Sort = filter.SortOptions == null
                ? null
                : ReadingListFieldKeys.Sort(filter.SortOptions.SortField, filter.SortOptions.IsAscending),
            Limit = filter.LimitTo,
        };
    }

    public static FilterV3Dto Convert(SeriesFilterV2Dto filter)
    {
        var statements = filter.Statements?.ToList() ?? [];

        // A hand-edited v2 link can hold any number here
        if (statements.Any(s => s.Value == null || !Enum.IsDefined(s.Field) || !Enum.IsDefined(s.Comparison))
            || filter.SortOptions != null && !Enum.IsDefined(filter.SortOptions.SortField))
        {
            throw new KavitaException("smart-filter-invalid");
        }

        var collapse = ParseCollapse(statements.FirstOrDefault(s => s.Field == SeriesFilterField.CollapseSeriesRelationships));

        var rules = new List<ConvertedRule>();
        var librariesAdded = false;
        foreach (var statement in statements)
        {
            if (statement.Field == SeriesFilterField.CollapseSeriesRelationships) continue;

            if (statement.Field == SeriesFilterField.Libraries)
            {
                if (librariesAdded) continue;

                rules.AddRange(MergeLibraryStatements(statements).Select(r => new ConvertedRule(r, true)));
                librariesAdded = true;
                continue;
            }

            rules.Add(new ConvertedRule(ToRule(statement), AlwaysAndFields.Contains(statement.Field)));
        }

        return new FilterV3Dto
        {
            Name = filter.Name,
            Entity = FilterEntityType.Series,
            Root = BuildRoot(filter.Combination, rules),
            Sort = filter.SortOptions == null
                ? null
                : SeriesFieldKeys.Sort(filter.SortOptions.SortField, filter.SortOptions.IsAscending),
            Limit = filter.LimitTo,
            CollapseSeriesRelationships = collapse,
        };
    }

    private static bool? ParseCollapse(SeriesFilterStatementDto? statement)
    {
        if (statement == null) return null;

        return bool.TryParse(statement.Value, out var collapse) ? collapse : throw new KavitaException("smart-filter-invalid");
    }

    private static FilterGroupDto BuildRoot(FilterCombination combination, List<ConvertedRule> rules)
    {
        if (combination == FilterCombination.And || !rules.Any(r => r.AlwaysAnd))
        {
            return new FilterGroupDto { Op = combination, Children = [.. rules.Select(r => r.Rule)] };
        }

        // v2 applied these before the Or, so "Or: Want to Read, Horror" meant "Want to Read and Horror"
        var root = new FilterGroupDto { Op = FilterCombination.And, Children = [.. rules.Where(r => r.AlwaysAnd).Select(r => r.Rule)] };
        var others = rules.Where(r => !r.AlwaysAnd).Select(r => r.Rule).ToList();

        if (others.Count == 1)
        {
            root.Children.Add(others[0]);
        }
        else if (others.Count > 1)
        {
            root.Children.Add(new FilterGroupDto { Op = FilterCombination.Or, Children = [.. others] });
        }

        return root;
    }

    private static IEnumerable<FilterRuleDto> MergeLibraryStatements(List<SeriesFilterStatementDto> statements)
    {
        var include = new List<string>();
        var exclude = new List<string>();

        foreach (var statement in statements.Where(s => s.Field == SeriesFilterField.Libraries))
        {
            var ids = statement.Value.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
            if (statement.Comparison is FilterComparison.Equal or FilterComparison.Contains)
            {
                include.AddRange(ids);
            }
            else
            {
                exclude.AddRange(ids);
            }
        }

        if (include.Count > 0)
        {
            yield return LibraryRule(FilterComparison.Contains, include);
        }

        if (exclude.Count > 0)
        {
            yield return LibraryRule(FilterComparison.NotContains, exclude);
        }
    }

    private static FilterRuleDto LibraryRule(FilterComparison comparison, List<string> ids)
    {
        return SeriesFieldKeys.Rule(SeriesFilterField.Libraries, comparison, string.Join(',', ids.Distinct()));
    }

    private static FilterRuleDto ToRule(SeriesFilterStatementDto statement)
    {
        // v2 ignored the comparison on Want to Read
        var comparison = statement.Field == SeriesFilterField.WantToRead ? FilterComparison.Equal : statement.Comparison;

        return SeriesFieldKeys.Rule(statement.Field, comparison, statement.Value);
    }

    private sealed record ConvertedRule(FilterRuleDto Rule, bool AlwaysAnd);
}
