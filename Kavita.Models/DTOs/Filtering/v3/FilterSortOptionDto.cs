using System.Text.Json.Serialization;
using Kavita.Models.DTOs.Filtering.v2;
using Kavita.Models.Helpers;

namespace Kavita.Models.DTOs.Filtering.v3;
#nullable enable

public sealed record FilterSortOptionDto
{
    /// <summary>
    /// Entity-qualified sort key, such as <c>series.sortName</c>
    /// </summary>
    public required string Value { get; init; }
    public required string Label { get; init; }
    [JsonConverter(typeof(CamelCaseEnumConverter<FilterEntityType>))]
    public FilterEntityType Entity { get; init; }
    public bool RequiresKavitaPlus { get; init; }
}
