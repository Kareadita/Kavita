using System.ComponentModel.DataAnnotations;
using Kavita.Models.Entities.Enums;

namespace Kavita.Models.DTOs.Stats.V3;
#nullable enable

/// <summary>
/// A user's collections from one source. Kavita is a normal collection; any other is synced by Kavita+
/// </summary>
public sealed record CollectionSourceStatV3
{
    [EnumDataType(typeof(ScrobbleProvider))]
    public ScrobbleProvider Source { get; set; }
    public int Count { get; set; }
    /// <summary>
    /// Series on the source lists that Kavita could not find in the library
    /// </summary>
    public int MissingSeriesCount { get; set; }
}
