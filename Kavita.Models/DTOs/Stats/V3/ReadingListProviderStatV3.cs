using System.ComponentModel.DataAnnotations;
using Kavita.Models.Entities.Enums.ReadingList;

namespace Kavita.Models.DTOs.Stats.V3;
#nullable enable

/// <summary>
/// KavitaStats - A user's reading lists from one provider
/// </summary>
public sealed record ReadingListProviderStatV3
{
    [EnumDataType(typeof(ReadingListProvider))]
    public ReadingListProvider Provider { get; set; }
    public int Count { get; set; }
}
