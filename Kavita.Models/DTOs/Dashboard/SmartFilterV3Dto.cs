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
    /// <summary>
    /// Shared with every user on the server
    /// </summary>
    public bool Promoted { get; set; }
    /// <summary>
    /// Username of the user the filter belongs to
    /// </summary>
    public string? Owner { get; set; }
}
