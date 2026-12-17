using System.ComponentModel.DataAnnotations;
using System.Text.Json.Serialization;
using Kavita.Models.DTOs.Filtering.v2;
using Kavita.Models.Helpers;

namespace Kavita.Models.DTOs.Filtering.v3;
#nullable enable

/// <summary>
/// A v3 filter: a tree of rules and groups that returns one kind of entity
/// </summary>
public sealed record FilterV3Dto
{
    public const int CurrentVersion = 3;

    [JsonPropertyName("v")]
    public int Version { get; set; } = CurrentVersion;

    public string? Name { get; set; }

    /// <summary>
    /// The kind of entity the filter returns
    /// </summary>
    [JsonConverter(typeof(CamelCaseEnumConverter<FilterEntityType>))]
    public FilterEntityType Entity { get; set; } = FilterEntityType.Series;

    [Required]
    public FilterGroupDto Root { get; set; } = new();

    public FilterSortDto? Sort { get; set; }

    /// <summary>
    /// Maximum rows returned. 0 means no limit
    /// </summary>
    [Range(0, int.MaxValue)]
    public int Limit { get; set; }

    /// <summary>
    /// Show only the parent of related series. Null uses the user's preference
    /// </summary>
    public bool? CollapseSeriesRelationships { get; set; }
}
