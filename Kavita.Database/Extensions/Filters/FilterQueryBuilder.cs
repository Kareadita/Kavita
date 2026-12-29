using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Linq.Expressions;
using System.Threading;
using System.Threading.Tasks;
using Kavita.Common;
using Kavita.Common.Extensions;
using Kavita.Database.Extensions.Filters.v3;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Query;
using Kavita.Models.DTOs.Filtering.v2;
using Kavita.Models.DTOs.Filtering.v3;
using Kavita.Models.Filtering;

namespace Kavita.Database.Extensions.Filters;

/// <summary>
/// Shared filter query building logic: the v2 Intersect/Union pattern, the v3 condition tree, and limit
/// </summary>
public static class FilterQueryBuilder
{
    /// <summary>
    /// Builds a filtered query by applying each statement via the provided dispatch function,
    /// combining results with Intersect (And) or Union (Or).
    /// </summary>
    /// <typeparam name="TEntity">The EF entity type (Series, Person, AppUserAnnotation, etc.)</typeparam>
    /// <typeparam name="TStatement">The statement DTO type</typeparam>
    /// <param name="filter">The filter DTO containing statements and combination mode</param>
    /// <param name="query">The base IQueryable</param>
    /// <param name="buildGroup">
    /// Entity-specific dispatch: given a statement and the base query, returns a filtered query.
    /// This is where the field switch and value converter live.
    /// </param>
    /// <param name="preProcess">
    /// Optional hook called before statement processing. Used for one-off cases
    /// like injecting additional statements based on existing ones.
    /// </param>
    public static IQueryable<TEntity> Apply<TEntity, TStatement>(
        IFilterDto<TStatement> filter,
        IQueryable<TEntity> query,
        Func<TStatement, IQueryable<TEntity>, IQueryable<TEntity>> buildGroup,
        Action<IFilterDto<TStatement>>? preProcess = null)
    {
        if (filter.Statements.Count == 0) return query;

        preProcess?.Invoke(filter);

        var queries = filter.Statements
            .Select(statement => buildGroup(statement, query))
            .ToList();

        return filter.Combination == FilterCombination.And
            ? queries.Aggregate((q1, q2) => q1.Intersect(q2))
            : queries.Aggregate((q1, q2) => q1.Union(q2));
    }

    /// <summary>
    /// Filters the query by the request's scope and rule tree, as one Where
    /// </summary>
    /// <param name="ruleCondition">The condition for one rule. Null when the rule filters nothing</param>
    public static IQueryable<TEntity> ApplyTree<TEntity>(IQueryable<TEntity> query, FilterV3RequestDto request,
        Func<FilterRuleDto, Expression<Func<TEntity, bool>>?> ruleCondition)
    {
        var root = new FilterGroupDto
        {
            Op = FilterCombination.And,
            Children = [.. request.Scope, request.Filter.Root],
        };

        var condition = BuildCondition(root, ruleCondition);
        return condition == null ? query : query.Where(condition);
    }

    /// <summary>
    /// Joins the group's conditions with AndAlso or OrElse. Children that filter nothing (an empty group,
    /// "genres contains" with no genres) are left out, and a group of only those is null
    /// </summary>
    public static Expression<Func<TEntity, bool>>? BuildCondition<TEntity>(FilterGroupDto group,
        Func<FilterRuleDto, Expression<Func<TEntity, bool>>?> ruleCondition)
    {
        var parts = group.Children
            .Select(child => child switch
            {
                FilterGroupDto nested => BuildCondition(nested, ruleCondition),
                FilterRuleDto rule => ruleCondition(rule),
                _ => throw new ArgumentOutOfRangeException(nameof(group), child, null),
            })
            .OfType<Expression<Func<TEntity, bool>>>()
            .ToList();

        if (parts.Count == 0) return null;

        return group.Op == FilterCombination.And
            ? parts.Aggregate(AndAlso)
            : parts.Aggregate(OrElse);
    }

    public static Expression<Func<TEntity, bool>> AndAlso<TEntity>(Expression<Func<TEntity, bool>> left,
        Expression<Func<TEntity, bool>> right)
    {
        var body = ReplacingExpressionVisitor.Replace(right.Parameters[0], left.Parameters[0], right.Body);
        return Expression.Lambda<Func<TEntity, bool>>(Expression.AndAlso(left.Body, body), left.Parameters);
    }

    public static Expression<Func<TEntity, bool>> OrElse<TEntity>(Expression<Func<TEntity, bool>> left,
        Expression<Func<TEntity, bool>> right)
    {
        var body = ReplacingExpressionVisitor.Replace(right.Parameters[0], left.Parameters[0], right.Body);
        return Expression.Lambda<Func<TEntity, bool>>(Expression.OrElse(left.Body, body), left.Parameters);
    }

    public static Expression<Func<TEntity, bool>> Not<TEntity>(Expression<Func<TEntity, bool>> condition)
    {
        return Expression.Lambda<Func<TEntity, bool>>(Expression.Not(condition.Body), condition.Parameters);
    }

    /// <summary>
    /// The condition holds for every id, as with "must contain" on a list
    /// </summary>
    public static Expression<Func<TEntity, bool>> AllOf<TEntity, TId>(IEnumerable<TId> ids,
        Func<TId, Expression<Func<TEntity, bool>>> condition)
    {
        return ids.Select(condition).Aggregate(AndAlso);
    }

    /// <summary>
    /// <c>Compose(s => s.Name, n => n == "x")</c> is <c>s => s.Name == "x"</c>
    /// </summary>
    public static Expression<Func<TEntity, TResult>> Compose<TEntity, TValue, TResult>(Expression<Func<TEntity, TValue>> column,
        Expression<Func<TValue, TResult>> outer)
    {
        var body = ReplacingExpressionVisitor.Replace(outer.Parameters[0], column.Body, outer.Body);
        return Expression.Lambda<Func<TEntity, TResult>>(body, column.Parameters);
    }

