using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;

namespace Kavita.Models.DTOs.Filtering.v3;
#nullable enable

/// <summary>
/// Asks for the values a searched field can take, such as the writers whose name contains "tom"
/// </summary>
public sealed record FilterOptionsRequestDto
{
    /// <summary>
    /// A field key whose catalogue entry has <c>options.source</c> <c>search</c>, such as <c>series.writers</c>
    /// </summary>
    [Required]
    public required string Field { get; init; }

    /// <summary>
    /// Text the label must contain, ignoring case and punctuation. Empty lists every value in label order
    /// </summary>
    public string? Query { get; init; }

    /// <summary>
    /// Resolve these values instead of searching, such as the ids held by a saved rule. Every match comes back in one
    /// response, ignoring <see cref="Query"/> and paging. A value the user cannot see, or that no longer exists, comes back with no row
    /// </summary>
    public IList<string>? Ids { get; init; }

    [Range(1, int.MaxValue)]
    public int PageNumber { get; init; } = 1;

    [Range(1, 100)]
    public int PageSize { get; init; } = 20;
}
