using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;

namespace Kavita.Models.DTOs.ReadingLists.Request;
#nullable enable

/// <summary>
/// DTO for storing a new order for a whole reading list
/// </summary>
public sealed record UpdateReadingListOrderDto
{
    [Required] public int ReadingListId { get; init; }
    /// <summary>
    /// Ids of the list's items in their new order. Items left out move to the end, in the order they had. Ids of other lists are ignored
    /// </summary>
    [Required] [MinLength(1)] public IList<int> ReadingListItemIds { get; init; } = [];
}
