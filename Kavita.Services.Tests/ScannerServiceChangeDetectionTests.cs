using System.Collections.Concurrent;
using Kavita.API.Database;
using Kavita.API.Services;
using Kavita.Models.Images;
using Kavita.API.Services.SignalR;
using Kavita.Common.Extensions;
using Kavita.Database;
using Kavita.Database.Tests;
using Kavita.Models.Builders;
using Kavita.Models.DTOs.SignalR;
using Kavita.Models.DTOs.SignalR.Bodies;
using Kavita.Models.Entities;
using Kavita.Models.Entities.Enums;
using Kavita.Models.Metadata;
using Kavita.Models.Parser;
using Kavita.Services.Scanner;
using Kavita.Services.Tests.Helpers;
using System.IO.Abstractions;
using System.IO.Compression;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using Xunit.Abstractions;

namespace Kavita.Services.Tests;

public class ScannerServiceChangeDetectionTests(ITestOutputHelper testOutputHelper) : AbstractDbTest(testOutputHelper)
{
    public static TheoryData<string, string[]> UnchangedLayouts => new()
    {
        {
            "NoChange Flat - Manga",
            [
                "Spice and Wolf/Spice and Wolf Vol. 1.cbz",
                "Spice and Wolf/Spice and Wolf Vol. 2.cbz",
                "Accel World/Accel World Vol. 1.cbz",
            ]
        },
        {
            "NoChange Publisher - Manga",
            [
                "VizMedia/Frieren - Beyond Journey's End/Frieren - Beyond Journey's End Vol. 1.cbz",
                "VizMedia/Seraph of the End/Seraph of the End Vol. 1.cbz",
                "YenPress/Spice and Wolf/Spice and Wolf Vol. 1.cbz",
            ]
        },
    };

    [Theory]
    [MemberData(nameof(UnchangedLayouts))]
    public async Task NoChange_SecondScanProcessesNothing(string testcase, string[] files)
    {
        var (unitOfWork, context, _) = await CreateDatabase();
        var (scanner, libraryId) = await ScanOnce(unitOfWork, testcase, files);

        var before = await LastFolderScanned(context, libraryId);
        await scanner.ScanLibrary(libraryId);

        Assert.Equal(before, await LastFolderScanned(context, libraryId));
    }

    [Fact]
    public async Task NoChange_VolumeFolders_SecondScanProcessesNothing()
    {
        var (unitOfWork, context, _) = await CreateDatabase();
        var (scanner, libraryId) = await ScanOnce(unitOfWork, "NoChange Volume Folders - Manga",
        [
            "Spice and Wolf/Spice and Wolf Vol. 1/Spice and Wolf Vol. 1 Ch. 0001.cbz",
            "Spice and Wolf/Spice and Wolf Vol. 2/Spice and Wolf Vol. 2 Ch. 0003.cbz",
        ]);

        var before = await LastFolderScanned(context, libraryId);
        await scanner.ScanLibrary(libraryId);

        Assert.Equal(before, await LastFolderScanned(context, libraryId));
    }

    [Fact]
    public async Task Scan_StoresEachFilesOwnWriteTime()
    {
        var (unitOfWork, context, _) = await CreateDatabase();
        var (scanner, libraryId) = await ScanOnce(unitOfWork, "Stores Write Time - Manga",
        [
            "Spice and Wolf/Spice and Wolf Vol. 1.cbz",
            "Spice and Wolf/Spice and Wolf Vol. 2.cbz",
        ]);
        await AssertStoredWriteTimesMatchDisk(context, libraryId);

        var root = await LibraryRoot(context, libraryId);
        File.SetLastWriteTimeUtc(Path.Join(root, "Spice and Wolf", "Spice and Wolf Vol. 2.cbz"), DateTime.UtcNow.AddMinutes(5));
        await scanner.ScanLibrary(libraryId);

        await AssertStoredWriteTimesMatchDisk(context, libraryId);
    }

    private static readonly string[] TwoVolumes =
    [
        "Spice and Wolf/Spice and Wolf Vol. 1.cbz",
        "Spice and Wolf/Spice and Wolf Vol. 2.cbz",
    ];

    [Fact]
    public async Task CopyOverWithOlderTimeAndOtherSize_IsPickedUp()
    {
        var (unitOfWork, context, _) = await CreateDatabase();
        var (scanner, libraryId) = await ScanOnce(unitOfWork, "Copy Over Older - Manga", TwoVolumes);
        var before = await LastFolderScanned(context, libraryId);

        var root = await LibraryRoot(context, libraryId);
        var seriesFolder = Path.Join(root, "Spice and Wolf");
        var folderTime = Directory.GetLastWriteTimeUtc(seriesFolder);
        var volume2 = Path.Join(seriesFolder, "Spice and Wolf Vol. 2.cbz");
        await File.WriteAllBytesAsync(volume2, new byte[1200]);
        File.SetLastWriteTimeUtc(volume2, DateTime.UtcNow.AddYears(-4));
        Directory.SetLastWriteTimeUtc(seriesFolder, folderTime);

        await scanner.ScanLibrary(libraryId);

        Assert.NotEqual(before, await LastFolderScanned(context, libraryId));
    }

    private static readonly Dictionary<string, ComicInfo> TwoVolumeComicInfos = new()
    {
        {"Spice and Wolf Vol. 1.cbz", new ComicInfo {Series = "Spice and Wolf", Volume = "1"}},
        {"Spice and Wolf Vol. 2.cbz", new ComicInfo {Series = "Spice and Wolf", Volume = "2"}},
    };

    [Fact]
    public async Task CopyOverWithOlderTimeAndMorePages_IsReReadOnceThenQuiet()
    {
        var (unitOfWork, context, _) = await CreateDatabase();
        var (scanner, libraryId) = await ScanOnce(unitOfWork, "Copy Over Re-Read - Manga", TwoVolumes, TwoVolumeComicInfos);

        var root = await LibraryRoot(context, libraryId);
        var volume2 = Path.Join(root, "Spice and Wolf", "Spice and Wolf Vol. 2.cbz");
        await using (var archive = await ZipFile.OpenAsync(volume2, ZipArchiveMode.Update))
        {
            using var page = new MemoryStream();
            await using (var source = await archive.Entries.First(e => e.Name.EndsWith(".png")).OpenAsync())
            {
                await source.CopyToAsync(page);
            }
            await using var target = await archive.CreateEntry("2.png").OpenAsync();
            await target.WriteAsync(page.ToArray());
        }
        File.SetLastWriteTimeUtc(volume2, DateTime.UtcNow.AddYears(-4));

        await scanner.ScanLibrary(libraryId);

        var file = await context.MangaFile.AsNoTracking().SingleAsync(f => f.FilePath == Parser.NormalizePath(volume2));
        Assert.Equal(2, file.Pages);
        Assert.Equal(new FileInfo(volume2).Length, file.Bytes);
        await AssertStoredWriteTimesMatchDisk(context, libraryId);

        var afterReRead = await LastFolderScanned(context, libraryId);
        await scanner.ScanLibrary(libraryId);
        Assert.Equal(afterReRead, await LastFolderScanned(context, libraryId));
    }

    [Fact]
    public async Task CopyOverWithOlderTime_NewComicInfoIsApplied()
    {
        var (unitOfWork, context, _) = await CreateDatabase();
        var comicInfos = new Dictionary<string, ComicInfo>
        {
            {"Spice and Wolf Vol. 1.cbz", new ComicInfo {Series = "Spice and Wolf", Volume = "1"}},
            {"Spice and Wolf Vol. 2.cbz", new ComicInfo {Series = "Spice and Wolf", Volume = "2", Title = "Old Title"}},
        };
        var (scanner, libraryId) = await ScanOnce(unitOfWork, "Copy Over ComicInfo - Manga", TwoVolumes, comicInfos);

        var root = await LibraryRoot(context, libraryId);
        var volume2 = Path.Join(root, "Spice and Wolf", "Spice and Wolf Vol. 2.cbz");
        using (var archive = ZipFile.Open(volume2, ZipArchiveMode.Update))
        {
            var entry = archive.GetEntry("ComicInfo.xml")!;
            string xml;
            using (var reader = new StreamReader(entry.Open()))
            {
                xml = await reader.ReadToEndAsync();
            }
            entry.Delete();
            await using var writer = new StreamWriter(archive.CreateEntry("ComicInfo.xml").Open());
            await writer.WriteAsync(xml.Replace("Old Title", "A Much Longer New Title"));
        }
        File.SetLastWriteTimeUtc(volume2, DateTime.UtcNow.AddYears(-4));

        await scanner.ScanLibrary(libraryId);

        var titleName = await context.Chapter.AsNoTracking()
            .Where(c => c.Files.Any(f => f.FilePath == Parser.NormalizePath(volume2)))
            .Select(c => c.TitleName)
            .SingleAsync();
        Assert.Equal("A Much Longer New Title", titleName);
    }

    [Fact]
    public async Task SameFileWithOlderTime_IsReReadOnceThenQuiet()
    {
        var (unitOfWork, context, _) = await CreateDatabase();
        var (scanner, libraryId) = await ScanOnce(unitOfWork, "Older Time Re-Read - Manga", TwoVolumes, TwoVolumeComicInfos);

        var root = await LibraryRoot(context, libraryId);
        File.SetLastWriteTimeUtc(Path.Join(root, "Spice and Wolf", "Spice and Wolf Vol. 2.cbz"), DateTime.UtcNow.AddYears(-4));

        await scanner.ScanLibrary(libraryId);
        await AssertStoredWriteTimesMatchDisk(context, libraryId);

        var afterReRead = await LastFolderScanned(context, libraryId);
        await scanner.ScanLibrary(libraryId);
        Assert.Equal(afterReRead, await LastFolderScanned(context, libraryId));
    }

    [Fact]
    public async Task NewFileWithOldTime_IsPickedUp()
    {
        var (unitOfWork, context, _) = await CreateDatabase();
        var scannerHelper = new ScannerHelper(unitOfWork, testOutputHelper);
        var (scanner, libraryId) = await ScanOnce(unitOfWork, "New File Old Time - Manga", TwoVolumes);

        var root = await LibraryRoot(context, libraryId);
        var seriesFolder = Path.Join(root, "Spice and Wolf");
        var folderTime = Directory.GetLastWriteTimeUtc(seriesFolder);
        await scannerHelper.Scaffold(root, ["Spice and Wolf/Spice and Wolf Vol. 3.cbz"]);
        File.SetLastWriteTimeUtc(Path.Join(seriesFolder, "Spice and Wolf Vol. 3.cbz"), DateTime.UtcNow.AddYears(-5));
        Directory.SetLastWriteTimeUtc(seriesFolder, folderTime);

        await scanner.ScanLibrary(libraryId);

        var seriesId = await SeriesId(context, libraryId, "Spice and Wolf");
        Assert.Equal(3, await SeriesFileCount(context, seriesId));
    }

    [Fact]
    public async Task NoStoredWriteTimes_SecondScanProcessesNothingAndFillsThem()
    {
        var (unitOfWork, context, _) = await CreateDatabase();
        var (scanner, libraryId) = await ScanOnce(unitOfWork, "Backfill Write Times - Manga", TwoVolumes);
        await context.MangaFile
            .Where(f => f.Chapter.Volume.Series.LibraryId == libraryId)
            .ExecuteUpdateAsync(s => s.SetProperty(f => f.FileLastWriteTimeUtc, (DateTime?) null));
        var before = await LastFolderScanned(context, libraryId);

        await scanner.ScanLibrary(libraryId);

        Assert.Equal(before, await LastFolderScanned(context, libraryId));
        await AssertStoredWriteTimesMatchDisk(context, libraryId);
    }

    [Fact]
    public async Task NonLibraryFileInFolder_SecondScanProcessesNothing()
    {
        var (unitOfWork, context, _) = await CreateDatabase();
        var (scanner, libraryId) = await ScanOnce(unitOfWork, "Non Library File - Manga", TwoVolumes);
        var root = await LibraryRoot(context, libraryId);
        await File.WriteAllTextAsync(Path.Join(root, "Spice and Wolf", "notes.txt"), "not a volume");
        var before = await LastFolderScanned(context, libraryId);

        await scanner.ScanLibrary(libraryId);

        Assert.Equal(before, await LastFolderScanned(context, libraryId));
    }

    [Fact]
    public async Task CoverImageInSeriesFolder_SecondScanProcessesNothing()
    {
        var (unitOfWork, context, _) = await CreateDatabase();
        var (scanner, libraryId) = await ScanOnce(unitOfWork, "Cover Image - Manga", [.. TwoVolumes, "Spice and Wolf/cover.jpg"]);
        var before = await LastFolderScanned(context, libraryId);

        await scanner.ScanLibrary(libraryId);

        Assert.Equal(before, await LastFolderScanned(context, libraryId));
    }

    private static async Task AssertStoredWriteTimesMatchDisk(DataContext context, int libraryId)
    {
        var files = await context.MangaFile.AsNoTracking()
            .Where(f => f.Chapter.Volume.Series.LibraryId == libraryId)
            .Select(f => new { f.FilePath, f.FileLastWriteTimeUtc })
            .ToListAsync();

        Assert.Equal(2, files.Count);
        Assert.All(files, f => Assert.Equal(File.GetLastWriteTimeUtc(f.FilePath), f.FileLastWriteTimeUtc));
    }

    private static readonly string[] SpecialsBesideVolumes =
    [
        "Spice and Wolf/Spice and Wolf Vol. 1/Spice and Wolf Vol. 1 Ch. 0001.cbz",
        "Spice and Wolf/Specials/Spice and Wolf SP01.cbz",
    ];

