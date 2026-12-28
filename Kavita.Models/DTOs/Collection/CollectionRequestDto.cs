using System.ComponentModel.DataAnnotations;

namespace Kavita.Models.DTOs.Collection;
#nullable enable

/// <summary>
/// Which collections to return, and in what order. Equal counts are ordered by name
/// </summary>
public sealed record CollectionRequestDto
{
    /// <summary>
    /// Leave out promoted collections of other users
    /// </summary>
    public bool OwnedOnly { get; init; }
    /// <summary>
    /// Newest change first. Ignores <see cref="SortBy"/> and <see cref="IsAscending"/>
    /// </summary>
    public bool SortByLastModified { get; init; }
    [EnumDataType(typeof(CollectionSort))]
    public CollectionSort SortBy { get; init; } = CollectionSort.Name;
    public bool IsAscending { get; init; } = true;
    /// <summary>
    /// True for collections that sync from another site, false for those made in Kavita. Leave out for both
    /// </summary>
    public bool? IsSmart { get; init; }
}
