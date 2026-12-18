using System.Collections.Generic;
using System.Text.Json.Serialization;
using Kavita.Models.DTOs.Filtering.v2;
using Kavita.Models.Helpers;

namespace Kavita.Models.DTOs.Filtering.v3;
#nullable enable

/// <summary>
/// A field a rule can use, with what it compares and where its values come from
/// </summary>
public sealed record FieldDefinitionDto
{
    /// <summary>
    /// Entity-qualified field key, such as <c>series.writers</c>
    /// </summary>
    public required string Key { get; init; }
    public required string Label { get; init; }
    [JsonConverter(typeof(CamelCaseEnumConverter<FilterEntityType>))]
    public FilterEntityType Entity { get; init; }
    [JsonConverter(typeof(CamelCaseEnumConverter<FilterFieldCategory>))]
    public FilterFieldCategory Category { get; init; }
    [JsonConverter(typeof(CamelCaseEnumConverter<FilterValueType>))]
    public FilterValueType ValueType { get; init; }
    /// <summary>
    /// The comparisons this field allows; labels are in <see cref="FieldCatalogueDto.Comparisons"/>
    /// </summary>
    [JsonConverter(typeof(CamelCaseEnumListConverter<FilterComparison>))]
    public required IList<FilterComparison> Comparisons { get; init; }
    public required FieldOptionsDto Options { get; init; }
    /// <summary>
    /// The unit or format the value is written in, such as "Days ago"
    /// </summary>
    public string? Hint { get; init; }
    /// <summary>
    /// Without Kavita+ the field has no data: "is empty" matches everything and other comparisons match nothing
    /// </summary>
    public bool RequiresKavitaPlus { get; init; }
}