    [Fact]
    public async Task SpecialsBesideVolumeFolders_AreAdded()
    {
        var (unitOfWork, context, _) = await CreateDatabase();
        var (_, libraryId) = await ScanOnce(unitOfWork, "Specials Beside Volumes - Manga", SpecialsBesideVolumes);

        var series = await context.Series.AsNoTracking().SingleAsync(s => s.LibraryId == libraryId);
        Assert.Equal("Spice and Wolf", series.Name);
        Assert.Equal(["Spice and Wolf SP01.cbz", "Spice and Wolf Vol. 1 Ch. 0001.cbz"], await SeriesFileNames(context, series.Id));
    }

    [Fact]
    public async Task SpecialsBesideVolumeFolders_NoChange_SecondScanProcessesNothing()
    {
        var (unitOfWork, context, _) = await CreateDatabase();
        var (scanner, libraryId) = await ScanOnce(unitOfWork, "Specials Beside Volumes NoChange - Manga", SpecialsBesideVolumes);

        var before = await LastFolderScanned(context, libraryId);
        await scanner.ScanLibrary(libraryId);

        Assert.Equal(before, await LastFolderScanned(context, libraryId));
    }

    [Fact]
    public async Task SpecialsBesideVolumeFolders_VolumeFolderChanged_KeepsSpecials()
    {
        var (unitOfWork, context, _) = await CreateDatabase();
        var scannerHelper = new ScannerHelper(unitOfWork, testOutputHelper);
        var (scanner, libraryId) = await ScanOnce(unitOfWork, "Specials Beside Volumes Volume Changed - Manga", SpecialsBesideVolumes);

        var root = await LibraryRoot(context, libraryId);
        await scannerHelper.Scaffold(root, ["Spice and Wolf/Spice and Wolf Vol. 1/Spice and Wolf Vol. 1 Ch. 0002.cbz"]);
        Directory.SetLastWriteTime(Path.Join(root, "Spice and Wolf", "Spice and Wolf Vol. 1"), DateTime.Now.AddSeconds(2));
        await scanner.ScanLibrary(libraryId);

        var seriesId = await context.Series.Where(s => s.LibraryId == libraryId).Select(s => s.Id).SingleAsync();
        Assert.Equal(
            ["Spice and Wolf SP01.cbz", "Spice and Wolf Vol. 1 Ch. 0001.cbz", "Spice and Wolf Vol. 1 Ch. 0002.cbz"],
            await SeriesFileNames(context, seriesId));
    }

    [Fact]
    public async Task SpecialsBesideVolumeFolders_SpecialAdded_IsRead()
    {
        var (unitOfWork, context, _) = await CreateDatabase();
        var scannerHelper = new ScannerHelper(unitOfWork, testOutputHelper);
        var (scanner, libraryId) = await ScanOnce(unitOfWork, "Specials Beside Volumes Special Added - Manga", SpecialsBesideVolumes);

        var root = await LibraryRoot(context, libraryId);
        await scannerHelper.Scaffold(root, ["Spice and Wolf/Specials/Spice and Wolf SP02.cbz"]);
        Directory.SetLastWriteTime(Path.Join(root, "Spice and Wolf", "Specials"), DateTime.Now.AddSeconds(2));
        await scanner.ScanLibrary(libraryId);

        var seriesId = await context.Series.Where(s => s.LibraryId == libraryId).Select(s => s.Id).SingleAsync();
        Assert.Equal(
            ["Spice and Wolf SP01.cbz", "Spice and Wolf SP02.cbz", "Spice and Wolf Vol. 1 Ch. 0001.cbz"],
            await SeriesFileNames(context, seriesId));
    }

    private static readonly string[] TwoSeries =
    [
        "Accel World/Accel World Vol. 1.cbz",
        "Berserk/Berserk Vol. 1/Berserk Vol. 1 Ch. 0001.cbz",
        "Berserk/Berserk Vol. 2/Berserk Vol. 2 Ch. 0002.cbz",
    ];

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ScanLibrary_UnreadableSeriesFolder_ScansTheRestAndKeepsIt(bool forceUpdate)
    {
        var (unitOfWork, context, _) = await CreateDatabase();
        var scannerHelper = new ScannerHelper(unitOfWork, testOutputHelper);
        var (_, libraryId) = await ScanOnce(unitOfWork, $"Unreadable Series Folder {forceUpdate} - Manga", TwoSeries);
        var root = await LibraryRoot(context, libraryId);

        await scannerHelper.Scaffold(root, ["Accel World/Accel World Vol. 2.cbz"]);
        Directory.SetLastWriteTime(Path.Join(root, "Accel World"), DateTime.Now.AddSeconds(2));
        await ScannerWithUnreadable(unitOfWork, Path.Join(root, "Berserk")).ScanLibrary(libraryId, forceUpdate);

        Assert.Equal(["Accel World Vol. 1.cbz", "Accel World Vol. 2.cbz"],
            await SeriesFileNames(context, await SeriesId(context, libraryId, "Accel World")));
        Assert.Equal(["Berserk Vol. 1 Ch. 0001.cbz", "Berserk Vol. 2 Ch. 0002.cbz"],
            await SeriesFileNames(context, await SeriesId(context, libraryId, "Berserk")));
    }

