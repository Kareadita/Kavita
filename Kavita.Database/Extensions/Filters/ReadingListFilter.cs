using System;
using System.Collections.Generic;
using System.Linq;
using System.Linq.Expressions;
using Kavita.Models.DTOs.Filtering.v2;
using Kavita.Models.Entities.Enums;
using Kavita.Models.Entities.Enums.ReadingList;
using Kavita.Models.Entities.ReadingLists;
using Microsoft.EntityFrameworkCore;
using static Kavita.Database.Extensions.Filters.FilterQueryBuilder;

namespace Kavita.Database.Extensions.Filters;

/// <summary>
/// The v3 Reading List filter rules. Each returns the condition a list must meet, or null when it filters nothing
/// </summary>
/// <remarks>Lists from a request go through <c>EF.Parameter</c>, see <see cref="ChapterFilter"/></remarks>
public static class ReadingListFilter
{
    public static Expression<Func<ReadingList, bool>>? HasTitle(FilterComparison comparison, string title)
    {
        if (string.IsNullOrEmpty(title)) return null;

        return CompareText<ReadingList>(r => r.Title, comparison, title);
    }

    public static Expression<Func<ReadingList, bool>> HasReleaseYear(FilterComparison comparison, int year)
    {
        return comparison switch
        {
            FilterComparison.Equal => r => r.StartingYear == year,
            FilterComparison.NotEqual => r => r.StartingYear != year,
            FilterComparison.GreaterThan or FilterComparison.IsAfter => r => r.StartingYear > year,
            FilterComparison.GreaterThanEqual => r => r.StartingYear >= year,
            FilterComparison.LessThan or FilterComparison.IsBefore => r => r.StartingYear < year,
            FilterComparison.LessThanEqual => r => r.StartingYear <= year,
            FilterComparison.IsInLast => r => r.StartingYear >= DateTime.Now.Year - year,
            FilterComparison.IsNotInLast => r => r.StartingYear < DateTime.Now.Year - year,
            FilterComparison.IsEmpty => r => r.StartingYear == 0,
            FilterComparison.IsNotEmpty => r => r.StartingYear != 0,
            _ => throw new ArgumentOutOfRangeException(nameof(comparison), comparison, null),
        };
    }

    public static Expression<Func<ReadingList, bool>> HasItemCount(FilterComparison comparison, float count)
    {
        return CompareNumber<ReadingList>(r => r.Items.Count, comparison, count);
    }

    public static Expression<Func<ReadingList, bool>> HasMissingCount(FilterComparison comparison, float count)
    {
        return CompareNumber<ReadingList>(r => r.TotalItemsAtImport - r.Items.Count, comparison, count);
    }

    public static Expression<Func<ReadingList, bool>>? HasProvider(FilterComparison comparison, IList<int> providers)
    {
        if (providers.Count == 0) return null;

        var values = providers.Select(p => (ReadingListProvider) p).ToList();
        return comparison switch
        {
            FilterComparison.Equal or FilterComparison.Contains => r => EF.Parameter(values).Contains(r.Provider),
            FilterComparison.NotEqual or FilterComparison.NotContains => r => !EF.Parameter(values).Contains(r.Provider),
            _ => throw new ArgumentOutOfRangeException(nameof(comparison), comparison, null),
        };
    }

    public static Expression<Func<ReadingList, bool>>? IsOwnedBy(FilterComparison comparison, IList<int> ownerIds)
    {
        return HasId<ReadingList>(r => r.AppUserId, comparison, ownerIds);
    }

    public static Expression<Func<ReadingList, bool>>? HasTags(FilterComparison comparison, IList<int> tags)
    {
        if (tags.Count == 0 && comparison is not (FilterComparison.IsEmpty or FilterComparison.IsNotEmpty)) return null;

        return comparison switch
        {
            FilterComparison.Equal or FilterComparison.Contains => r => r.Tags.Any(t => EF.Parameter(tags).Contains(t.Id)),
            FilterComparison.NotEqual or FilterComparison.NotContains => r => !r.Tags.Any(t => EF.Parameter(tags).Contains(t.Id)),
            FilterComparison.MustContains => AllOf<ReadingList, int>(tags, id => r => r.Tags.Any(t => t.Id == id)),
            FilterComparison.IsEmpty => r => !r.Tags.Any(),
            FilterComparison.IsNotEmpty => r => r.Tags.Any(),
            _ => throw new ArgumentOutOfRangeException(nameof(comparison), comparison, null),
        };
    }

    /// <summary>
    /// A person credited with the role on any chapter in the list
    /// </summary>
    public static Expression<Func<ReadingList, bool>>? HasPeople(FilterComparison comparison, IList<int> people, PersonRole role)
    {
        if (people.Count == 0 && comparison is not (FilterComparison.IsEmpty or FilterComparison.IsNotEmpty)) return null;

        return comparison switch
        {
            FilterComparison.Equal or FilterComparison.Contains => r => r.Items.Any(i =>
                i.Chapter.People.Any(p => p.Role == role && EF.Parameter(people).Contains(p.PersonId))),
            FilterComparison.NotEqual or FilterComparison.NotContains => r => !r.Items.Any(i =>
                i.Chapter.People.Any(p => p.Role == role && EF.Parameter(people).Contains(p.PersonId))),
            FilterComparison.MustContains => AllOf<ReadingList, int>(people, id => r => r.Items.Any(i =>
                i.Chapter.People.Any(p => p.Role == role && p.PersonId == id))),
            FilterComparison.IsEmpty => r => !r.Items.Any(i => i.Chapter.People.Any(p => p.Role == role)),
            FilterComparison.IsNotEmpty => r => r.Items.Any(i => i.Chapter.People.Any(p => p.Role == role)),
            _ => throw new ArgumentOutOfRangeException(nameof(comparison), comparison, null),
        };
    }
}
