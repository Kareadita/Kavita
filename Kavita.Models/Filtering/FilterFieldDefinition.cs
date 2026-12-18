using System.Collections.Frozen;
using Kavita.Models.DTOs.Filtering.v2;
using Kavita.Models.DTOs.Filtering.v3;

namespace Kavita.Models.Filtering;
#nullable enable

public sealed record FilterFieldDefinition(
    string Key,
    FilterFieldCategory Category,
    FilterValueType ValueType,
    FrozenSet<FilterComparison> Comparisons,
    FilterOptionSource Options)
{
    /// <summary>
    /// The data only exists on servers with Kavita+
    /// </summary>
    public bool RequiresKavitaPlus { get; init; }
    /// <summary>
    /// Left out of a non-admin's catalogue and rejected in their filters
    /// </summary>
    public bool AdminOnly { get; init; }
    /// <summary>
    /// The field has a <c>filter-hint.</c> locale key describing its unit
    /// </summary>
    public bool HasHint { get; init; }
}
