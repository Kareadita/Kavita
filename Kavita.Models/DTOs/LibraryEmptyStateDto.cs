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

    /// <param name="Outcome">How the last library scan ended, null when none has finished since upgrading to 0.9.2, including a library last scanned before it</param>
    /// <param name="FileTypes">The file types the library reads, which the folder checks' counts are judged against</param>
    /// <param name="FolderChecks">Only for <see cref="ScanOutcome.CompletedEmpty"/>, the other outcomes already name the problem</param>
    /// <param name="IsScanning">A scan of this library is queued or running, so <paramref name="Outcome"/> is about to change</param>
    public sealed record EmptyLibraryDto(int LibraryId, string LibraryName, ScanOutcome? Outcome, IList<FileTypeGroup> FileTypes,
        IList<FolderCheckDto> FolderChecks, bool IsScanning);
}
