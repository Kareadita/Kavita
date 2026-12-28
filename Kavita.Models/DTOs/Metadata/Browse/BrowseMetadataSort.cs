using System.ComponentModel;

namespace Kavita.Models.DTOs.Metadata.Browse;
#nullable enable

public enum BrowseMetadataSort
{
    [Description("Name")]
    Name = 0,
    [Description("Series Count")]
    SeriesCount = 1,
    [Description("Chapter Count")]
    ChapterCount = 2,
}
