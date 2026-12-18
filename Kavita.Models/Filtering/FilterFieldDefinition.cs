using System.Collections.Frozen;
using Kavita.Models.DTOs.Filtering.v2;
using Kavita.Models.DTOs.Filtering.v3;
using Kavita.Models.Entities.Enums;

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
    /// <summary>
    /// v2 clients do not know the field, so a filter using it is not sent to them as v2
    /// </summary>
    public bool V3Only { get; init; }
    /// <summary>
    /// Set on people fields: the credit the rule and its options match
    /// </summary>
    public PersonRole? Role { get; init; }
}
