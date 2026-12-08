using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using Kavita.Models.Entities.Enums;

namespace Kavita.Models.DTOs;
#nullable enable

public sealed record CheckFoldersDto
{
    /// <summary>
    /// Absolute folder paths on the server
    /// </summary>
    [Required]
    [MinLength(1)]
    public required ICollection<string> Roots { get; init; }
    /// <summary>
    /// The library's exclude patterns, applied the way the scanner applies them
    /// </summary>
    public ICollection<string> ExcludePatterns { get; init; } = [];
    /// <summary>
    /// The library's type: outside Image libraries the scanner skips cover images, so they are not counted
    /// </summary>
    [EnumDataType(typeof(LibraryType))]
    public LibraryType LibraryType { get; init; }
}
