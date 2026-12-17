using System.Text.Json.Serialization;
using Kavita.Models.DTOs.Filtering.v2;
using Kavita.Models.Helpers;

namespace Kavita.Models.DTOs.Dashboard;
#nullable enable

public sealed record SmartFilterV3Dto
{
    public int Id { get; set; }
    public required string Name { get; set; }
    /// <summary>
    /// The kind of entity the filter returns
    /// </summary>
    [JsonConverter(typeof(CamelCaseEnumConverter<FilterEntityType>))]
    public required FilterEntityType Entity { get; set; }
    /// <summary>
    /// The encoded v3 filter. Null when the entity is not available in v3 yet
    /// </summary>
    public string? Filter { get; set; }
}
