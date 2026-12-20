using System;
using System.Collections.Generic;
using System.Linq;
using System.Linq.Expressions;
using Microsoft.EntityFrameworkCore.Query;
using Kavita.Models.DTOs.Filtering.v2;
using Kavita.Models.DTOs.Filtering.v3;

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
    public static Expression<Func<TEntity, bool>> Compose<TEntity, TValue>(Expression<Func<TEntity, TValue>> column,
        Expression<Func<TValue, bool>> predicate)
    {
        var body = ReplacingExpressionVisitor.Replace(predicate.Parameters[0], column.Body, predicate.Body);
        return Expression.Lambda<Func<TEntity, bool>>(body, column.Parameters);
    }

    /// <summary>
    /// Compares by day: "equal 2024-01-05" matches any time that day, "after" starts the next day
    /// </summary>
    /// <param name="column">Null, or <see cref="DateTime.MinValue"/> (an unset date), never matches</param>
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
            FilterComparison.GreaterThanEqual => d => d != unset && d >= day,
            FilterComparison.LessThan or FilterComparison.IsBefore => d => d != unset && d < day,
            FilterComparison.LessThanEqual => d => d != unset && d < nextDay,
            _ => throw new ArgumentOutOfRangeException(nameof(comparison), comparison, null),
        };

        return Compose(column, predicate);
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
}