    [Fact]
    public async Task ScanLibrary_UnreadableVolumeFolder_SeriesProcessedKeepsThatVolume()
    {
        var (unitOfWork, context, _) = await CreateDatabase();
        var scannerHelper = new ScannerHelper(unitOfWork, testOutputHelper);
        var (_, libraryId) = await ScanOnce(unitOfWork, "Unreadable Volume Folder - Manga", TwoSeries);
        var root = await LibraryRoot(context, libraryId);

        await scannerHelper.Scaffold(root, ["Berserk/Berserk Vol. 1/Berserk Vol. 1 Ch. 0003.cbz"]);
        Directory.SetLastWriteTime(Path.Join(root, "Berserk", "Berserk Vol. 1"), DateTime.Now.AddSeconds(2));
        await ScannerWithUnreadable(unitOfWork, Path.Join(root, "Berserk", "Berserk Vol. 2")).ScanLibrary(libraryId);

        Assert.Equal(["Berserk Vol. 1 Ch. 0001.cbz", "Berserk Vol. 1 Ch. 0003.cbz", "Berserk Vol. 2 Ch. 0002.cbz"],
            await SeriesFileNames(context, await SeriesId(context, libraryId, "Berserk")));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ScanLibrary_UnreadableSpecialsFolder_KeepsTheSeries(bool forceUpdate)
    {
        var (unitOfWork, context, _) = await CreateDatabase();
        var (_, libraryId) = await ScanOnce(unitOfWork, $"Unreadable Specials Folder {forceUpdate} - Manga",
        [
            "Spice and Wolf/Spice and Wolf Vol. 1 Ch. 0001.cbz",
            "Spice and Wolf/Specials/Spice and Wolf SP01.cbz",
        ]);
        var root = await LibraryRoot(context, libraryId);

        await ScannerWithUnreadable(unitOfWork, Path.Join(root, "Spice and Wolf", "Specials")).ScanLibrary(libraryId, forceUpdate);

        Assert.Equal(["Spice and Wolf SP01.cbz", "Spice and Wolf Vol. 1 Ch. 0001.cbz"],
            await SeriesFileNames(context, await SeriesId(context, libraryId, "Spice and Wolf")));
    }

    [Fact]
    public async Task ScanLibrary_NoChange_ListsEachFolderOnce()
    {
        var (unitOfWork, context, _) = await CreateDatabase();
        var (_, libraryId) = await ScanOnce(unitOfWork, "Lists Each Folder Once - Manga",
        [
            "Accel World/Accel World Vol. 1.cbz",
            "Berserk/Berserk Vol. 1/Berserk Vol. 1 Ch. 0001.cbz",
            "Spice and Wolf/Spice and Wolf Vol. 1.cbz",
        ]);
        var root = await LibraryRoot(context, libraryId);
        var calls = new FolderCalls(new FileSystem(), root);
        var scanner = new ScannerHelper(unitOfWork, testOutputHelper)
            .CreateServices(new DirectoryService(NullLogger<DirectoryService>.Instance, calls.FileSystem), calls.FileSystem);

        await scanner.ScanLibrary(libraryId);

        var rootFolder = root.TrimEnd('/');
        var expected = new[] { "Accel World", "Berserk", "Berserk/Berserk Vol. 1", "Spice and Wolf" }
            .ToDictionary(f => $"{rootFolder}/{f}", _ => 1);
        // CheckMounts lists the root once before the scan, to tell an empty or unreadable mount
        expected[rootFolder] = 2;
        Assert.Equal(expected.OrderBy(p => p.Key, StringComparer.Ordinal),
            calls.ListingsByFolder.OrderBy(p => p.Key, StringComparer.Ordinal));
        Assert.Empty(calls.ExistsByFolder.Keys.Where(f => f != rootFolder));
    }

    [Fact]
    public async Task ScanLibrary_UnreadableLibraryRoot_AbortsAndReportsIt()
    {
        var (unitOfWork, context, _) = await CreateDatabase();
        var (_, libraryId) = await ScanOnce(unitOfWork, "Unreadable Library Root - Manga", TwoSeries);
        var root = await LibraryRoot(context, libraryId);
        var eventHub = Substitute.For<IEventHub>();
        // A scan that went ahead without reading the root would remove this series
        Directory.Delete(Path.Join(root, "Accel World"), true);

        await ScannerWithUnreadable(unitOfWork, eventHub, root).ScanLibrary(libraryId);

        Assert.Equal(2, await context.Series.CountAsync(s => s.LibraryId == libraryId));
        Assert.Equal(3, await context.MangaFile.CountAsync(f => f.Chapter.Volume.Series.LibraryId == libraryId));
        var body = Assert.Single(RootFoldersUnreadableBodies(eventHub));
        Assert.Equal([root], body.Folders);
        Assert.Empty(UnreadableFoldersBodies(eventHub));
        Assert.Equal(ScanOutcome.RootUnreadable, await LastOutcome(context, libraryId));
    }

    [Fact]
    public async Task ScanSeries_UnreadableLibraryRoot_AbortsAndReportsIt()
    {
        var (unitOfWork, context, _) = await CreateDatabase();
        var (_, libraryId) = await ScanOnce(unitOfWork, "Unreadable Library Root Series - Manga", TwoSeries);
        var root = await LibraryRoot(context, libraryId);
        var eventHub = Substitute.For<IEventHub>();

        await ScannerWithUnreadable(unitOfWork, eventHub, root).ScanSeries(await SeriesId(context, libraryId, "Berserk"));

        Assert.Single(RootFoldersUnreadableBodies(eventHub));
        Assert.Empty(UnreadableFoldersBodies(eventHub));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ScanLibrary_UnreadableSeriesFolder_SendsUnreadableFoldersEvent(bool forceUpdate)
    {
        var (unitOfWork, context, _) = await CreateDatabase();
        var (_, libraryId) = await ScanOnce(unitOfWork, $"Unreadable Folder Event {forceUpdate} - Manga", TwoSeries);
        var root = await LibraryRoot(context, libraryId);
        var eventHub = Substitute.For<IEventHub>();

        await ScannerWithUnreadable(unitOfWork, eventHub, Path.Join(root, "Berserk")).ScanLibrary(libraryId, forceUpdate);

        var body = Assert.Single(UnreadableFoldersBodies(eventHub));
        Assert.Equal(libraryId, body.LibraryId);
        Assert.Equal([Parser.NormalizePath(Path.Join(root, "Berserk"))], body.Folders);
    }

    [Fact]
    public async Task ScanLibrary_UnreadableVolumeFolder_ReportsTheFolderOnce()
    {
        var (unitOfWork, context, _) = await CreateDatabase();
        var (_, libraryId) = await ScanOnce(unitOfWork, "Unreadable Volume Folder Event - Manga", TwoSeries);
        var root = await LibraryRoot(context, libraryId);
        var eventHub = Substitute.For<IEventHub>();

        await ScannerWithUnreadable(unitOfWork, eventHub, Path.Join(root, "Berserk", "Berserk Vol. 2")).ScanLibrary(libraryId);

        var body = Assert.Single(UnreadableFoldersBodies(eventHub));
        Assert.Equal([Parser.NormalizePath(Path.Join(root, "Berserk", "Berserk Vol. 2"))], body.Folders);
        Assert.Equal(1, body.FolderCount);
    }

    [Fact]
    public async Task ScanLibrary_UnreadableSpecialsFolder_ReportsTheSpecialsFolder()
    {
        var (unitOfWork, context, _) = await CreateDatabase();
        var (_, libraryId) = await ScanOnce(unitOfWork, "Unreadable Specials Folder Event - Manga",
        [
            "Spice and Wolf/Spice and Wolf Vol. 1 Ch. 0001.cbz",
            "Spice and Wolf/Specials/Spice and Wolf SP01.cbz",
        ]);
        var root = await LibraryRoot(context, libraryId);
        var eventHub = Substitute.For<IEventHub>();

        await ScannerWithUnreadable(unitOfWork, eventHub, Path.Join(root, "Spice and Wolf", "Specials")).ScanLibrary(libraryId);

        var body = Assert.Single(UnreadableFoldersBodies(eventHub));
        Assert.Equal([Parser.NormalizePath(Path.Join(root, "Spice and Wolf", "Specials"))], body.Folders);
    }

    [Fact]
    public async Task ScanSeries_UnreadableSubfolderWithKnownFile_KeepsItAndReportsTheSubfolder()
    {
        var (unitOfWork, context, _) = await CreateDatabase();
        var (_, libraryId) = await ScanOnce(unitOfWork, "Series Scan Unreadable Known Subfolder - Manga",
        [
            "Spice and Wolf/Spice and Wolf Vol. 1 Ch. 0001.cbz",
            "Spice and Wolf/Extra/Spice and Wolf Vol. 1 Ch. 0002.cbz",
        ]);
        var root = await LibraryRoot(context, libraryId);
        var seriesId = await SeriesId(context, libraryId, "Spice and Wolf");
        var eventHub = Substitute.For<IEventHub>();

        await ScannerWithUnreadable(unitOfWork, eventHub, Path.Join(root, "Spice and Wolf", "Extra")).ScanSeries(seriesId);

        Assert.Empty(RootFoldersUnreadableBodies(eventHub));
        var body = Assert.Single(UnreadableFoldersBodies(eventHub));
        Assert.Equal([Parser.NormalizePath(Path.Join(root, "Spice and Wolf", "Extra"))], body.Folders);
        Assert.Equal(["Spice and Wolf Vol. 1 Ch. 0001.cbz", "Spice and Wolf Vol. 1 Ch. 0002.cbz"], await SeriesFileNames(context, seriesId));
    }

    [Fact]
    public async Task ScanSeries_UnreadableSpecialsFolder_ReportsTheSpecialsFolder()
    {
        var (unitOfWork, context, _) = await CreateDatabase();
        var (_, libraryId) = await ScanOnce(unitOfWork, "Series Scan Unreadable Specials Folder - Manga",
        [
            "Spice and Wolf/Spice and Wolf Vol. 1 Ch. 0001.cbz",
            "Spice and Wolf/Specials/Spice and Wolf SP01.cbz",
        ]);
        var root = await LibraryRoot(context, libraryId);
        var seriesId = await SeriesId(context, libraryId, "Spice and Wolf");
        var eventHub = Substitute.For<IEventHub>();

        await ScannerWithUnreadable(unitOfWork, eventHub, Path.Join(root, "Spice and Wolf", "Specials")).ScanSeries(seriesId);

        var body = Assert.Single(UnreadableFoldersBodies(eventHub));
        Assert.Equal([Parser.NormalizePath(Path.Join(root, "Spice and Wolf", "Specials"))], body.Folders);
        Assert.Equal(["Spice and Wolf SP01.cbz", "Spice and Wolf Vol. 1 Ch. 0001.cbz"], await SeriesFileNames(context, seriesId));
    }

    [Fact]
    public async Task ScanSeries_SubfolderEmptied_RemovesItsChapter()
    {
        var (unitOfWork, context, _) = await CreateDatabase();
        var (scanner, libraryId) = await ScanOnce(unitOfWork, "Series Scan Emptied Subfolder - Manga",
        [
            "Spice and Wolf/Spice and Wolf Vol. 1 Ch. 0001.cbz",
            "Spice and Wolf/Extra/Spice and Wolf Vol. 1 Ch. 0002.cbz",
        ]);
        var root = await LibraryRoot(context, libraryId);
        var seriesId = await SeriesId(context, libraryId, "Spice and Wolf");
        File.Delete(Path.Join(root, "Spice and Wolf", "Extra", "Spice and Wolf Vol. 1 Ch. 0002.cbz"));

        await scanner.ScanSeries(seriesId);

        Assert.Equal(["Spice and Wolf Vol. 1 Ch. 0001.cbz"], await SeriesFileNames(context, seriesId));
    }

    [Fact]
    public async Task ScanLibrary_NoUnreadableFolders_SendsNoUnreadableFoldersEvent()
    {
        var (unitOfWork, context, _) = await CreateDatabase();
        var (_, libraryId) = await ScanOnce(unitOfWork, "No Unreadable Folder Event - Manga", TwoSeries);
        var eventHub = Substitute.For<IEventHub>();

        await ScannerWithUnreadable(unitOfWork, eventHub).ScanLibrary(libraryId);

        Assert.Empty(UnreadableFoldersBodies(eventHub));
    }

    private static List<UnreadableFoldersEventBodyDto> UnreadableFoldersBodies(IEventHub eventHub)
    {
        return BodiesWithCode<UnreadableFoldersEventBodyDto>(eventHub, MessageEventCode.UnreadableFolders);
    }

    private static List<RootFoldersUnreadableEventBodyDto> RootFoldersUnreadableBodies(IEventHub eventHub)
    {
        return BodiesWithCode<RootFoldersUnreadableEventBodyDto>(eventHub, MessageEventCode.RootFoldersUnreadable);
    }

    private static List<T> BodiesWithCode<T>(IEventHub eventHub, string code)
    {
        return eventHub.ReceivedCalls()
            .Where(c => c.GetMethodInfo().Name == nameof(IEventHub.SendMessageAsync))
            .Select(c => (SignalRMessageDto) c.GetArguments()[1]!)
            .Where(m => m.Code == code)
            .Select(m => (T) m.Body!)
            .ToList();
    }

    private ScannerService ScannerWithUnreadable(IUnitOfWork unitOfWork, params string[] folders)
    {
        return ScannerWithUnreadable(unitOfWork, null, folders);
    }

    private ScannerService ScannerWithUnreadable(IUnitOfWork unitOfWork, IEventHub? eventHub, params string[] folders)
    {
        var fs = UnreadableFolders.Wrap(new FileSystem(), folders);
        return new ScannerHelper(unitOfWork, testOutputHelper)
            .CreateServices(new DirectoryService(NullLogger<DirectoryService>.Instance, fs), fs, eventHub: eventHub);
    }

    private static Task<int> SeriesId(DataContext context, int libraryId, string name)
    {
        return context.Series.Where(s => s.LibraryId == libraryId && s.Name == name).Select(s => s.Id).SingleAsync();
    }

    private static async Task<List<string>> SeriesFileNames(DataContext context, int seriesId)
    {
        var paths = await context.MangaFile
            .Where(f => f.Chapter.Volume.SeriesId == seriesId)
            .Select(f => f.FilePath)
            .ToListAsync();

        return paths.Select(Path.GetFileName).Order().ToList()!;
    }

    /// <summary>
    /// A series with files in two top level folders has no common folder below the library root, so its
    /// LowestFolderPath is null and FolderPath names only the first folder
    /// </summary>
    [Fact]
    public async Task ScanSeries_FilesInTwoTopLevelFolders_KeepsBothFolders()
    {
        var (unitOfWork, context, _) = await CreateDatabase();
        var scannerHelper = new ScannerHelper(unitOfWork, testOutputHelper);
        var (scanner, libraryId) = await ScanOnce(unitOfWork, "ScanSeries Two Top Folders - Manga",
        [
            "Spice and Wolf/Spice and Wolf Vol. 1.cbz",
            "Spice and Wolf Extras/Spice and Wolf Vol. 2.cbz",
        ]);

        var series = await context.Series.AsNoTracking().SingleAsync(s => s.LibraryId == libraryId);
        Assert.Null(series.LowestFolderPath);

        var root = await LibraryRoot(context, libraryId);
        await scannerHelper.Scaffold(root, ["Spice and Wolf/Spice and Wolf Vol. 3.cbz"]);
        Directory.SetLastWriteTime(Path.Join(root, "Spice and Wolf"), DateTime.Now.AddSeconds(2));

        await scanner.ScanSeries(series.Id);

        var files = await context.MangaFile
            .Where(f => f.Chapter.Volume.SeriesId == series.Id)
            .Select(f => Path.GetFileName(f.FilePath))
            .ToListAsync();

        Assert.Equal(
            ["Spice and Wolf Vol. 1.cbz", "Spice and Wolf Vol. 2.cbz", "Spice and Wolf Vol. 3.cbz"],
            files.Order());
    }

    [Fact]
    public async Task ScanLibrary_FilesInTwoTopLevelFolders_DeletedFolderIsRemoved()
    {
        var (unitOfWork, context, _) = await CreateDatabase();
        var (scanner, libraryId) = await ScanOnce(unitOfWork, "Delete One Of Two Top Folders - Manga",
        [
            "Spice and Wolf/Spice and Wolf Vol. 1.cbz",
            "Spice and Wolf Extras/Spice and Wolf Vol. 2.cbz",
        ]);

        var series = await context.Series.AsNoTracking().SingleAsync(s => s.LibraryId == libraryId);
        Assert.Null(series.LowestFolderPath);

        // Delete the folder that is not FolderPath, so the remaining FolderPath key is unchanged
        var root = await LibraryRoot(context, libraryId);
        var deleted = Path.GetFileName(series.FolderPath) == "Spice and Wolf" ? "Spice and Wolf Extras" : "Spice and Wolf";
        Directory.Delete(Path.Join(root, deleted), true);

        await scanner.ScanLibrary(libraryId);

        var files = await context.MangaFile
            .Where(f => f.Chapter.Volume.SeriesId == series.Id)
            .Select(f => f.FilePath)
            .ToListAsync();

        Assert.All(files, f => Assert.DoesNotContain($"/{deleted}/", f));
        Assert.Single(files);
    }

    [Fact]
    public async Task ScanLibrary_SeriesInTwoLibraryRoots_KeepsFilesFromBoth()
    {
        var (unitOfWork, context, _) = await CreateDatabase();
        var scannerHelper = new ScannerHelper(unitOfWork, testOutputHelper);
        var library = await scannerHelper.GenerateScannerData("Series In Two Roots - Manga",
        [
            "Root 1/Spice and Wolf/Spice and Wolf Vol. 1.cbz",
            "Root 2/Spice and Wolf/Spice and Wolf Vol. 2.cbz",
        ], new Dictionary<string, ComicInfo>());

        var testDirectory = library.Folders.First().Path;
        library.Folders =
        [
            new FolderPath { Path = Path.Join(testDirectory, "Root 1") },
            new FolderPath { Path = Path.Join(testDirectory, "Root 2") },
        ];
        unitOfWork.LibraryRepository.Update(library);
        await unitOfWork.CommitAsync();

        await scannerHelper.CreateServices().ScanLibrary(library.Id);

        var files = await context.MangaFile
            .Where(f => f.Chapter.Volume.Series.LibraryId == library.Id)
            .Select(f => f.FilePath)
            .ToListAsync();

        Assert.Equal(["Spice and Wolf Vol. 1.cbz", "Spice and Wolf Vol. 2.cbz"], files.Select(Path.GetFileName).Order());
    }

    [Fact]
    public async Task ScanLibrary_RootMovedToNewRoot_KeepsSeriesAndUpdatesPaths()
    {
        var (unitOfWork, context, _) = await CreateDatabase();
        string[] files = ["Spice and Wolf/Spice and Wolf Vol. 1.cbz", "Spice and Wolf/Spice and Wolf Vol. 2.cbz"];
        var scannerHelper = new ScannerHelper(unitOfWork, testOutputHelper);
        var library = await scannerHelper.GenerateScannerData("Root Moved To New Root - Manga",
            [.. files.Select(f => $"Old/{f}")], new Dictionary<string, ComicInfo>());
        var testDirectory = library.Folders.First().Path;
        var oldRoot = Path.Join(testDirectory, "Old");
        var newRoot = Path.Join(testDirectory, "New");
        library.Folders = [new FolderPath { Path = oldRoot }];
        unitOfWork.LibraryRepository.Update(library);
        await unitOfWork.CommitAsync();

        var scanner = scannerHelper.CreateServices();
        await scanner.ScanLibrary(library.Id);
        var seriesId = await SeriesId(context, library.Id, "Spice and Wolf");
        var chapterIds = await ChapterIds(context, seriesId);

        await scannerHelper.Scaffold(newRoot, [.. files]);
        context.FolderPath.Add(new FolderPath { Path = newRoot, LibraryId = library.Id });
        await context.SaveChangesAsync();
        Directory.Delete(oldRoot, true);

        await scanner.ScanLibrary(library.Id);

        Assert.Equal(seriesId, await SeriesId(context, library.Id, "Spice and Wolf"));
        Assert.Equal(chapterIds, await ChapterIds(context, seriesId));
        Assert.All(await SeriesFilePaths(context, seriesId), p => Assert.StartsWith(Parser.NormalizePath(newRoot) + "/", p));

        await context.FolderPath.Where(f => f.LibraryId == library.Id && f.Path == Parser.NormalizePath(oldRoot)).ExecuteDeleteAsync();
        await scanner.ScanLibrary(library.Id);

        Assert.Equal(chapterIds, await ChapterIds(context, seriesId));
        Assert.Equal(2, (await SeriesFilePaths(context, seriesId)).Count);
    }

    [Fact]
    public async Task ScanLibrary_MissingRoot_KeepsItsSeriesAndWarns()
    {
        var (unitOfWork, context, _) = await CreateDatabase();
        var (scannerHelper, library, testDirectory) = await ScanTwoRoots(unitOfWork, "Missing Root - Manga",
        [
            "Root A/Spice and Wolf/Spice and Wolf Vol. 1.cbz",
            "Root B/Accel World/Accel World Vol. 1.cbz",
        ]);

        Directory.Delete(Path.Join(testDirectory, "Root A"), true);
        var eventHub = Substitute.For<IEventHub>();
        await scannerHelper.CreateServices(eventHub: eventHub).ScanLibrary(library.Id);

        Assert.Equal(["Accel World", "Spice and Wolf"], await SeriesNames(context, library.Id));
        var summary = eventHub.ReceivedCalls()
            .Select(c => c.GetArguments()[1])
            .OfType<SignalRMessageDto>()
            .Select(m => m.Body)
            .OfType<LibraryScanEndedEventBodyDto>()
            .Single();
        Assert.Equal([Parser.NormalizePath(Path.Join(testDirectory, "Root A"))], summary.MissingRoots);
    }

    [Fact]
    public async Task ScanSeries_SeriesUnderMissingRoot_IsKept()
    {
        var (unitOfWork, context, _) = await CreateDatabase();
        var (scannerHelper, library, testDirectory) = await ScanTwoRoots(unitOfWork, "Series Scan Missing Root - Manga",
        [
            "Root A/Spice and Wolf/Spice and Wolf Vol. 1.cbz",
            "Root B/Accel World/Accel World Vol. 1.cbz",
        ]);
        var seriesId = await SeriesId(context, library.Id, "Spice and Wolf");

        Directory.Delete(Path.Join(testDirectory, "Root A"), true);
        var eventHub = Substitute.For<IEventHub>();
        await scannerHelper.CreateServices(eventHub: eventHub).ScanSeries(seriesId);

        Assert.Equal(["Accel World", "Spice and Wolf"], await SeriesNames(context, library.Id));
        Assert.Contains(eventHub.ReceivedCalls().Select(c => c.GetArguments()[1]).OfType<SignalRMessageDto>(),
            m => m.Code == MessageEventCode.ScanSeriesFolderMissing);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ScanSeries_SeriesFolderGoneOrEmptied_IsKept(bool deleteFolder)
    {
        var (unitOfWork, context, _) = await CreateDatabase();
        var (scannerHelper, library, testDirectory) = await ScanTwoRoots(unitOfWork, $"Series Folder Gone {deleteFolder} - Manga",
        [
            "Root A/Spice and Wolf/Spice and Wolf Vol. 1.cbz",
            "Root A/Accel World/Accel World Vol. 1.cbz",
            "Root B/Toradora/Toradora Vol. 1.cbz",
        ]);
        var seriesId = await SeriesId(context, library.Id, "Spice and Wolf");

        var seriesFolder = Path.Join(testDirectory, "Root A", "Spice and Wolf");
        if (deleteFolder)
        {
            Directory.Delete(seriesFolder, true);
        }
        else
        {
            File.Delete(Path.Join(seriesFolder, "Spice and Wolf Vol. 1.cbz"));
        }
        var eventHub = Substitute.For<IEventHub>();
        await scannerHelper.CreateServices(eventHub: eventHub).ScanSeries(seriesId);

        Assert.Equal(["Accel World", "Spice and Wolf", "Toradora"], await SeriesNames(context, library.Id));
        Assert.Contains(eventHub.ReceivedCalls().Select(c => c.GetArguments()[1]).OfType<SignalRMessageDto>(),
            m => m.Code == MessageEventCode.ScanSeriesFolderMissing);
    }

    [Fact]
    public async Task ScanLibrary_AllRootsMissing_Aborts()
    {
        var (unitOfWork, context, _) = await CreateDatabase();
        var (scannerHelper, library, testDirectory) = await ScanTwoRoots(unitOfWork, "All Roots Missing - Manga",
        [
            "Root A/Spice and Wolf/Spice and Wolf Vol. 1.cbz",
            "Root B/Accel World/Accel World Vol. 1.cbz",
        ]);

        Directory.Delete(Path.Join(testDirectory, "Root A"), true);
        Directory.Delete(Path.Join(testDirectory, "Root B"), true);
        var eventHub = Substitute.For<IEventHub>();
        await scannerHelper.CreateServices(eventHub: eventHub).ScanLibrary(library.Id);

        Assert.Equal(["Accel World", "Spice and Wolf"], await SeriesNames(context, library.Id));
        var messages = eventHub.ReceivedCalls().Select(c => c.GetArguments()[1]).OfType<SignalRMessageDto>().ToList();
        Assert.Contains(messages, m => m.Code == MessageEventCode.RootFoldersInaccessible);
        Assert.DoesNotContain(messages, m => m.Body is LibraryScanEndedEventBodyDto);
        Assert.Equal(ScanOutcome.RootMissing, await LastOutcome(context, library.Id));
    }

    [Fact]
    public async Task ScanLibrary_MissingRoot_LowestFolderPathCoversBothRoots()
    {
        var (unitOfWork, context, _) = await CreateDatabase();
        var (scannerHelper, library, testDirectory) = await ScanTwoRoots(unitOfWork, "Missing Root Lowest Folder - Manga",
        [
            "Root A/Spice and Wolf/Spice and Wolf Vol. 1.cbz",
            "Root B/Spice and Wolf/Spice and Wolf Vol. 2.cbz",
        ]);
        var seriesId = await SeriesId(context, library.Id, "Spice and Wolf");
        var before = await context.Series.Where(s => s.Id == seriesId).Select(s => s.LowestFolderPath).SingleAsync();

        Directory.Delete(Path.Join(testDirectory, "Root A"), true);
        await scannerHelper.CreateServices().ScanLibrary(library.Id, true);

        var after = await context.Series.AsNoTracking().Where(s => s.Id == seriesId).Select(s => s.LowestFolderPath).SingleAsync();
        Assert.Equal(before, after);
    }

    [Fact]
    public async Task ScanLibrary_MissingRoot_KeepsLocalizedName()
    {
        var (unitOfWork, context, _) = await CreateDatabase();
        var (scannerHelper, library, testDirectory) = await ScanTwoRoots(unitOfWork, "Missing Root Localized Name - Manga",
        [
            "Root A/Spice and Wolf/Spice and Wolf Vol. 1.cbz",
            "Root B/Spice and Wolf/Spice and Wolf Vol. 2.cbz",
        ], new Dictionary<string, ComicInfo>
        {
            ["Spice and Wolf Vol. 1.cbz"] = new() { Series = "Spice and Wolf", LocalizedSeries = "Ookami to Koushinryou" },
        });
        var seriesId = await SeriesId(context, library.Id, "Spice and Wolf");
        Assert.Equal("Ookami to Koushinryou",
            await context.Series.Where(s => s.Id == seriesId).Select(s => s.LocalizedName).SingleAsync());

        Directory.Delete(Path.Join(testDirectory, "Root A"), true);
        await scannerHelper.CreateServices().ScanLibrary(library.Id, true);

        Assert.Equal("Ookami to Koushinryou",
            await context.Series.AsNoTracking().Where(s => s.Id == seriesId).Select(s => s.LocalizedName).SingleAsync());
    }

    [Fact]
    public async Task ScanLibrary_MissingRoot_KeepsChaptersOfASeriesSpanningRoots()
    {
        var (unitOfWork, context, _) = await CreateDatabase();
        var (scannerHelper, library, testDirectory) = await ScanTwoRoots(unitOfWork, "Missing Root Spanning Series - Manga",
        [
            "Root A/Spice and Wolf/Spice and Wolf Vol. 1.cbz",
            "Root B/Spice and Wolf/Spice and Wolf Vol. 2.cbz",
        ]);
        var seriesFolder = Path.Join(testDirectory, "Root B", "Spice and Wolf");
        await scannerHelper.Scaffold(Path.Join(testDirectory, "Root B"), ["Spice and Wolf/Spice and Wolf Vol. 3.cbz"]);
        Directory.SetLastWriteTime(seriesFolder, DateTime.Now.AddSeconds(2));

        Directory.Delete(Path.Join(testDirectory, "Root A"), true);
        await scannerHelper.CreateServices().ScanLibrary(library.Id);

        Assert.Equal(["Spice and Wolf Vol. 1.cbz", "Spice and Wolf Vol. 2.cbz", "Spice and Wolf Vol. 3.cbz"],
            await SeriesFileNames(context, await SeriesId(context, library.Id, "Spice and Wolf")));
    }

    [Fact]
    public async Task ScanLibrary_RootFailsDuringWalk_RemovesNoSeries()
    {
        var (unitOfWork, context, _) = await CreateDatabase();
        var (scannerHelper, library, testDirectory) = await ScanTwoRoots(unitOfWork, "Root Fails During Walk - Manga",
        [
            "Root A/Spice and Wolf/Spice and Wolf Vol. 1.cbz",
            "Root B/Accel World/Accel World Vol. 1.cbz",
        ]);

        var fs = UnreadableFolders.FailListings(new FileSystem(), path => new ArgumentException($"Listing {path} failed"),
            Path.Join(testDirectory, "Root B"));
        var scanner = scannerHelper.CreateServices(new DirectoryService(NullLogger<DirectoryService>.Instance, fs), fs);

        await Assert.ThrowsAsync<ArgumentException>(() => scanner.ScanLibrary(library.Id));
        Assert.Equal(["Accel World", "Spice and Wolf"], await SeriesNames(context, library.Id));
    }

    [Fact]
    public async Task ScanLibrary_BackslashFolderName_ScansBoth()
    {
        // NTFS cannot hold a \ in a name, only Linux and macOS can
        if (OperatingSystem.IsWindows()) return;

        var (unitOfWork, context, _) = await CreateDatabase();
        var (_, libraryId) = await ScanOnce(unitOfWork, "Backslash Folder Name - Manga",
        [
            "DC Comics/Superman-Birthright (2003)/Superman-Birthright Vol. 1.cbz",
            @"DC Comics/\Superman-Birthright (2003)/Superman-Birthright Vol. 2.cbz",
        ]);

        var paths = await context.MangaFile
            .Where(f => f.Chapter.Volume.Series.LibraryId == libraryId)
            .Select(f => f.FilePath)
            .ToListAsync();

        Assert.Equal(2, paths.Count);
        Assert.Contains(paths, p => p.Contains(@"/\Superman-Birthright (2003)/"));
    }

    #region Scan Outcome

    [Fact]
    public async Task ScanLibrary_NoFileMatchesLibraryTypes_RecordsCompletedEmpty()
    {
        var (unitOfWork, context, _) = await CreateDatabase();
        var scannerHelper = new ScannerHelper(unitOfWork, testOutputHelper);
        var library = await scannerHelper.GenerateScannerData("No Matching Types - Book", ["Accel World/Accel World Vol. 1.cbz"]);
        context.Remove(library.LibraryFileTypes.Single(t => t.FileTypeGroup == FileTypeGroup.Archive));
        await context.SaveChangesAsync();

        var eventHub = Substitute.For<IEventHub>();
        await scannerHelper.CreateServices(eventHub: eventHub).ScanLibrary(library.Id);

        Assert.Empty(await SeriesNames(context, library.Id));
        Assert.Equal(ScanOutcome.CompletedEmpty, await LastOutcome(context, library.Id));
        var ended = eventHub.ReceivedCalls()
            .Select(c => c.GetArguments()[1])
            .OfType<SignalRMessageDto>()
            .Select(m => m.Body)
            .OfType<LibraryScanEndedEventBodyDto>()
            .Single();
        Assert.Equal(ScanOutcome.CompletedEmpty, ended.Outcome);
    }

    [Fact]
    public async Task ScanLibrary_AllSeriesFilesGone_KeepsSeriesAndRecordsCompleted()
    {
        var (unitOfWork, context, _) = await CreateDatabase();
        var (scanner, libraryId) = await ScanOnce(unitOfWork, "All Series Files Gone - Manga", TwoSeries);
        Assert.Equal(ScanOutcome.Completed, await LastOutcome(context, libraryId));
        var root = await LibraryRoot(context, libraryId);
        Directory.Delete(Path.Join(root, "Accel World"), true);
        Directory.Delete(Path.Join(root, "Berserk"), true);
        // Keeps the root from reading as empty, which would abort before removal
        Directory.CreateDirectory(Path.Join(root, "Not A Series"));

        await scanner.ScanLibrary(libraryId);

        // Removal deletes nothing when the scan saw no series at all
        Assert.Equal(["Accel World", "Berserk"], await SeriesNames(context, libraryId));
        Assert.Equal(ScanOutcome.Completed, await LastOutcome(context, libraryId));
    }

    [Fact]
    public async Task ScanLibrary_MissingRootStillHoldsSeries_RecordsCompleted()
    {
        var (unitOfWork, context, _) = await CreateDatabase();
        var (scannerHelper, library, testDirectory) = await ScanTwoRoots(unitOfWork, "Missing Root Keeps Series - Manga",
        [
            "Root A/Spice and Wolf/Spice and Wolf Vol. 1.cbz",
            "Root B/Accel World/Accel World Vol. 1.cbz",
        ]);
        Directory.Delete(Path.Join(testDirectory, "Root A"), true);
        Directory.Delete(Path.Join(testDirectory, "Root B", "Accel World"), true);
        Directory.CreateDirectory(Path.Join(testDirectory, "Root B", "Not A Series"));

        await scannerHelper.CreateServices().ScanLibrary(library.Id);

        Assert.Contains("Spice and Wolf", await SeriesNames(context, library.Id));
        Assert.Equal(ScanOutcome.Completed, await LastOutcome(context, library.Id));
    }

    [Fact]
    public async Task ScanLibrary_CommitThrows_KeepsSavedRunAndRecordsFailed()
    {
        var (unitOfWork, context, _) = await CreateDatabase();
        var scannerHelper = new ScannerHelper(unitOfWork, testOutputHelper);
        var library = await scannerHelper.GenerateScannerData("Commit Throws - Manga", [.. TwoSeries]);
        await scannerHelper.CreateServices().ScanLibrary(library.Id);

        // Fires after every series is saved and before the library's own commit, the bad row makes that commit throw
        var eventHub = Substitute.For<IEventHub>();
        eventHub
            .When(h => h.SendMessageAsync(MessageFactory.NotificationProgress, Arg.Any<SignalRMessageDto>(),
                Arg.Any<bool>(), Arg.Any<CancellationToken>()))
            .Do(call =>
            {
                if (call.ArgAt<SignalRMessageDto>(1).Body is LibraryScanProgressEventBodyDto { LeftToProcess: 0, SeriesName: "" })
                {
                    context.FolderPath.Add(new FolderPath { Path = "/missing-library", LibraryId = 999_999 });
                }
            });

        await Assert.ThrowsAnyAsync<Exception>(() =>
            scannerHelper.CreateServices(eventHub: eventHub).ScanLibrary(library.Id, forceUpdate: true));

        // ReSharper disable once EntityFramework.NPlusOne.IncompleteDataQuery
        var scanInfo = await context.Library
            .AsNoTracking()
            .Where(l => l.Id == library.Id)
            .Select(l => l.ScanInfo)
            .SingleAsync();
        Assert.Equal(ScanOutcome.Failed, scanInfo.LastOutcome);
        Assert.Null(scanInfo.Forced);
    }

    [Fact]
    public async Task ScanLibrary_SettingSavedDuringScan_IsKept()
    {
        var (unitOfWork, context, _) = await CreateDatabase();
        var scannerHelper = new ScannerHelper(unitOfWork, testOutputHelper);
        var library = await scannerHelper.GenerateScannerData("Setting During Scan - Manga", [.. TwoSeries]);

        // Stands in for the admin saving library settings from another request while the scan runs
        var eventHub = Substitute.For<IEventHub>();
        eventHub
            .When(h => h.SendMessageAsync(MessageFactory.NotificationProgress, Arg.Any<SignalRMessageDto>(),
                Arg.Any<bool>(), Arg.Any<CancellationToken>()))
            .Do(call =>
            {
                if (call.ArgAt<SignalRMessageDto>(1).Body is LibraryScanProgressEventBodyDto { LeftToProcess: 0, SeriesName: "" })
                {
                    context.Library.Where(l => l.Id == library.Id)
                        .ExecuteUpdate(s => s.SetProperty(l => l.IncludeInSearch, false));
                }
            });

        await scannerHelper.CreateServices(eventHub: eventHub).ScanLibrary(library.Id);

        var includeInSearch = await context.Library.AsNoTracking()
            .Where(l => l.Id == library.Id)
            .Select(l => l.IncludeInSearch)
            .SingleAsync();
        Assert.False(includeInSearch);
        Assert.Equal(ScanOutcome.Completed, await LastOutcome(context, library.Id));
    }

    private static async Task<ScanOutcome?> LastOutcome(DataContext context, int libraryId)
    {
        var scanInfo = await context.Library.AsNoTracking()
            .Where(l => l.Id == libraryId)
            .Select(l => l.ScanInfo)
            .SingleAsync();

        return scanInfo.LastOutcome;
    }

    #endregion

    private async Task<(ScannerHelper Helper, Library Library, string TestDirectory)> ScanTwoRoots(IUnitOfWork unitOfWork,
        string testcase, string[] files, Dictionary<string, ComicInfo>? comicInfos = null)
    {
        var scannerHelper = new ScannerHelper(unitOfWork, testOutputHelper);
        var library = await scannerHelper.GenerateScannerData(testcase, [.. files], comicInfos ?? new Dictionary<string, ComicInfo>());
        var testDirectory = library.Folders.First().Path;
        library.Folders =
        [
            new FolderPath { Path = Path.Join(testDirectory, "Root A") },
            new FolderPath { Path = Path.Join(testDirectory, "Root B") },
        ];
        unitOfWork.LibraryRepository.Update(library);
        await unitOfWork.CommitAsync();

        await scannerHelper.CreateServices().ScanLibrary(library.Id);
        return (scannerHelper, library, testDirectory);
    }

    private static Task<List<string>> SeriesNames(DataContext context, int libraryId)
    {
        return context.Series.Where(s => s.LibraryId == libraryId).Select(s => s.Name).OrderBy(n => n).ToListAsync();
    }

    private static Task<List<int>> ChapterIds(DataContext context, int seriesId)
    {
        return context.Chapter.Where(c => c.Volume.SeriesId == seriesId).Select(c => c.Id).OrderBy(id => id).ToListAsync();
    }

    private static Task<List<string>> SeriesFilePaths(DataContext context, int seriesId)
    {
        return context.MangaFile.Where(f => f.Chapter.Volume.SeriesId == seriesId).Select(f => f.FilePath).ToListAsync();
    }

    [Fact]
    public async Task Scan_LowestFolderPathNoLongerValid_IsCleared()
    {
        var (unitOfWork, context, _) = await CreateDatabase();
        var (scanner, libraryId) = await ScanOnce(unitOfWork, "Stale Lowest Folder - Manga",
        [
            "Spice and Wolf/Spice and Wolf Vol. 1.cbz",
            "Spice and Wolf Extras/Spice and Wolf Vol. 2.cbz",
        ]);

        var root = await LibraryRoot(context, libraryId);
        await context.Series
            .Where(s => s.LibraryId == libraryId)
            .ExecuteUpdateAsync(s => s
                .SetProperty(x => x.LowestFolderPath, root + "/Spice and Wolf")
                .SetProperty(x => x.LastFolderScanned, DateTime.Now.AddHours(-2)));
        context.ChangeTracker.Clear();

        await scanner.ScanLibrary(libraryId);

        var series = await context.Series.AsNoTracking().SingleAsync(s => s.LibraryId == libraryId);
        Assert.Null(series.LowestFolderPath);
    }

    /// <summary>
    /// The series is processed with placeholders only, so nothing read from a file this scan
    /// </summary>
    [Fact]
    public async Task ScanLibrary_DeletedVolumeFolderOnly_KeepsNamesReadFromFiles()
    {
        var (unitOfWork, context, _) = await CreateDatabase();
        var scannerHelper = new ScannerHelper(unitOfWork, testOutputHelper);
        var comicInfo = new ComicInfo
        {
            Series = "Spice and Wolf",
            LocalizedSeries = "Ookami to Koushinryou",
            SeriesSort = "Wolf, Spice and",
        };
        var library = await scannerHelper.GenerateScannerData("Deleted Volume Keeps Names - Manga",
        [
            "Spice and Wolf/Spice and Wolf Vol. 1/Spice and Wolf Vol. 1 Ch. 0001.cbz",
            "Spice and Wolf/Spice and Wolf Vol. 2/Spice and Wolf Vol. 2 Ch. 0003.cbz",
        ], new Dictionary<string, ComicInfo>
        {
            ["Spice and Wolf Vol. 1 Ch. 0001.cbz"] = comicInfo,
            ["Spice and Wolf Vol. 2 Ch. 0003.cbz"] = comicInfo,
        });
        var root = library.Folders.First().Path;
        ScannerHelper.Backdate(root, TimeSpan.FromHours(1));

        var scanner = scannerHelper.CreateServices();
        await scanner.ScanLibrary(library.Id);

        var before = await context.Series.AsNoTracking().SingleAsync(s => s.LibraryId == library.Id);
        Assert.Equal("Ookami to Koushinryou", before.LocalizedName);
        Assert.Equal("Wolf, Spice and", before.SortName);

        Directory.Delete(Path.Join(root, "Spice and Wolf", "Spice and Wolf Vol. 2"), true);
        await scanner.ScanLibrary(library.Id);

        var after = await context.Series.AsNoTracking()
            .Include(s => s.Volumes)
            .SingleAsync(s => s.LibraryId == library.Id);
        Assert.Single(after.Volumes);
        Assert.Equal(before.LocalizedName, after.LocalizedName);
        Assert.Equal(before.SortName, after.SortName);
    }

    /// <summary>
    /// Placeholders and parsed files must land in one series even when the user renamed it
    /// </summary>
    [Fact]
    public async Task ScanLibrary_RenamedSeries_NewChapterKeepsUnchangedVolume()
    {
        var (unitOfWork, context, _) = await CreateDatabase();
        var scannerHelper = new ScannerHelper(unitOfWork, testOutputHelper);
        var (scanner, libraryId) = await ScanOnce(unitOfWork, "Renamed Series New Chapter - Manga",
        [
            "Spice and Wolf/Spice and Wolf Vol. 1/Spice and Wolf Vol. 1 Ch. 0001.cbz",
            "Spice and Wolf/Spice and Wolf Vol. 2/Spice and Wolf Vol. 2 Ch. 0003.cbz",
        ]);

        const string customName = "Spice & Wolf (Custom)";
        await context.Series
            .Where(s => s.LibraryId == libraryId)
            .ExecuteUpdateAsync(s => s
                .SetProperty(x => x.Name, customName)
                .SetProperty(x => x.NormalizedName, customName.ToNormalized()));
        context.ChangeTracker.Clear();

        var root = await LibraryRoot(context, libraryId);
        await scannerHelper.Scaffold(root, ["Spice and Wolf/Spice and Wolf Vol. 2/Spice and Wolf Vol. 2 Ch. 0004.cbz"]);
        Directory.SetLastWriteTime(Path.Join(root, "Spice and Wolf", "Spice and Wolf Vol. 2"), DateTime.Now.AddSeconds(2));

        await scanner.ScanLibrary(libraryId);

        Assert.Single(await context.Series.AsNoTracking().Where(s => s.LibraryId == libraryId).ToListAsync());
        var files = await context.MangaFile
            .Where(f => f.Chapter.Volume.Series.LibraryId == libraryId)
            .Select(f => Path.GetFileName(f.FilePath))
            .ToListAsync();
        Assert.Equal(
            ["Spice and Wolf Vol. 1 Ch. 0001.cbz", "Spice and Wolf Vol. 2 Ch. 0003.cbz", "Spice and Wolf Vol. 2 Ch. 0004.cbz"],
            files.Order());
    }

    [Fact]
    public async Task ScanLibrary_FileAddedWhileScanning_IsReadOnNextScan()
    {
        var (unitOfWork, context, _) = await CreateDatabase();
        var scannerHelper = new ScannerHelper(unitOfWork, testOutputHelper);
        var library = await scannerHelper.GenerateScannerData("File Added While Scanning - Manga",
            ["Spice and Wolf/Spice and Wolf Vol. 1.cbz"], new Dictionary<string, ComicInfo>());
        var seriesFolder = Path.Join(library.Folders.First().Path, "Spice and Wolf");
        ScannerHelper.Backdate(library.Folders.First().Path, TimeSpan.FromHours(1));

        var scanner = scannerHelper.CreateServices(wrapScanReader: reader => new RunOnFirstParse(reader, () =>
        {
            var added = Path.Join(seriesFolder, "Spice and Wolf Vol. 2.cbz");
            File.Copy(Path.Join(seriesFolder, "Spice and Wolf Vol. 1.cbz"), added);
            File.SetLastWriteTime(added, DateTime.Now);
        }));

        await scanner.ScanLibrary(library.Id);
        var seriesId = await context.Series.Where(s => s.LibraryId == library.Id).Select(s => s.Id).SingleAsync();
        Assert.Equal(1, await SeriesFileCount(context, seriesId));

        await scanner.ScanLibrary(library.Id);
        Assert.Equal(2, await SeriesFileCount(context, seriesId));
    }

    private sealed class RunOnFirstParse(IReadingItemService inner, Action onFirstParse) : IReadingItemService
    {
        private int _fired;

        public int GetNumberOfPages(string filePath, MangaFormat format) => inner.GetNumberOfPages(filePath, format);

        public OpenedCover? OpenCover(string filePath, MangaFormat format) => inner.OpenCover(filePath, format);

        public void Extract(string fileFilePath, string targetDirectory, MangaFormat format, int imageCount = 1) =>
            inner.Extract(fileFilePath, targetDirectory, format, imageCount);

        public ParseFileResult ParseFile(string path, string rootPath, string libraryRoot, LibraryType type, bool enableMetadata)
        {
            if (Interlocked.Exchange(ref _fired, 1) == 0) onFirstParse();
            return inner.ParseFile(path, rootPath, libraryRoot, type, enableMetadata);
        }
    }

    private const string LocalizedFolderFile = "Ookami to Koushinryou/Ookami to Koushinryou v03.cbz";

    /// <summary>
    /// Higurashi Atonement Arc shape: the first folder's ComicInfo names a LocalizedSeries, and the second folder's files
    /// parse to that name. They only merge while the first folder is read
    /// </summary>
    private async Task<(ScannerService Scanner, int LibraryId, int SeriesId, string Root)> SeriesJoinedByLocalizedName(
        IUnitOfWork unitOfWork, DataContext context, string testcase)
    {
        var comicInfo = new ComicInfo { Series = "Spice and Wolf", LocalizedSeries = "Ookami to Koushinryou" };
        var (scanner, libraryId) = await ScanOnce(unitOfWork, testcase,
        [
            "Spice and Wolf/Spice and Wolf Vol. 1/Spice and Wolf Vol. 1 Ch. 0001.cbz",
            "Spice and Wolf/Spice and Wolf Vol. 2/Spice and Wolf Vol. 2 Ch. 0002.cbz",
            LocalizedFolderFile,
        ], new Dictionary<string, ComicInfo>
        {
            ["Spice and Wolf Vol. 1 Ch. 0001.cbz"] = comicInfo,
            ["Spice and Wolf Vol. 2 Ch. 0002.cbz"] = comicInfo,
        });

        var series = await context.Series.AsNoTracking().SingleAsync(s => s.LibraryId == libraryId);
        Assert.Equal("Ookami to Koushinryou", series.LocalizedName);
        Assert.Equal(3, await SeriesFileCount(context, series.Id));
        return (scanner, libraryId, series.Id, await LibraryRoot(context, libraryId));
    }

    private static Task<int> SeriesFileCount(DataContext context, int seriesId)
    {
        return context.MangaFile.CountAsync(f => f.Chapter.Volume.SeriesId == seriesId);
    }

    [Fact]
    public async Task ScanSeries_FolderJoinedByLocalizedName_KeepsItsFiles()
    {
        var (unitOfWork, context, _) = await CreateDatabase();
        var (scanner, _, seriesId, _) = await SeriesJoinedByLocalizedName(unitOfWork, context, "Localized Join ScanSeries - Manga");

        await scanner.ScanSeries(seriesId);

        Assert.Equal(3, await SeriesFileCount(context, seriesId));
    }

    [Fact]
    public async Task ScanLibrary_OnlyLocalizedNameFolderChanged_KeepsOtherFolders()
    {
        var (unitOfWork, context, _) = await CreateDatabase();
        var scannerHelper = new ScannerHelper(unitOfWork, testOutputHelper);
        var (scanner, libraryId, seriesId, root) = await SeriesJoinedByLocalizedName(unitOfWork, context, "Localized Join Library B - Manga");

        await scannerHelper.Scaffold(root, ["Ookami to Koushinryou/Ookami to Koushinryou v04.cbz"]);
        Directory.SetLastWriteTime(Path.Join(root, "Ookami to Koushinryou"), DateTime.Now.AddSeconds(2));
        await scanner.ScanLibrary(libraryId);

        Assert.Equal(4, await SeriesFileCount(context, seriesId));
        Assert.Single(await context.Series.AsNoTracking().Where(s => s.LibraryId == libraryId).ToListAsync());
        var series = await context.Series.AsNoTracking().SingleAsync(s => s.Id == seriesId);
        Assert.Equal("Ookami to Koushinryou", series.LocalizedName);

        // The next scan must still merge, so the name has to survive the scan above
        await scannerHelper.Scaffold(root, ["Ookami to Koushinryou/Ookami to Koushinryou v05.cbz"]);
        Directory.SetLastWriteTime(Path.Join(root, "Ookami to Koushinryou"), DateTime.Now.AddSeconds(4));
        await scanner.ScanLibrary(libraryId);

        Assert.Equal(5, await SeriesFileCount(context, seriesId));
    }

    [Fact]
    public async Task ScanLibrary_OnlyNameFolderChanged_KeepsLocalizedNameFolder()
    {
        var (unitOfWork, context, _) = await CreateDatabase();
        var scannerHelper = new ScannerHelper(unitOfWork, testOutputHelper);
        var (scanner, libraryId, seriesId, root) = await SeriesJoinedByLocalizedName(unitOfWork, context, "Localized Join Library A - Manga");

        await scannerHelper.Scaffold(root, ["Spice and Wolf/Spice and Wolf Vol. 2/Spice and Wolf Vol. 2 Ch. 0003.cbz"]);
        Directory.SetLastWriteTime(Path.Join(root, "Spice and Wolf", "Spice and Wolf Vol. 2"), DateTime.Now.AddSeconds(2));
        await scanner.ScanLibrary(libraryId);

        Assert.Equal(4, await SeriesFileCount(context, seriesId));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ScanLibrary_NewFolderLocalizedToExistingSeries_JoinsIt(bool forceUpdate)
    {
        var (unitOfWork, context, _) = await CreateDatabase();
        var scannerHelper = new ScannerHelper(unitOfWork, testOutputHelper);
        var (scanner, libraryId) = await ScanOnce(unitOfWork, $"Localized To Existing {forceUpdate} - Manga",
            ["Spice and Wolf/Spice and Wolf Vol. 1.cbz"]);
        var existing = await context.Series.AsNoTracking().SingleAsync(s => s.LibraryId == libraryId);
        var root = await LibraryRoot(context, libraryId);

        await scannerHelper.Scaffold(root, [LocalizedFolderFile], new Dictionary<string, ComicInfo>
        {
            ["Ookami to Koushinryou v03.cbz"] = new() { Series = "Ookami to Koushinryou", LocalizedSeries = "Spice and Wolf" },
        });
        await scanner.ScanLibrary(libraryId, forceUpdate);

        var series = await context.Series.AsNoTracking().SingleAsync(s => s.LibraryId == libraryId);
        Assert.Equal(existing.Id, series.Id);
        Assert.Equal(2, await SeriesFileCount(context, series.Id));

        await scannerHelper.Scaffold(root, ["Ookami to Koushinryou/Ookami to Koushinryou v04.cbz"], new Dictionary<string, ComicInfo>
        {
            ["Ookami to Koushinryou v04.cbz"] = new() { Series = "Ookami to Koushinryou", LocalizedSeries = "Spice and Wolf" },
        });
        Directory.SetLastWriteTime(Path.Join(root, "Ookami to Koushinryou"), DateTime.Now.AddSeconds(2));
        await scanner.ScanLibrary(libraryId, forceUpdate);

        series = await context.Series.AsNoTracking().SingleAsync(s => s.LibraryId == libraryId);
        Assert.Equal(existing.Id, series.Id);
        Assert.Equal(3, await SeriesFileCount(context, series.Id));
    }

    #region Failed Files

    private const string BrokenVolume = "Spice and Wolf Vol. 2.cbz";

    private static readonly string[] OneBrokenVolume =
    [
        "Spice and Wolf/Spice and Wolf Vol. 1.cbz",
        $"Spice and Wolf/{BrokenVolume}",
    ];

    [Fact]
    public async Task FailedFile_RowHasItsStampAndSeries_SecondScanReadsNothing()
    {
        var (unitOfWork, context, _) = await CreateDatabase();
        var (scanner, reader, libraryId, root) = await ScanOnceWithFailing(unitOfWork, context, "Failed File - Manga",
            OneBrokenVolume, [BrokenVolume]);

        var brokenPath = Parser.NormalizePath(Path.Join(root, "Spice and Wolf", BrokenVolume));
        var row = await context.MediaError.AsNoTracking().SingleAsync();
        Assert.Equal((brokenPath, (int?) libraryId, MediaErrorProducer.Scanner, MediaErrorReason.CorruptEpub),
            (row.FilePath, row.LibraryId, row.Producer, row.Reason));
        Assert.Equal(new FileInfo(brokenPath).Length, row.Bytes);
        Assert.True(FolderChangeCheck.IsSameWriteTime(row.FileLastWriteTimeUtc!.Value, File.GetLastWriteTimeUtc(brokenPath)));
        Assert.Equal(await SeriesId(context, libraryId, "Spice and Wolf"), row.SeriesId);

        await scanner.ScanLibrary(libraryId);

        Assert.Empty(reader.Parsed);
        Assert.Equal(1, await context.MediaError.CountAsync());
    }

    [Fact]
    public async Task Scan_WithUnreadableFile_EndedEventListsIt()
    {
        var (unitOfWork, context, _) = await CreateDatabase();
        var eventHub = Substitute.For<IEventHub>();
        var (_, _, libraryId, root) = await ScanOnceWithFailing(unitOfWork, context, "Failed File Event - Manga",
            OneBrokenVolume, [BrokenVolume], eventHub);

        var summary = ScanEndedBodies(eventHub).Last();
        var issue = Assert.Single(summary.RecentProblemFiles);
        Assert.Equal(libraryId, summary.LibraryId);
        Assert.Equal(Parser.NormalizePath(Path.Join(root, "Spice and Wolf", BrokenVolume)), issue.FilePath);
        Assert.Equal(MediaErrorReason.CorruptEpub, issue.Reason);
        Assert.Equal(await SeriesId(context, libraryId, "Spice and Wolf"), issue.SeriesId);
    }

    [Fact]
    public async Task SkippedRescan_StillListsTheUnreadableFile()
    {
        var (unitOfWork, context, _) = await CreateDatabase();
        var eventHub = Substitute.For<IEventHub>();
        var (scanner, reader, libraryId, root) = await ScanOnceWithFailing(unitOfWork, context, "Failed File Skipped Event - Manga",
            OneBrokenVolume, [BrokenVolume], eventHub);
        eventHub.ClearReceivedCalls();

        await scanner.ScanLibrary(libraryId);

        Assert.Empty(reader.Parsed);
        var issue = Assert.Single(ScanEndedBodies(eventHub).Last().RecentProblemFiles);
        Assert.Equal(Parser.NormalizePath(Path.Join(root, "Spice and Wolf", BrokenVolume)), issue.FilePath);
    }

    private static List<LibraryScanEndedEventBodyDto> ScanEndedBodies(IEventHub eventHub)
    {
        return eventHub.ReceivedCalls()
            .Where(c => c.GetMethodInfo().Name == nameof(IEventHub.SendMessageAsync))
            .Select(c => ((SignalRMessageDto) c.GetArguments()[1]!).Body)
            .OfType<LibraryScanEndedEventBodyDto>()
            .ToList();
    }

    [Fact]
    public async Task FailedFileDeleted_RowGoes_NextScanReadsNothing()
    {
        var (unitOfWork, context, _) = await CreateDatabase();
        var (scanner, reader, libraryId, root) = await ScanOnceWithFailing(unitOfWork, context, "Failed File Deleted - Manga",
            OneBrokenVolume, [BrokenVolume]);

        File.Delete(Path.Join(root, "Spice and Wolf", BrokenVolume));
        await scanner.ScanLibrary(libraryId);
        Assert.Empty(await context.MediaError.ToListAsync());

        reader.Parsed.Clear();
        await scanner.ScanLibrary(libraryId);
        Assert.Empty(reader.Parsed);
    }

    [Fact]
    public async Task FailedFileReplacedByValidFileWithOlderTime_IsImportedAndRowGoes()
    {
        var (unitOfWork, context, _) = await CreateDatabase();
        var failing = new HashSet<string> { BrokenVolume };
        var (scanner, _, libraryId, root) = await ScanOnceWithFailing(unitOfWork, context, "Failed File Replaced - Manga",
            OneBrokenVolume, failing);

        var seriesFolder = Path.Join(root, "Spice and Wolf");
        var broken = Path.Join(seriesFolder, BrokenVolume);
        File.Copy(Path.Join(seriesFolder, "Spice and Wolf Vol. 1.cbz"), broken, true);
        File.SetLastWriteTimeUtc(broken, DateTime.UtcNow.AddYears(-4));
        failing.Clear();

        await scanner.ScanLibrary(libraryId);

        Assert.Equal(2, await SeriesFileCount(context, await SeriesId(context, libraryId, "Spice and Wolf")));
        Assert.Empty(await context.MediaError.ToListAsync());
    }

    [Fact]
    public async Task FailedFile_ForcedScanReadsItAgain()
    {
        var (unitOfWork, context, _) = await CreateDatabase();
        var (scanner, reader, libraryId, _) = await ScanOnceWithFailing(unitOfWork, context, "Failed File Forced - Manga",
            OneBrokenVolume, [BrokenVolume]);

        await scanner.ScanLibrary(libraryId, true);

        Assert.Contains(BrokenVolume, reader.Parsed);
        Assert.Equal(1, await context.MediaError.CountAsync());
    }

    [Fact]
    public async Task Rescan_WithAmbiguousFile_SkipsItsFolder()
    {
        var (unitOfWork, context, _) = await CreateDatabase();
        // Three series sharing one LocalizedSeries, else MergeLocalizedSeriesAcrossScanResults folds Spice and Wolf into Accel World
        var (scanner, reader, libraryId, root) = await ScanOnceWithFailing(unitOfWork, context, "Ambiguous File - Manga",
            ["Spice and Wolf/Spice and Wolf Vol. 1.cbz", "Accel World/Accel World Vol. 1.cbz", "Accel World/Accel World Vol. 2.cbz",
                "Berserk/Berserk Vol. 1.cbz", "Monster/Monster Vol. 1.cbz"],
            [], comicInfos: new Dictionary<string, ComicInfo>
            {
                ["Accel World Vol. 2.cbz"] = new() { Series = "Accel World", LocalizedSeries = "Spice and Wolf", Volume = "2" },
                ["Berserk Vol. 1.cbz"] = new() { Series = "Berserk", LocalizedSeries = "Spice and Wolf", Volume = "1" },
                ["Monster Vol. 1.cbz"] = new() { Series = "Monster", LocalizedSeries = "Spice and Wolf", Volume = "1" },
            });

        var row = await context.MediaError.AsNoTracking().SingleAsync();
        Assert.Equal((Parser.NormalizePath(Path.Join(root, "Accel World", "Accel World Vol. 2.cbz")), MediaErrorReason.AmbiguousSeries),
            (row.FilePath, row.Reason));

        await scanner.ScanLibrary(libraryId);

        Assert.Empty(reader.Parsed);
    }

    [Fact]
    public async Task ScanLibrary_SeriesSortNamingAnotherSeries_JoinsItsOwnSeries()
    {
        var (unitOfWork, context, _) = await CreateDatabase();
        var (_, _, libraryId, _) = await ScanOnceWithFailing(unitOfWork, context, "Series Sort Other Series - Manga",
            ["Spice and Wolf/Spice and Wolf Vol. 1.cbz", "Accel World/Accel World Vol. 1.cbz", "Accel World/Accel World Vol. 2.cbz"],
            [], comicInfos: new Dictionary<string, ComicInfo>
            {
                ["Accel World Vol. 2.cbz"] = new() { Series = "Accel World", SeriesSort = "Spice and Wolf", Volume = "2" },
            });

        Assert.Empty(await context.MediaError.ToListAsync());
        Assert.Equal(2, await SeriesFileCount(context, await SeriesId(context, libraryId, "Accel World")));
        Assert.Equal(1, await SeriesFileCount(context, await SeriesId(context, libraryId, "Spice and Wolf")));
    }

    [Fact]
    public async Task FolderWhereEveryFileFails_SecondScanReadsNothing()
    {
        var (unitOfWork, context, _) = await CreateDatabase();
        var (scanner, reader, libraryId, _) = await ScanOnceWithFailing(unitOfWork, context, "Every File Fails - Manga",
            ["Murderbot/Murderbot Vol. 1.cbz", "Murderbot/Murderbot Vol. 2.cbz"], ["Murderbot Vol. 1.cbz", "Murderbot Vol. 2.cbz"]);
        Assert.Equal(2, await context.MediaError.CountAsync());

        await scanner.ScanLibrary(libraryId);

        Assert.Empty(reader.Parsed);
    }

    [Fact]
    public async Task DismissedFailedFile_StaysDismissedUntilTheFileChanges()
    {
        var (unitOfWork, context, _) = await CreateDatabase();
        var (scanner, _, libraryId, root) = await ScanOnceWithFailing(unitOfWork, context, "Failed File Dismissed - Manga",
            OneBrokenVolume, [BrokenVolume]);
        var row = await context.MediaError.SingleAsync();
        row.IsDismissed = true;
        await context.SaveChangesAsync();

        await scanner.ScanLibrary(libraryId, true);
        Assert.True((await context.MediaError.AsNoTracking().SingleAsync()).IsDismissed);

        await File.WriteAllBytesAsync(Path.Join(root, "Spice and Wolf", BrokenVolume), new byte[1200]);
        await scanner.ScanLibrary(libraryId);
        Assert.False((await context.MediaError.AsNoTracking().SingleAsync()).IsDismissed);
    }

    [Fact]
    public async Task UnreadableFolder_KeepsItsFailedFileRows()
    {
        var (unitOfWork, context, _) = await CreateDatabase();
        var (_, _, libraryId, root) = await ScanOnceWithFailing(unitOfWork, context, "Failed File Unreadable - Manga",
            TwoSeries, ["Berserk Vol. 2 Ch. 0002.cbz"]);

        await ScannerWithUnreadable(unitOfWork, Path.Join(root, "Berserk")).ScanLibrary(libraryId);

        Assert.Equal(1, await context.MediaError.CountAsync());
    }

    [Fact]
    public async Task VolumeFolderDeleted_SeriesSurvives_RowsInThatFolderGo()
    {
        var (unitOfWork, context, _) = await CreateDatabase();
        var (scanner, _, libraryId, root) = await ScanOnceWithFailing(unitOfWork, context, "Failed File Volume Deleted - Manga",
            [
                "Spice and Wolf/Spice and Wolf Vol. 1/Spice and Wolf Vol. 1 Ch. 0001.cbz",
                "Spice and Wolf/Spice and Wolf Vol. 2/Spice and Wolf Vol. 2 Ch. 0003.cbz",
                "Spice and Wolf/Spice and Wolf Vol. 2/Spice and Wolf Vol. 2 Ch. 0004.cbz",
            ], ["Spice and Wolf Vol. 2 Ch. 0004.cbz"]);
        var volume2 = Path.Join(root, "Spice and Wolf", "Spice and Wolf Vol. 2");
        var coverFailed = new MediaErrorBuilder(Parser.NormalizePath(Path.Join(volume2, "Spice and Wolf Vol. 2 Ch. 0003.cbz")))
            .WithProducer(MediaErrorProducer.ArchiveService).WithReason(MediaErrorReason.CoverFailed).WithDetails("details").Build();
        coverFailed.LibraryId = libraryId;
        context.MediaError.Add(coverFailed);
        await context.SaveChangesAsync();
        Assert.Equal(2, await context.MediaError.CountAsync());

        Directory.Delete(volume2, true);
        await scanner.ScanLibrary(libraryId);

        Assert.Single(await context.Series.AsNoTracking().Where(s => s.LibraryId == libraryId).ToListAsync());
        Assert.Empty(await context.MediaError.ToListAsync());
    }

    [Fact]
    public async Task FolderWhereEveryFileFailsDeleted_RowsGo()
    {
        var (unitOfWork, context, _) = await CreateDatabase();
        var (scanner, _, libraryId, root) = await ScanOnceWithFailing(unitOfWork, context, "Failed Folder Deleted - Manga",
            ["Accel World/Accel World Vol. 1.cbz", "Murderbot/Murderbot Vol. 1.cbz"], ["Murderbot Vol. 1.cbz"]);
        Assert.Equal(1, await context.MediaError.CountAsync());

        Directory.Delete(Path.Join(root, "Murderbot"), true);
        await scanner.ScanLibrary(libraryId);

        Assert.Empty(await context.MediaError.ToListAsync());
    }

    [Fact]
    public async Task UnreadableFolder_FileLooksGone_KeepsItsRows()
    {
        var (unitOfWork, context, _) = await CreateDatabase();
        var (_, _, libraryId, root) = await ScanOnceWithFailing(unitOfWork, context, "Failed File Unreadable Gone - Manga",
            TwoSeries, ["Berserk Vol. 2 Ch. 0002.cbz"]);
        // Stands in for a share that drops mid-scan: the listing throws and File.Exists says false
        File.Delete(Path.Join(root, "Berserk", "Berserk Vol. 2", "Berserk Vol. 2 Ch. 0002.cbz"));

        await ScannerWithUnreadable(unitOfWork, Path.Join(root, "Berserk")).ScanLibrary(libraryId);

        Assert.Equal(1, await context.MediaError.CountAsync());
    }

    [Fact]
    public async Task ScanSeries_FailedFileBelongsToTheScannedSeries()
    {
        var (unitOfWork, context, _) = await CreateDatabase();
        var failing = new HashSet<string>();
        var (scanner, _, libraryId, _) = await ScanOnceWithFailing(unitOfWork, context, "Failed File Scan Series - Manga",
            OneBrokenVolume, failing);
        var seriesId = await SeriesId(context, libraryId, "Spice and Wolf");

        failing.Add(BrokenVolume);
        await scanner.ScanSeries(seriesId);

        var row = await context.MediaError.AsNoTracking().SingleAsync();
        Assert.Equal(seriesId, row.SeriesId);
    }

    [Fact]
    public async Task ScanSeries_FailedFileInAFolderSharedBySeries_HasNoSeries()
    {
        var (unitOfWork, context, _) = await CreateDatabase();
        var scannerHelper = new ScannerHelper(unitOfWork, testOutputHelper);
        var failing = new HashSet<string>();
        var (scanner, _, libraryId, root) = await ScanOnceWithFailing(unitOfWork, context, "Failed File Shared Folder - Manga",
            ["Shared/Alpha v01.cbz", "Shared/Beta v01.cbz"], failing);
        var alphaId = await SeriesId(context, libraryId, "Alpha");

        failing.Add("Alpha v02.cbz");
        await scannerHelper.Scaffold(root, ["Shared/Alpha v02.cbz"]);
        await scanner.ScanSeries(alphaId);

        var row = await context.MediaError.AsNoTracking().SingleAsync();
        Assert.Null(row.SeriesId);
    }

    [Fact]
    public async Task ScanSeries_OnlyFileFails_RowBelongsToTheScannedSeries()
    {
        var (unitOfWork, context, _) = await CreateDatabase();
        var failing = new HashSet<string>();
        var (scanner, _, libraryId, _) = await ScanOnceWithFailing(unitOfWork, context, "Failed File Only File - Manga",
            ["Spice and Wolf/Spice and Wolf Vol. 1.cbz"], failing);
        var seriesId = await SeriesId(context, libraryId, "Spice and Wolf");

        failing.Add("Spice and Wolf Vol. 1.cbz");
        await scanner.ScanSeries(seriesId);

        var row = await context.MediaError.AsNoTracking().SingleAsync();
        Assert.Equal(seriesId, row.SeriesId);
    }

    [Fact]
    public async Task ScanSeries_FailedFileAloneInANewSubfolder_BelongsToTheScannedSeries()
    {
        var (unitOfWork, context, _) = await CreateDatabase();
        var scannerHelper = new ScannerHelper(unitOfWork, testOutputHelper);
        var failing = new HashSet<string>();
        var (scanner, _, libraryId, root) = await ScanOnceWithFailing(unitOfWork, context, "Failed File New Subfolder - Manga",
            ["Spice and Wolf/Spice and Wolf Vol. 1.cbz"], failing);
        var seriesId = await SeriesId(context, libraryId, "Spice and Wolf");

        failing.Add("Spice and Wolf Vol. 3.cbz");
        await scannerHelper.Scaffold(root, ["Spice and Wolf/Extras/Spice and Wolf Vol. 3.cbz"]);
        await scanner.ScanSeries(seriesId);

        var row = await context.MediaError.AsNoTracking().SingleAsync();
        Assert.Equal(seriesId, row.SeriesId);
    }

    [Fact]
    public async Task ProducerRows_InAReadFolder_GoWhenTheFileChangedOrIsGone()
    {
        var (unitOfWork, context, _) = await CreateDatabase();
        var (scanner, _, libraryId, root) = await ScanOnceWithFailing(unitOfWork, context, "Producer Rows - Manga",
            OneBrokenVolume, []);
        var seriesFolder = Parser.NormalizePath(Path.Join(root, "Spice and Wolf"));

        MediaError ProducerRow(string path, long bytes, DateTime writeTime)
        {
            var row = new MediaErrorBuilder(path).WithProducer(MediaErrorProducer.ArchiveService)
                .WithReason(MediaErrorReason.CoverFailed).WithDetails("details").Build();
            row.LibraryId = libraryId;
            row.Bytes = bytes;
            row.FileLastWriteTimeUtc = writeTime;
            return row;
        }

        var unchanged = $"{seriesFolder}/Spice and Wolf Vol. 1.cbz";
        var changed = $"{seriesFolder}/{BrokenVolume}";
        var gone = $"{seriesFolder}/Spice and Wolf Vol. 3.cbz";
        var notRead = Parser.NormalizePath(Path.GetFullPath(Path.Join(root, "..", "Not Scanned", "Other.cbz")));
        context.MediaError.AddRange(
            ProducerRow(unchanged, new FileInfo(unchanged).Length, File.GetLastWriteTimeUtc(unchanged)),
            ProducerRow(changed, new FileInfo(changed).Length + 1, File.GetLastWriteTimeUtc(changed)),
            ProducerRow(gone, 100, DateTime.UtcNow),
            ProducerRow(notRead, 100, DateTime.UtcNow));
        await context.SaveChangesAsync();

        await scanner.ScanLibrary(libraryId, true);

        var paths = await context.MediaError.AsNoTracking().Select(m => m.FilePath).ToListAsync();
        Assert.Equal([notRead, unchanged], paths.Order());
    }

    [Fact]
    public async Task ProducerRow_LastLooseFileDeletedFromAParentFolder_Goes()
    {
        var (unitOfWork, context, _) = await CreateDatabase();
        var (scanner, libraryId) = await ScanOnce(unitOfWork, "Producer Row Last Loose File - Manga",
            ["Berserk/Berserk Vol. 1/Berserk Vol. 1 Ch. 0001.cbz", "Berserk/Berserk Vol. 3.cbz"]);
        var root = await LibraryRoot(context, libraryId);
        var looseFile = Path.Join(root, "Berserk", "Berserk Vol. 3.cbz");
        var row = new MediaErrorBuilder(Parser.NormalizePath(looseFile)).WithProducer(MediaErrorProducer.ArchiveService)
            .WithReason(MediaErrorReason.CoverFailed).WithDetails("details").Build();
        row.LibraryId = libraryId;
        row.Bytes = new FileInfo(looseFile).Length;
        row.FileLastWriteTimeUtc = File.GetLastWriteTimeUtc(looseFile);
        context.MediaError.Add(row);
        await context.SaveChangesAsync();

        File.Delete(looseFile);
        Directory.SetLastWriteTime(Path.Join(root, "Berserk"), DateTime.Now.AddSeconds(2));
        await scanner.ScanLibrary(libraryId);

        Assert.Empty(await context.MediaError.ToListAsync());
    }

    private sealed class FailNamedFiles(IReadingItemService inner, ISet<string> failing) : IReadingItemService
    {
        public ConcurrentQueue<string> Parsed { get; } = new();

        public int GetNumberOfPages(string filePath, MangaFormat format) => inner.GetNumberOfPages(filePath, format);

        public OpenedCover? OpenCover(string filePath, MangaFormat format) => inner.OpenCover(filePath, format);

        public void Extract(string fileFilePath, string targetDirectory, MangaFormat format, int imageCount = 1) =>
            inner.Extract(fileFilePath, targetDirectory, format, imageCount);

        public ParseFileResult ParseFile(string path, string rootPath, string libraryRoot, LibraryType type, bool enableMetadata)
        {
            var name = Path.GetFileName(path);
            Parsed.Enqueue(name);
            return failing.Contains(name)
                ? ParseFileResult.Failed(new ParseIssue(MediaErrorReason.CorruptEpub, "details"))
                : inner.ParseFile(path, rootPath, libraryRoot, type, enableMetadata);
        }
    }

    /// <param name="failing">File names the scan reader fails on, read on every parse so a test can change it between scans</param>
    private async Task<(ScannerService Scanner, FailNamedFiles Reader, int LibraryId, string Root)> ScanOnceWithFailing(
        IUnitOfWork unitOfWork, DataContext context, string testcase, string[] files, HashSet<string> failing,
        IEventHub? eventHub = null, Dictionary<string, ComicInfo>? comicInfos = null)
    {
        var scannerHelper = new ScannerHelper(unitOfWork, testOutputHelper);
        var library = await scannerHelper.GenerateScannerData(testcase, [.. files], comicInfos ?? new Dictionary<string, ComicInfo>());
        ScannerHelper.Backdate(library.Folders.First().Path, TimeSpan.FromHours(1));

        FailNamedFiles? reader = null;
        var scanner = scannerHelper.CreateServices(wrapScanReader: inner => reader = new FailNamedFiles(inner, failing),
            eventHub: eventHub);
        await scanner.ScanLibrary(library.Id);
        reader!.Parsed.Clear();

        return (scanner, reader, library.Id, await LibraryRoot(context, library.Id));
    }

    #endregion

    #region Changed Files Only

    private const string ChapterSeries = "Spice and Wolf";

    private static string ChapterFile(string number) => $"{ChapterSeries}/{ChapterSeries} Ch. {number}.cbz";

    private static Dictionary<string, ComicInfo> ChapterInfos(params string[] numbers)
    {
        return numbers.ToDictionary(n => Path.GetFileName(ChapterFile(n)), n => new ComicInfo { Series = ChapterSeries, Number = n });
    }

    private async Task AddChapters(IUnitOfWork unitOfWork, string root, params string[] numbers)
    {
        await new ScannerHelper(unitOfWork, testOutputHelper).Scaffold(root, [.. numbers.Select(ChapterFile)], ChapterInfos(numbers));
    }

    private static readonly string[] FiveChapters = ["001", "002", "003", "004", "005"];

    [Fact]
    public async Task ScanLibrary_FileAddedToFolder_ParsesOnlyTheNewFile()
    {
        var (unitOfWork, context, _) = await CreateDatabase();
        var (scanner, reader, libraryId, root) = await ScanOnceWithFailing(unitOfWork, context, "Changed Files Library Add - Manga",
            [.. FiveChapters.Select(ChapterFile)], [], comicInfos: ChapterInfos(FiveChapters));

        await AddChapters(unitOfWork, root, "006");
        await scanner.ScanLibrary(libraryId);

        Assert.Equal(["Spice and Wolf Ch. 006.cbz"], reader.Parsed);
        Assert.Equal(6, await SeriesFileCount(context, await SeriesId(context, libraryId, ChapterSeries)));
    }

    [Fact]
    public async Task ScanSeries_NotForced_ParsesOnlyTheNewFile()
    {
        var (unitOfWork, context, _) = await CreateDatabase();
        var (scanner, reader, libraryId, root) = await ScanOnceWithFailing(unitOfWork, context, "Changed Files Series Add - Manga",
            [.. FiveChapters.Select(ChapterFile)], [], comicInfos: ChapterInfos(FiveChapters));
        var seriesId = await SeriesId(context, libraryId, ChapterSeries);

        await AddChapters(unitOfWork, root, "006");
        await scanner.ScanSeries(seriesId, false);

        Assert.Equal(["Spice and Wolf Ch. 006.cbz"], reader.Parsed);
        Assert.Equal(6, await SeriesFileCount(context, seriesId));
    }

    [Fact]
    public async Task ScanSeries_NotForced_NoChange_LeavesTheSeries()
    {
        var (unitOfWork, context, _) = await CreateDatabase();
        var eventHub = Substitute.For<IEventHub>();
        var (scanner, reader, libraryId, _) = await ScanOnceWithFailing(unitOfWork, context, "Changed Files Series No Change - Manga",
            [.. FiveChapters.Select(ChapterFile)], [], eventHub, ChapterInfos(FiveChapters));
        var seriesId = await SeriesId(context, libraryId, ChapterSeries);
        var before = await LastFolderScanned(context, libraryId);
        eventHub.ClearReceivedCalls();

        await scanner.ScanSeries(seriesId, false);

        Assert.Empty(reader.Parsed);
        Assert.Equal(before, await LastFolderScanned(context, libraryId));
        Assert.Equal(5, await SeriesFileCount(context, seriesId));
        await eventHub.DidNotReceive().SendMessageAsync(MessageFactory.Error, Arg.Any<SignalRMessageDto>(), Arg.Any<bool>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task ScanLibrary_FileRemovedFromFolder_RemovesOnlyItsChapter()
    {
        var (unitOfWork, context, _) = await CreateDatabase();
        var (scanner, libraryId) = await ScanOnce(unitOfWork, "Changed Files Remove - Manga",
            [.. FiveChapters.Select(ChapterFile)], ChapterInfos(FiveChapters));
        var seriesId = await SeriesId(context, libraryId, ChapterSeries);
        var chapterIds = await ChapterIdsByFile(context, seriesId);

        File.Delete(Path.Join(await LibraryRoot(context, libraryId), ChapterFile("003")));
        await scanner.ScanLibrary(libraryId);

        var after = await ChapterIdsByFile(context, seriesId);
        Assert.Equal(chapterIds.Where(c => c.Key != "Spice and Wolf Ch. 003.cbz"), after);
    }

    [Fact]
    public async Task ScanLibrary_FileRetaggedToOtherSeries_LeavesTheFirstSeries()
    {
        var (unitOfWork, context, _) = await CreateDatabase();
        var (scanner, libraryId) = await ScanOnce(unitOfWork, "Changed Files Retagged - Manga",
            [.. FiveChapters.Select(ChapterFile)], ChapterInfos(FiveChapters));

        var retagged = Path.Join(await LibraryRoot(context, libraryId), ChapterFile("003"));
        File.Delete(retagged);
        await new ScannerHelper(unitOfWork, testOutputHelper).Scaffold(await LibraryRoot(context, libraryId), [ChapterFile("003")],
            new Dictionary<string, ComicInfo> { ["Spice and Wolf Ch. 003.cbz"] = new() { Series = "Beta", Number = "003" } });
        await scanner.ScanLibrary(libraryId);

        Assert.Equal(4, await SeriesFileCount(context, await SeriesId(context, libraryId, ChapterSeries)));
        Assert.Equal(1, await SeriesFileCount(context, await SeriesId(context, libraryId, "Beta")));
        Assert.Equal(5, await context.MangaFile.CountAsync(f => f.Chapter.Volume.Series.LibraryId == libraryId));
    }

    [Fact]
    public async Task ScanLibrary_KeptFileWithMetadataIssue_KeepsItsMediaError()
    {
        var (unitOfWork, context, _) = await CreateDatabase();
        var scannerHelper = new ScannerHelper(unitOfWork, testOutputHelper);
        var library = await scannerHelper.GenerateScannerData("Changed Files Metadata Issue - Manga",
            [.. FiveChapters.Select(ChapterFile)], ChapterInfos(FiveChapters));
        ScannerHelper.Backdate(library.Folders.First().Path, TimeSpan.FromHours(1));
        var scanner = scannerHelper.CreateServices(wrapScanReader: inner => new MetadataIssueOnNamedFiles(inner, "Spice and Wolf Ch. 003.cbz"));
        await scanner.ScanLibrary(library.Id);
        Assert.Single(await context.MediaError.ToListAsync());

        await AddChapters(unitOfWork, await LibraryRoot(context, library.Id), "006");
        await scanner.ScanLibrary(library.Id);

        var row = Assert.Single(await context.MediaError.ToListAsync());
        Assert.EndsWith("Spice and Wolf Ch. 003.cbz", row.FilePath);
    }

    private sealed class MetadataIssueOnNamedFiles(IReadingItemService inner, params string[] names) : IReadingItemService
    {
        public int GetNumberOfPages(string filePath, MangaFormat format) => inner.GetNumberOfPages(filePath, format);

        public OpenedCover? OpenCover(string filePath, MangaFormat format) => inner.OpenCover(filePath, format);

        public void Extract(string fileFilePath, string targetDirectory, MangaFormat format, int imageCount = 1) =>
            inner.Extract(fileFilePath, targetDirectory, format, imageCount);

        public ParseFileResult ParseFile(string path, string rootPath, string libraryRoot, LibraryType type, bool enableMetadata)
        {
            var result = inner.ParseFile(path, rootPath, libraryRoot, type, enableMetadata);
            return names.Contains(Path.GetFileName(path))
                ? result with { Issue = new ParseIssue(MediaErrorReason.MetadataUnreadable, "details") }
                : result;
        }
    }

    private static async Task<Dictionary<string, int>> ChapterIdsByFile(DataContext context, int seriesId)
    {
        var rows = await context.MangaFile
            .Where(f => f.Chapter.Volume.SeriesId == seriesId)
            .Select(f => new { f.FilePath, f.ChapterId })
            .ToListAsync();

        return rows.OrderBy(r => r.FilePath).ToDictionary(r => Path.GetFileName(r.FilePath), r => r.ChapterId);
    }

    [Fact]
    public async Task ScanLibrary_NewFileSpellsVolumeDifferently_JoinsExistingVolume()
    {
        var (unitOfWork, context, _) = await CreateDatabase();
        var (scanner, libraryId) = await ScanOnce(unitOfWork, "Changed Files Volume Spelling - Manga",
            ["Spelled Twice/Spelled Twice Ch. 1.cbz"],
            new Dictionary<string, ComicInfo> { ["Spelled Twice Ch. 1.cbz"] = new() { Series = "Spelled Twice", Volume = "1", Number = "1" } });

        await new ScannerHelper(unitOfWork, testOutputHelper).Scaffold(await LibraryRoot(context, libraryId), ["Spelled Twice/Spelled Twice Ch. 2.cbz"],
            new Dictionary<string, ComicInfo> { ["Spelled Twice Ch. 2.cbz"] = new() { Series = "Spelled Twice", Volume = "1.0", Number = "2" } });
        await scanner.ScanLibrary(libraryId);

        var volumes = await context.Volume.AsNoTracking()
            .Where(v => v.Series.LibraryId == libraryId)
            .Select(v => new { v.LookupName, Chapters = v.Chapters.Count })
            .ToListAsync();
        var volume = Assert.Single(volumes);
        Assert.Equal("1", volume.LookupName);
        Assert.Equal(2, volume.Chapters);
    }

    [Fact]
    public async Task ScanLibrary_SkippedFileHoldsLocalizedName_NameKept()
    {
        var (unitOfWork, context, _) = await CreateDatabase();
        var (scanner, libraryId) = await ScanOnce(unitOfWork, "Changed Files Localized Kept - Manga",
            [ChapterFile("001"), ChapterFile("002")], new Dictionary<string, ComicInfo>
            {
                ["Spice and Wolf Ch. 001.cbz"] = new() { Series = ChapterSeries, LocalizedSeries = "Ookami to Koushinryou", Number = "001" },
                ["Spice and Wolf Ch. 002.cbz"] = new() { Series = ChapterSeries, Number = "002" },
            });

        await AddChapters(unitOfWork, await LibraryRoot(context, libraryId), "003");
        await scanner.ScanLibrary(libraryId);

        var series = await context.Series.AsNoTracking().SingleAsync(s => s.LibraryId == libraryId);
        Assert.Equal("Ookami to Koushinryou", series.LocalizedName);
    }

    [Fact]
    public async Task ScanLibrary_SpecialAdded_KeepsSpecialOrder()
    {
        var (unitOfWork, context, _) = await CreateDatabase();
        var specials = new[] { "SP01", "SP02" };
        var (scanner, libraryId) = await ScanOnce(unitOfWork, "Changed Files Specials - Manga",
            [ChapterFile("001"), .. specials.Select(SpecialFile)], new Dictionary<string, ComicInfo>
            {
                ["Spice and Wolf Ch. 001.cbz"] = new() { Series = ChapterSeries, Number = "001" },
                ["Spice and Wolf SP01.cbz"] = new() { Series = ChapterSeries },
                ["Spice and Wolf SP02.cbz"] = new() { Series = ChapterSeries },
            });

        await new ScannerHelper(unitOfWork, testOutputHelper).Scaffold(await LibraryRoot(context, libraryId), [SpecialFile("SP03")],
            new Dictionary<string, ComicInfo> { ["Spice and Wolf SP03.cbz"] = new() { Series = ChapterSeries } });
        await scanner.ScanLibrary(libraryId);

        var orders = await SortOrderByFile(context, libraryId);
        Assert.Equal([0f, 1f, 2f],
            [orders["Spice and Wolf SP01.cbz"], orders["Spice and Wolf SP02.cbz"], orders["Spice and Wolf SP03.cbz"]]);

        static string SpecialFile(string name) => $"{ChapterSeries}/Specials/{ChapterSeries} {name}.cbz";
    }

    [Theory]
    [InlineData("15.UH", "15.BEY")]
    [InlineData("15.UH", "15")]
    [InlineData("4-6", "4")]
    [InlineData("4", "4-6")]
    public async Task ScanLibrary_SameBaseChapterAdded_KeepsChapterOrder(string kept, string added)
    {
        var (unitOfWork, context, _) = await CreateDatabase();
        var (scanner, libraryId) = await ScanOnce(unitOfWork, $"Changed Files Same Base {kept} {added} - Manga",
            [ChapterFile(kept)], ChapterInfos(kept));
        await AddChapters(unitOfWork, await LibraryRoot(context, libraryId), added);
        await scanner.ScanLibrary(libraryId);

        var orders = await SortOrderByFile(context, libraryId);
        Assert.Equal(2, orders.Count);
        Assert.Equal(2, orders.Values.Distinct().Count());
    }

    private static async Task<Dictionary<string, float>> SortOrderByFile(DataContext context, int libraryId)
    {
        var rows = await context.MangaFile
            .Where(f => f.Chapter.Volume.Series.LibraryId == libraryId)
            .Select(f => new { f.FilePath, f.Chapter.SortOrder })
            .ToListAsync();

        return rows.ToDictionary(r => Path.GetFileName(r.FilePath), r => r.SortOrder);
    }

    #endregion

    private async Task<(ScannerService Scanner, int LibraryId)> ScanOnce(IUnitOfWork unitOfWork,
        string testcase, string[] files, Dictionary<string, ComicInfo>? comicInfos = null)
    {
        var scannerHelper = new ScannerHelper(unitOfWork, testOutputHelper);
        var library = await scannerHelper.GenerateScannerData(testcase, [.. files], comicInfos ?? new Dictionary<string, ComicInfo>());
        ScannerHelper.Backdate(library.Folders.First().Path, TimeSpan.FromHours(1));

        var scanner = scannerHelper.CreateServices();
        await scanner.ScanLibrary(library.Id);

        return (scanner, library.Id);
    }

    private static Task<Dictionary<int, DateTime>> LastFolderScanned(DataContext context, int libraryId)
    {
        return context.Series
            .AsNoTracking()
            .Where(s => s.LibraryId == libraryId)
            .ToDictionaryAsync(s => s.Id, s => s.LastFolderScanned);
    }

    private static async Task<string> LibraryRoot(DataContext context, int libraryId)
    {
        var path = await context.FolderPath
            .Where(f => f.LibraryId == libraryId)
            .Select(f => f.Path)
            .SingleAsync();

        return Parser.NormalizePath(path);
    }
}
