using System.Collections.Frozen;
using Kavita.Models.DTOs.Filtering.v2;
using Kavita.Models.DTOs.Filtering.v2.SortFields;
using Kavita.Models.DTOs.Filtering.v3;

namespace Kavita.Database.Extensions.Filters.v3;

/// <summary>
/// The string keys saved filters use for Series fields and sorts
/// </summary>
/// <remarks>Keys come from the enum names and are stored in users' saved filters, so renaming a member breaks them</remarks>
public static class SeriesFieldKeys
{
    private const string Entity = "series";

    // CollapseSeriesRelationships is FilterV3Dto.CollapseSeriesRelationships in v3, not a rule
    public static readonly FrozenDictionary<SeriesFilterField, string> Fields =
        FilterKeyBuilder.Build(Entity, SeriesFilterField.CollapseSeriesRelationships);

    public static readonly FrozenDictionary<string, SeriesFilterField> FieldsByKey =
        Fields.ToFrozenDictionary(kv => kv.Value, kv => kv.Key);

    public static readonly FrozenDictionary<SeriesSortField, string> Sorts = FilterKeyBuilder.Build<SeriesSortField>(Entity);

    public static readonly FrozenDictionary<string, SeriesSortField> SortsByKey =
        Sorts.ToFrozenDictionary(kv => kv.Value, kv => kv.Key);

    public static FilterRuleDto Rule(SeriesFilterField field, FilterComparison comparison, string value)
    {
        return new FilterRuleDto { Field = Fields[field], Comparison = comparison, Value = value };
    }

    public static FilterSortDto Sort(SeriesSortField field, bool isAscending = true)
    {
        return new FilterSortDto { Field = Sorts[field], IsAscending = isAscending };
    }
}
