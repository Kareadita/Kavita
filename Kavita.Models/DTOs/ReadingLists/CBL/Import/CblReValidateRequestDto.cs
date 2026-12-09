using System.ComponentModel.DataAnnotations;
using Kavita.Models.Entities.Enums.ReadingList;

namespace Kavita.Models.DTOs.ReadingLists.CBL.Import;
#nullable enable

/// <summary>
/// Request body for the re-validate endpoint
/// </summary>
public record CblReValidateRequestDto
{
    public string FileName { get; set; } = string.Empty;
    [EnumDataType(typeof(ReadingListProvider))]
    public ReadingListProvider Provider { get; set; } = ReadingListProvider.None;
    /// <summary>
    /// Repo path of a file saved from the CBL repo, so a renamed list from that file is found
    /// </summary>
    public string? RepoPath { get; set; }
    /// <summary>
    /// Download URL of a file saved from a URL, so a renamed list from that URL is found
    /// </summary>
    public string? DownloadUrl { get; set; }
}
