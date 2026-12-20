using System.Collections.Generic;
using System.Text.Json.Serialization;
using Kavita.Models.DTOs.Filtering.v2;
using Kavita.Models.Helpers;

namespace Kavita.Models.DTOs.Filtering.v3;
#nullable enable

/// <summary>
/// The fields and sorts of one entity. A chapter filter also takes the series entity's fields
/// </summary>
public sealed record FilterEntityCatalogueDto
{
    [JsonConverter(typeof(CamelCaseEnumConverter<FilterEntityType>))]
    public FilterEntityType Value { get; init; }
    public required string Label { get; init; }
    /// <summary>
    /// Grouped by category in <see cref="FieldCatalogueDto.Categories"/> order, by label within one
    /// </summary>
    public required IList<FieldDefinitionDto> Fields { get; init; }
    /// <summary>
    /// By label
    /// </summary>
    public required IList<FilterSortOptionDto> Sorts { get; init; }
}
