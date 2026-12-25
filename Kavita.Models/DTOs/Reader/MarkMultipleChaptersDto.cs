using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;

namespace Kavita.Models.DTOs.Reader;
#nullable enable

public sealed record MarkMultipleChaptersDto
{
    /// <summary>
    /// The chapters can belong to different series
    /// </summary>
    [Required]
    [MinLength(1)]
    public required IReadOnlyList<int> ChapterIds { get; init; }
    /// <summary>
    /// If true, generates a new reading session for each series, based on the estimated time from the current progress
    /// till the end. Not used when marking as unread
    /// </summary>
    public bool GenerateReadingSession { get; init; }
}
