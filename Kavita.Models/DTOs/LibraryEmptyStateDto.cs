using System.Collections.Generic;
using Kavita.Models.Entities.Enums;

namespace Kavita.Models.DTOs;
#nullable enable

/// <summary>
/// Whether the user can see any series and, for an admin who can't, why each library came up empty
/// </summary>
public sealed record LibraryEmptyStateDto
{
    public bool HasSeries { get; init; }
    /// <summary>
    /// Admin only, and only when <see cref="HasSeries"/> is false
    /// </summary>
    public IList<EmptyLibraryDto> Libraries { get; init; } = [];

    /// <param name="Outcome">How the last library scan ended, null when it has not finished one</param>
    /// <param name="FileTypes">The file types the library reads, which the folder checks' counts are judged against</param>
    /// <param name="FolderChecks">Only for <see cref="ScanOutcome.CompletedEmpty"/>, the other outcomes already name the problem</param>
    public sealed record EmptyLibraryDto(int LibraryId, string LibraryName, ScanOutcome? Outcome, IList<FileTypeGroup> FileTypes,
        IList<FolderCheckDto> FolderChecks);
}
