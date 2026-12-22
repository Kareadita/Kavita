using Kavita.Models.Entities.Enums;
using System.ComponentModel.DataAnnotations;

namespace Kavita.Models.DTOs;
#nullable enable

/// <summary>
/// A chapter shown away from its series, such as on the Person Profile page or in Chapter filter results
/// </summary>
public class StandaloneChapterDto : ChapterDto
{
    public int SeriesId { get; set; }
    public string SeriesName { get; set; } = string.Empty;
    public int LibraryId { get; set; }
    [EnumDataType(typeof(LibraryType))]
    public LibraryType LibraryType { get; set; }
    public string VolumeTitle { get; set; }
}