using System.Collections.Frozen;
using Kavita.Models.DTOs.Filtering.v2;
using Kavita.Models.DTOs.Filtering.v2.SortFields;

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
}
