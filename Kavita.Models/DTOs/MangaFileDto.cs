using System;
using Kavita.Models.Entities.Enums;
using System.ComponentModel.DataAnnotations;

namespace Kavita.Models.DTOs;
#nullable enable

public sealed record MangaFileDto
{
    public int Id { get; init; }
    public int ChapterId { get; init; }
    /// <summary>
    /// Absolute path to the archive file (normalized)
    /// </summary>
    public string FilePath { get; init; } = default!;
    /// <summary>
    /// Number of pages for the given file
    /// </summary>
    public int Pages { get; init; }
    /// <summary>
    /// How many bytes make up this file
    /// </summary>
    public long Bytes { get; init; }
    [EnumDataType(typeof(MangaFormat))]
    public MangaFormat Format { get; init; }
    public DateTime Created { get; init; }
    /// <summary>
    /// File extension
    /// </summary>
    public string? Extension { get; set; }
    /// <summary>
    /// A hash of the document using Koreader's unique hashing algorithm
    /// </summary>
    public string? KoreaderHash { get; set; }

}
