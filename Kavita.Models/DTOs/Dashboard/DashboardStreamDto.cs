
using Kavita.Models.DTOs.Filtering.v2;
using Kavita.Models.Entities.Enums;
using System.ComponentModel.DataAnnotations;

namespace Kavita.Models.DTOs.Dashboard;
#nullable enable

public sealed record DashboardStreamDto
{
    public int Id { get; set; }
    public required string Name { get; set; }
    /// <summary>
    /// Is System Provided
    /// </summary>
    public bool IsProvided { get; set; }
    /// <summary>
    /// Sort Order on the Dashboard
    /// </summary>
    public int Order { get; set; }
    /// <summary>
    /// If Not IsProvided, the appropriate smart filter
    /// </summary>
    /// <remarks>Encoded v2 filter. Matches nothing when v2 cannot hold the filter, such as one with nested groups</remarks>
    public string? SmartFilterEncoded { get; set; }
    /// <summary>
    /// The same filter as an encoded v3 filter. Null when its entity is not available in v3 yet
    /// </summary>
    public string? SmartFilterV3 { get; set; }
    public int? SmartFilterId { get; set; }
    /// <summary>
    /// For system provided
    /// </summary>
    [EnumDataType(typeof(DashboardStreamType))]
    public DashboardStreamType StreamType { get; set; }
    public bool Visible { get; set; }
    /// <summary>
    /// For Smart Filters, this is the underlying FilterEntityType
    /// </summary>
    [EnumDataType(typeof(FilterEntityType))]
    public FilterEntityType EntityType { get; set; }
}