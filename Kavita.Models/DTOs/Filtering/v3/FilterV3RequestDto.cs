using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;

namespace Kavita.Models.DTOs.Filtering.v3;
#nullable enable

/// <summary>
/// A filter request from a page: the page's own limits plus the filter the user built
/// </summary>
public sealed record FilterV3RequestDto
{
    /// <summary>
    /// Rules the page itself adds, such as <c>series.wantToRead equal true</c> on the Want to Read page or
    /// <c>series.collectionTags contains 4</c> on a collection's page. Every result must match all of them, whatever
    /// <see cref="Filter"/> holds, and they are not part of the user's filter, so they are never shown or saved with it
    /// </summary>
    public List<FilterRuleDto> Scope { get; set; } = [];

    /// <summary>
    /// The filter the user built or opened: its rules and groups, sort, limit and series relationship setting.
    /// This is what gets saved as a smart filter
    /// </summary>
    [Required]
    public FilterV3Dto Filter { get; set; } = new();

    /// <summary>
    /// Makes the Random sort repeatable: requests with the same seed get the same order, so pages don't repeat or skip results.
    /// Without it, every request gets a new order. Other sorts ignore it
    /// </summary>
    [Range(0, int.MaxValue)]
    public int? Seed { get; set; }
}
