using System.ComponentModel.DataAnnotations;
using Kavita.Models.Entities.Enums;

namespace Kavita.Models.DTOs.Stats.V3;

/// <summary>
/// KavitaStats - Stored images grouped by where they came from
/// </summary>
public sealed record ImageOriginStat
{
    [EnumDataType(typeof(ImageOrigin))]
    public ImageOrigin Origin { get; set; }
    public int Count { get; set; }
}
