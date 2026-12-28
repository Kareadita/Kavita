using System.ComponentModel.DataAnnotations;
using Kavita.Common.Helpers;

namespace Kavita.Models.DTOs.Metadata.Browse;
#nullable enable

/// <summary>
/// Which genres or tags to return, and in what order. Equal counts are ordered by name
/// </summary>
public sealed class BrowseMetadataRequestDto : UserParams
{
    /// <summary>
    /// Only names that contain this text. Case does not matter
    /// </summary>
    public string? Name { get; init; }
    [EnumDataType(typeof(BrowseMetadataSort))]
    public BrowseMetadataSort SortBy { get; init; } = BrowseMetadataSort.Name;
    public bool IsAscending { get; init; } = true;
}
