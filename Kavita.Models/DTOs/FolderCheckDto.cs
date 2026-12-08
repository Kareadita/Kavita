using System.Collections.Generic;
using Kavita.Models.Entities.Enums;

namespace Kavita.Models.DTOs;
#nullable enable

/// <summary>
/// What a library root holds, so the admin can be told what will and will not be scanned before saving
/// </summary>
public sealed record FolderCheckDto
{
    public required string Path { get; init; }
    public bool Exists { get; init; }
    public bool Readable { get; init; }
    public bool IsEmpty { get; init; }
    /// <summary>
    /// Supported files sit directly in the root, where the scanner never looks
    /// </summary>
    public bool HasFilesAtRoot { get; init; }
    /// <summary>
    /// Supported files below the root, per file type group, whether or not the library reads that type
    /// </summary>
    public IList<FileTypeCountDto> FileCounts { get; init; } = [];
    /// <summary>
    /// Counting stopped early, so <see cref="FileCounts"/> are a floor
    /// </summary>
    public bool CountCapped { get; init; }
    /// <summary>
    /// Counting stopped because the folder was too slow to list, so a folder with no files counted may still hold some
    /// </summary>
    public bool TimedOut { get; init; }
    /// <summary>
    /// Folders below the root that could not be listed, so their files are missing from <see cref="FileCounts"/>
    /// </summary>
    public int UnreadableFolderCount { get; init; }

    /// <param name="Excluded">Of <paramref name="Count"/>, how many an exclude pattern skips</param>
    public sealed record FileTypeCountDto(FileTypeGroup FileTypeGroup, int Count, int Excluded);
}
