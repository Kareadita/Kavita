using System.Collections.Frozen;
using Kavita.Models.DTOs.Filtering.v2;
using Kavita.Models.DTOs.Filtering.v3;

namespace Kavita.Database.Extensions.Filters.v3;

/// <summary>
/// The string keys saved filters use for Chapter fields and sorts
/// </summary>
/// <remarks>Keys come from the enum names and are stored in users' saved filters, so renaming a member breaks them</remarks>
public static class ChapterFieldKeys
{
    private const string Entity = "chapter";

    public static readonly FrozenDictionary<ChapterFilterField, string> Fields = FilterKeyBuilder.Build<ChapterFilterField>(Entity);

    public static readonly FrozenDictionary<string, ChapterFilterField> FieldsByKey =
        Fields.ToFrozenDictionary(kv => kv.Value, kv => kv.Key);

    public static readonly FrozenDictionary<ChapterSortField, string> Sorts = FilterKeyBuilder.Build<ChapterSortField>(Entity);

    public static readonly FrozenDictionary<string, ChapterSortField> SortsByKey =
        Sorts.ToFrozenDictionary(kv => kv.Value, kv => kv.Key);

    public static FilterRuleDto Rule(ChapterFilterField field, FilterComparison comparison, string value)
    {
        return new FilterRuleDto { Field = Fields[field], Comparison = comparison, Value = value };
    }

    public static FilterSortDto Sort(ChapterSortField field, bool isAscending = true)
    {
        return new FilterSortDto { Field = Sorts[field], IsAscending = isAscending };
    }
}
