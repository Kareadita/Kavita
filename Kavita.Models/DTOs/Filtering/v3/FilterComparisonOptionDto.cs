using System.Text.Json.Serialization;
using Kavita.Models.DTOs.Filtering.v2;
using Kavita.Models.Helpers;

namespace Kavita.Models.DTOs.Filtering.v3;
#nullable enable

public sealed record FilterComparisonOptionDto
{
    [JsonConverter(typeof(CamelCaseEnumConverter<FilterComparison>))]
    public FilterComparison Value { get; init; }
    public required string Label { get; init; }
}
