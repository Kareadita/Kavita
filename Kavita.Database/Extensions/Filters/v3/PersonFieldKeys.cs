using System.Collections.Frozen;
using Kavita.Models.DTOs.Filtering.v2;
using Kavita.Models.DTOs.Filtering.v2.FilterFields;
using Kavita.Models.DTOs.Filtering.v2.SortFields;
using Kavita.Models.DTOs.Filtering.v3;

namespace Kavita.Database.Extensions.Filters.v3;

/// <summary>
/// The string keys saved filters use for Person fields and sorts
/// </summary>
/// <remarks>Keys come from the enum names and are stored in users' saved filters, so renaming a member breaks them</remarks>
public static class PersonFieldKeys
{
    private const string Entity = "person";

    public static readonly FrozenDictionary<PersonFilterField, string> Fields = FilterKeyBuilder.Build<PersonFilterField>(Entity);

    public static readonly FrozenDictionary<string, PersonFilterField> FieldsByKey =
        Fields.ToFrozenDictionary(kv => kv.Value, kv => kv.Key);

    public static readonly FrozenDictionary<PersonSortField, string> Sorts = FilterKeyBuilder.Build<PersonSortField>(Entity);

    public static readonly FrozenDictionary<string, PersonSortField> SortsByKey =
        Sorts.ToFrozenDictionary(kv => kv.Value, kv => kv.Key);

    public static FilterRuleDto Rule(PersonFilterField field, FilterComparison comparison, string value)
    {
        return new FilterRuleDto { Field = Fields[field], Comparison = comparison, Value = value };
    }

    public static FilterSortDto Sort(PersonSortField field, bool isAscending = true)
    {
        return new FilterSortDto { Field = Sorts[field], IsAscending = isAscending };
    }
}
