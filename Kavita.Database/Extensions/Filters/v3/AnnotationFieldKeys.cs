using System.Collections.Frozen;
using Kavita.Models.DTOs.Filtering.v2;
using Kavita.Models.DTOs.Filtering.v2.FilterFields;
using Kavita.Models.DTOs.Filtering.v2.SortFields;
using Kavita.Models.DTOs.Filtering.v3;

namespace Kavita.Database.Extensions.Filters.v3;

/// <summary>
/// The string keys saved filters use for Annotation fields and sorts
/// </summary>
/// <remarks>Keys come from the enum names and are stored in users' saved filters, so renaming a member breaks them</remarks>
public static class AnnotationFieldKeys
{
    private const string Entity = "annotation";

    public static readonly FrozenDictionary<AnnotationFilterField, string> Fields = FilterKeyBuilder.Build<AnnotationFilterField>(Entity);

    public static readonly FrozenDictionary<string, AnnotationFilterField> FieldsByKey =
        Fields.ToFrozenDictionary(kv => kv.Value, kv => kv.Key);

    public static readonly FrozenDictionary<AnnotationSortField, string> Sorts = FilterKeyBuilder.Build<AnnotationSortField>(Entity);

    public static readonly FrozenDictionary<string, AnnotationSortField> SortsByKey =
        Sorts.ToFrozenDictionary(kv => kv.Value, kv => kv.Key);

    public static FilterRuleDto Rule(AnnotationFilterField field, FilterComparison comparison, string value)
    {
        return new FilterRuleDto { Field = Fields[field], Comparison = comparison, Value = value };
    }

    public static FilterSortDto Sort(AnnotationSortField field, bool isAscending = true)
    {
        return new FilterSortDto { Field = Sorts[field], IsAscending = isAscending };
    }
}
