using System.ComponentModel.DataAnnotations;
using Kavita.Models.Entities.Enums.Audit;

namespace Kavita.Models.DTOs.Stats.V3;
#nullable enable

/// <summary>
/// Failed Kavita+ audit log entries of one category in the last 30 days
/// </summary>
public sealed record KavitaPlusFailureStatV3
{
    [EnumDataType(typeof(KavitaPlusAuditCategory))]
    public KavitaPlusAuditCategory Category { get; set; }
    public int Count { get; set; }
}
