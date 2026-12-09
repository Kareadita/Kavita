using System.ComponentModel.DataAnnotations;
using Kavita.Models.Entities.Enums;

namespace Kavita.Models.DTOs.Stats.V3;
#nullable enable

/// <summary>
/// KavitaStats - Series with an id from one Kavita+ metadata provider
/// </summary>
public sealed record MatchProviderStatV3
{
    [EnumDataType(typeof(ScrobbleProvider))]
    public ScrobbleProvider Provider { get; set; }
    public int Count { get; set; }
}
