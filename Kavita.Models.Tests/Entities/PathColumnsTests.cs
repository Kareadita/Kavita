using Kavita.Models.Builders;
using Kavita.Models.Entities;

namespace Kavita.Models.Tests.Entities;

public class PathColumnsTests
{
    public static TheoryData<string, Func<string, string?>> PathColumns => new()
    {
        { nameof(FolderPath) + "." + nameof(FolderPath.Path), raw => new FolderPath { Path = raw }.Path },
        { nameof(MangaFile) + "." + nameof(MangaFile.FilePath), raw => new MangaFile { FilePath = raw }.FilePath },
        { nameof(MediaError) + "." + nameof(MediaError.FilePath), raw => new MediaError { Extension = "cbz", FilePath = raw }.FilePath },
        { nameof(Series) + "." + nameof(Series.FolderPath), raw =>
            {
                var series = new SeriesBuilder("Test").Build();
                series.FolderPath = raw;
                return series.FolderPath;
            }
        },
        { nameof(Series) + "." + nameof(Series.LowestFolderPath), raw =>
            {
                var series = new SeriesBuilder("Test").Build();
                series.LowestFolderPath = raw;
                return series.LowestFolderPath;
            }
        },
    };

    [Theory]
    [MemberData(nameof(PathColumns))]
    public void Setter_NormalizesPath(string column, Func<string, string?> assign)
    {
        Assert.True(assign("/manga//One Piece/a.cbz") == "/manga/One Piece/a.cbz", column);
    }

    [Theory]
    [MemberData(nameof(PathColumns))]
    public void Setter_BackslashesAndUnc_NormalizedOnlyOnWindows(string column, Func<string, string?> assign)
    {
        var onWindows = OperatingSystem.IsWindows();

        Assert.True(assign(@"G:\Kavita Library\a.cbz") == (onWindows ? "G:/Kavita Library/a.cbz" : @"G:\Kavita Library\a.cbz"), column);
        Assert.True(assign(@"\\Server\Share\a.cbz") == (onWindows ? "//Server/Share/a.cbz" : @"\\Server\Share\a.cbz"), column);
    }

    [Fact]
    public void SeriesFolderPath_Null_StaysNull()
    {
        var series = new SeriesBuilder("Test").Build();
        series.FolderPath = null;
        series.LowestFolderPath = null;

        Assert.Null(series.FolderPath);
        Assert.Null(series.LowestFolderPath);
    }
}
