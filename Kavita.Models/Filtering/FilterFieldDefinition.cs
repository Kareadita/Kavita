using System.Collections.Frozen;
using Kavita.Models.DTOs.Filtering.v2;
using Kavita.Models.DTOs.Filtering.v3;

namespace Kavita.Models.Filtering;
#nullable enable

public sealed record FilterFieldDefinition(
    string Key,
    FilterValueType ValueType,
    FrozenSet<FilterComparison> Comparisons,
    FilterOptionSource Options);
