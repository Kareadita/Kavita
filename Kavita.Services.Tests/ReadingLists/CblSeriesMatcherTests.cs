using Kavita.Models.Builders;
using Kavita.Models.DTOs.ReadingLists.CBL;
using Kavita.Models.DTOs.ReadingLists.CBL.Import;
using Kavita.Models.DTOs.ReadingLists.CBL.Internal;
using Kavita.Models.Entities;
using Kavita.Services.Builders;
using Kavita.Services.ReadingLists;
using Kavita.Services.Scanner;

namespace Kavita.Services.Tests.ReadingLists;

public class CblSeriesMatcherTests
{
    private const string SeriesName = "Fantastic Four";

    private int _nextId = 1;

    [Theory]
    [InlineData("1", "1")]
    [InlineData("01", "1")]
    [InlineData("1.0", "1")]
    [InlineData("5", "4-6")]
    [InlineData("5AU", "5AU")]
    [InlineData("5au", "5AU")]
    [InlineData("19.hu", "19.HU")]
    [InlineData("½", "0.5")]
    [InlineData("0½", "0.5")]
    [InlineData("1½", "1.5")]
    [InlineData("∞", "∞")]
    [InlineData("PR-10", "PR-10")]
    [InlineData("0", null)]
    [InlineData("19", null)]
    [InlineData("1A", null)]
    public void ResolveAll_IssueNumber_MatchesChapter(string number, string? expectedRange)
    {
        var series = CreateSeries(SeriesName, Volume(Parser.LooseLeafVolume,
            "5AU", "19.HU", "∞", "PR-10", "1", "4-6", "0.5", "1.5"));

        var (match, result) = ResolveSingle(series, new ParsedCblItem { SeriesName = SeriesName, Number = number });

        if (expectedRange == null)
        {
            Assert.Null(match);
            Assert.Equal(CblImportReason.ChapterMissing, result.Reason);
            return;
        }

        Assert.NotNull(match);
        Assert.Equal(expectedRange, result.ChapterNumber);
    }

    [Fact]
    public void ResolveAll_IssueZeroSpelledDifferently_SkipsNonNumericChaptersStoredAsZero()
    {
        var series = CreateSeries(SeriesName, Volume(Parser.LooseLeafVolume, "5AU", "∞", "0"));

        var (match, result) = ResolveSingle(series, new ParsedCblItem { SeriesName = SeriesName, Number = "00" });

        Assert.NotNull(match);
        Assert.Equal("0", result.ChapterNumber);
    }

    [Fact]
    public void ResolveAll_NoVolume_PrefersLooseLeafOverNumberedVolume()
    {
        var looseLeaf = Volume(Parser.LooseLeafVolume, "1");
        var volumeTwo = Volume("2", "1");
        var series = CreateSeries(SeriesName, volumeTwo, looseLeaf);

        var (match, _) = ResolveSingle(series, new ParsedCblItem { SeriesName = SeriesName, Number = "1" });

        Assert.NotNull(match);
        Assert.Equal(looseLeaf.Id, match.VolumeId);
    }

    [Fact]
    public void ResolveAll_RequestedVolume_DoesNotSearchOtherVolumes()
    {
        var series = CreateSeries(SeriesName, Volume("1", "1"), Volume("2", "2"));

        var (match, result) = ResolveSingle(series,
            new ParsedCblItem { SeriesName = SeriesName, Volume = "1", Number = "2" });

        Assert.Null(match);
        Assert.Equal(CblImportReason.ChapterMissing, result.Reason);
    }

    [Fact]
    public void ResolveAll_RequestedVolumeMissing_ReportsVolumeMissing()
    {
        var series = CreateSeries(SeriesName, Volume("1", "1"));

        var (match, result) = ResolveSingle(series,
            new ParsedCblItem { SeriesName = SeriesName, Volume = "3", Number = "1" });

        Assert.Null(match);
        Assert.Equal(CblImportReason.VolumeMissing, result.Reason);
    }

    [Fact]
    public void ResolveAll_AlternateSeries_IssueZero_SkipsNonNumericChaptersStoredAsZero()
    {
        var volume = Volume(Parser.LooseLeafVolume, "5AU", "∞");
        CreateSeries("Avengers", volume);
        foreach (var chapter in volume.Chapters)
        {
            chapter.AlternateSeries = SeriesName;
        }

        var item = new ParsedCblItem { SeriesName = SeriesName, Number = "0" };
        var results = CblSeriesMatcher.ResolveAll([item], [], [], [], [.. volume.Chapters]);

        Assert.Null(results[item.Order].Match);
    }

    private static (MatchedItem? Match, CblBookResult Result) ResolveSingle(Series series, ParsedCblItem item)
    {
        return CblSeriesMatcher.ResolveAll([item], [], [], [series], [])[item.Order];
    }

    private Volume Volume(string name, params string[] ranges)
    {
        var volume = new VolumeBuilder(name).Build();
        volume.Id = _nextId++;

        foreach (var range in ranges)
        {
            var chapter = new ChapterBuilder(range, range).WithId(_nextId++).Build();
            chapter.Volume = volume;
            chapter.VolumeId = volume.Id;
            volume.Chapters.Add(chapter);
        }

        return volume;
    }

    private Series CreateSeries(string name, params Volume[] volumes)
    {
        var builder = new SeriesBuilder(name);
        foreach (var volume in volumes)
        {
            builder.WithVolume(volume);
        }

        var series = builder.Build();
        series.Id = _nextId++;

        foreach (var volume in volumes)
        {
            volume.Series = series;
            volume.SeriesId = series.Id;
        }

        return series;
    }
}
