using Kavita.Models.DTOs.Filtering.v2;
using Kavita.Models.DTOs.Filtering.v2.Requests;
using System.ComponentModel.DataAnnotations;

namespace Kavita.Models.DTOs.Dashboard;

public sealed record SmartFilterDto
{
    public int Id { get; set; }
    public required string Name { get; set; }
    /// <summary>
    /// This is the Filter url encoded. It is decoded and reconstructed into a <see cref="SeriesFilterV2Dto"/>
    /// </summary>
    public required string Filter { get; set; }
    /// <summary>
    /// The underlying type which drives which API and entity to expect
    /// </summary>
    [EnumDataType(typeof(FilterEntityType))]
    public required FilterEntityType EntityType { get; set; }
    /// <summary>
    /// Shared with every user on the server
    /// </summary>
    public bool Promoted { get; set; }
    /// <summary>
    /// Username of the user the filter belongs to
    /// </summary>
    public string Owner { get; set; }
}