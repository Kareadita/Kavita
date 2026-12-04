using System.ComponentModel.DataAnnotations;
using Kavita.Models.Entities.Enums;

namespace Kavita.Models.DTOs.Stats.V3;
#nullable enable

/// <summary>
/// KavitaStats - Active client devices of one type, seen in the last 30 days
/// </summary>
public sealed record ClientDeviceTypeStatV3
{
    [EnumDataType(typeof(ClientDeviceType))]
    public ClientDeviceType ClientType { get; set; }
    public int ActiveCount { get; set; }
}
