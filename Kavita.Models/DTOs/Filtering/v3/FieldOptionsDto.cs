using System.Collections.Generic;
using System.Text.Json.Serialization;
using Kavita.Models.Helpers;

namespace Kavita.Models.DTOs.Filtering.v3;
#nullable enable

/// <summary>
/// Where a client gets the values a field can be set to
/// </summary>
public sealed record FieldOptionsDto
{
    [JsonConverter(typeof(CamelCaseEnumConverter<FilterOptionSource>))]
    public FilterOptionSource Source { get; init; }
    /// <summary>
    /// Filled only when <see cref="Source"/> is <see cref="FilterOptionSource.Inline"/>
    /// </summary>
    public IList<FilterOptionDto> Values { get; init; } = [];
}
