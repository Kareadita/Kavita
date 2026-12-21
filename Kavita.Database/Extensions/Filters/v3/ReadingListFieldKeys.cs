using System.Collections.Frozen;
using Kavita.Models.DTOs.Filtering.v2;
using Kavita.Models.DTOs.Filtering.v2.FilterFields;
using Kavita.Models.DTOs.Filtering.v2.SortFields;
using Kavita.Models.DTOs.Filtering.v3;

namespace Kavita.Database.Extensions.Filters.v3;

/// <summary>
/// The string keys saved filters use for Reading List fields and sorts
/// </summary>
/// <remarks>Keys come from the enum names and are stored in users' saved filters, so renaming a member breaks them</remarks>
public static class ReadingListFieldKeys
{
    private const string Entity = "readingList";

    public static readonly FrozenDictionary<ReadingListFilterField, string> Fields = FilterKeyBuilder.Build<ReadingListFilterField>(Entity);

    public static readonly FrozenDictionary<string, ReadingListFilterField> FieldsByKey =
        Fields.ToFrozenDictionary(kv => kv.Value, kv => kv.Key);

    public static readonly FrozenDictionary<ReadingListSortField, string> Sorts = FilterKeyBuilder.Build<ReadingListSortField>(Entity);

    public static readonly FrozenDictionary<string, ReadingListSortField> SortsByKey =
        Sorts.ToFrozenDictionary(kv => kv.Value, kv => kv.Key);

    public static FilterRuleDto Rule(ReadingListFilterField field, FilterComparison comparison, string value)
    {
        return new FilterRuleDto { Field = Fields[field], Comparison = comparison, Value = value };
    }

    public static FilterSortDto Sort(ReadingListSortField field, bool isAscending = true)
    {
        return new FilterSortDto { Field = Sorts[field], IsAscending = isAscending };
    }
}
