using System.Text.Json.Serialization;
using Kavita.Models.Helpers;

namespace Kavita.Models.DTOs.Filtering.v3;
#nullable enable

public sealed record FilterCategoryOptionDto
{
    [JsonConverter(typeof(CamelCaseEnumConverter<FilterFieldCategory>))]
    public FilterFieldCategory Value { get; init; }
    public required string Label { get; init; }
}
