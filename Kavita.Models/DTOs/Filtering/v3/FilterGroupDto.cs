using System.Collections.Generic;
using System.Text.Json.Serialization;
using Kavita.Models.DTOs.Filtering.v2;
using Kavita.Models.Helpers;

namespace Kavita.Models.DTOs.Filtering.v3;
#nullable enable

/// <summary>
/// Rules and nested groups joined by And or Or, kept in the order the user arranged them
/// </summary>
public sealed record FilterGroupDto : FilterNodeDto
{
    [JsonConverter(typeof(CamelCaseEnumConverter<FilterCombination>))]
    public FilterCombination Op { get; set; } = FilterCombination.And;

    public List<FilterNodeDto> Children { get; set; } = [];
}