    /// <summary>
    /// Parses a rule's value by the row's value type: an id list becomes <c>List&lt;int&gt;</c>, a year an <c>int</c>.
    /// "In the last 30" on a date becomes the date 30 days ago
    /// </summary>
    /// <exception cref="KavitaException">smart-filter-invalid when the value does not parse</exception>
    public static object ConvertValue(FilterFieldDefinition row, FilterRuleDto rule)
    {
        var value = rule.Value;
        try
        {
            return row.ValueType switch
            {
                FilterValueType.Text => value,
                FilterValueType.TextList => FilterV3Validator.SplitList(value).ToList(),
                FilterValueType.IdList or FilterValueType.EnumList => FilterV3Validator.SplitList(value).Select(int.Parse).ToList(),
                FilterValueType.Number => string.IsNullOrEmpty(value) ? 0f : value.AsFloat(),
                FilterValueType.Year => string.IsNullOrEmpty(value) ? 0 : int.Parse(value),
                FilterValueType.Days => int.Parse(value),
                FilterValueType.Date when rule.Comparison is FilterComparison.IsEmpty or FilterComparison.IsNotEmpty => DateTime.MinValue,
                FilterValueType.Date when rule.Comparison is FilterComparison.IsInLast or FilterComparison.IsNotInLast =>
                    DateTime.Today.AddDays(-int.Parse(value)),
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

    public static Expression<Func<TEntity, bool>> CompareText<TEntity>(Expression<Func<TEntity, string?>> column,
        FilterComparison comparison, string value)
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

        return Compose(column, predicate);
    }

    /// <summary>
    /// Compares by day: "equal 2024-01-05" matches any time that day, "after" starts the next day
    /// </summary>
    /// <param name="column">Null, or <see cref="DateTime.MinValue"/> (an unset date), only matches "is empty"</param>
    public static Expression<Func<TEntity, bool>> CompareDay<TEntity>(Expression<Func<TEntity, DateTime?>> column,
        FilterComparison comparison, DateTime value)
    {
        var unset = DateTime.MinValue;
        var day = value.Date;
        var nextDay = day.AddDays(1);
        Expression<Func<DateTime?, bool>> predicate = comparison switch
        {
            FilterComparison.Equal => d => d != unset && d >= day && d < nextDay,
            FilterComparison.NotEqual => d => d != unset && (d < day || d >= nextDay),
            FilterComparison.GreaterThan or FilterComparison.IsAfter => d => d != unset && d >= nextDay,
            FilterComparison.GreaterThanEqual or FilterComparison.IsInLast => d => d != unset && d >= day,
            FilterComparison.LessThan or FilterComparison.IsBefore or FilterComparison.IsNotInLast => d => d != unset && d < day,
            FilterComparison.LessThanEqual => d => d != unset && d < nextDay,
            FilterComparison.IsEmpty => d => d == null || d == unset,
            FilterComparison.IsNotEmpty => d => d != null && d != unset,
            _ => throw new ArgumentOutOfRangeException(nameof(comparison), comparison, null),
        };

        return Compose(column, predicate);
    }

    /// <returns>Null when there are no ids, since the rule then filters nothing</returns>
    public static Expression<Func<TEntity, bool>>? HasId<TEntity>(Expression<Func<TEntity, int>> column,
        FilterComparison comparison, IList<int> ids)
    {
        if (ids.Count == 0) return null;

        return comparison switch
        {
            FilterComparison.Equal or FilterComparison.Contains => Compose(column, id => ids.Contains(id)),
            FilterComparison.NotEqual or FilterComparison.NotContains => Compose(column, id => !ids.Contains(id)),
            FilterComparison.MustContains => AllOf(ids, wanted => Compose(column, id => id == wanted)),
            _ => throw new ArgumentOutOfRangeException(nameof(comparison), comparison, null),
        };
    }

    /// <summary>
    /// Equal and NotEqual allow a difference of 0.001
    /// </summary>
    public static Expression<Func<TEntity, bool>> CompareNumber<TEntity>(Expression<Func<TEntity, float>> column,
        FilterComparison comparison, float value)
    {
        Expression<Func<float, bool>> predicate = comparison switch
        {
            FilterComparison.Equal => v => (v - value < 0f ? value - v : v - value) < QueryableExtensions.DefaultTolerance,
            FilterComparison.NotEqual => v => (v - value < 0f ? value - v : v - value) > QueryableExtensions.DefaultTolerance,
            FilterComparison.GreaterThan => v => v > value,
            FilterComparison.GreaterThanEqual => v => v >= value,
            FilterComparison.LessThan => v => v < value,
            FilterComparison.LessThanEqual => v => v <= value,
            _ => throw new ArgumentOutOfRangeException(nameof(comparison), comparison, null),
        };

        return Compose(column, predicate);
    }

    /// <summary>
    /// Applies a row limit to the query. Use after sorting to preserve sort order.
    /// </summary>
    public static IQueryable<T> ApplyLimit<T>(this IQueryable<T> query, int limit)
    {
        return limit <= 0 ? query : query.Take(limit);
    }

    /// <summary>
    /// How many rows the query gives once <see cref="ApplyLimit{T}"/> is applied, without needing a sort
    /// </summary>
    public static async Task<int> CountWithLimitAsync<T>(this IQueryable<T> query, int limit, CancellationToken ct = default)
    {
        var count = await query.CountAsync(ct);

        return limit <= 0 ? count : Math.Min(count, limit);
    }
}
