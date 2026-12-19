using Kavita.Models.Entities.Enums;

namespace Kavita.Models.Metadata;
#nullable enable

/// <summary>
/// A series' highest age rated chapter, with what is needed to name it
/// </summary>
public sealed record HighestRatedChapter(
    AgeRating AgeRating,
    string Range,
    string? TitleName,
    bool IsSpecial,
    string VolumeName,
    MangaFormat Format,
    LibraryType LibraryType);
