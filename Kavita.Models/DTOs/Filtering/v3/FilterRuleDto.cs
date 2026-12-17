using System.ComponentModel.DataAnnotations;
using System.Text.Json.Serialization;
using Kavita.Models.DTOs.Filtering.v2;
using Kavita.Models.Helpers;

namespace Kavita.Models.DTOs.Filtering.v3;
#nullable enable

/// <summary>
/// A single condition, such as "series.genres contains 12,14"
/// </summary>
public sealed record FilterRuleDto : FilterNodeDto
{
    /// <summary>
    /// Entity-qualified field key, such as <c>series.writers</c>
    /// </summary>
    [Required]
    public string Field { get; set; } = string.Empty;

    [JsonConverter(typeof(CamelCaseEnumConverter<FilterComparison>))]
    public FilterComparison Comparison { get; set; }

    /// <summary>
    /// The value as text. Lists of ids are comma separated
    /// </summary>
    public string Value { get; set; } = string.Empty;
}
