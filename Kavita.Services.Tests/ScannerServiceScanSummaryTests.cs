using Hangfire;
using Hangfire.InMemory;
using Kavita.API.Services.SignalR;
using Kavita.Database.Tests;
using Kavita.Models.DTOs.SignalR;
using Kavita.Models.DTOs.SignalR.Bodies;
using Kavita.Models.Metadata;
using Kavita.Models.Builders;
using Kavita.Services.Scanner;
using Kavita.Services.Tests.Helpers;
using System.IO.Abstractions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using Xunit.Abstractions;

namespace Kavita.Services.Tests;

[Collection(HangfireStorageCollection.Name)]
public class ScannerServiceScanSummaryTests(ITestOutputHelper testOutputHelper) : AbstractDbTest(testOutputHelper)
{
    private const string Volume1 = "Spice and Wolf/Spice and Wolf Vol. 1";

    private static readonly List<string> Files =
    [
        $"{Volume1}/Spice and Wolf Vol. 1 Ch. 0001.cbz",
        $"{Volume1}/Spice and Wolf Vol. 1 Ch. 0002.cbz",
        $"{Volume1}/Spice and Wolf Vol. 1 Ch. 0003.cbz",
    ];

    private readonly IEventHub _eventHub = Substitute.For<IEventHub>();

    private async Task<(ScannerService Scanner, int LibraryId, string Root)> ScanOnce(string testcase, List<string>? files = null)
    {
        var (unitOfWork, _, _) = await CreateDatabase();
        var scannerHelper = new ScannerHelper(unitOfWork, testOutputHelper);

        var library = await scannerHelper.GenerateScannerData($"{testcase} - Manga", files ?? Files, new Dictionary<string, ComicInfo>());
        var scanner = scannerHelper.CreateServices(eventHub: _eventHub);
        await scanner.ScanLibrary(library.Id);

        return (scanner, library.Id, library.Folders.First().Path);
    }

    private LibraryScanEndedEventBodyDto LastSummary()
    {
        return Summaries().Last();
    }

    private List<LibraryScanEndedEventBodyDto> Summaries()
    {
        return _eventHub.ReceivedCalls()
            .Where(c => c.GetMethodInfo().Name == nameof(IEventHub.SendMessageAsync))
            .Select(c => c.GetArguments()[1])
            .OfType<SignalRMessageDto>()
            .Select(m => m.Body)
            .OfType<LibraryScanEndedEventBodyDto>()
            .ToList();
    }

    /// <returns>The onlyAdmins argument of each ScanSeries send</returns>
    private List<bool> ScanSeriesSends()
    {
        return _eventHub.ReceivedCalls()
            .Where(c => c.GetMethodInfo().Name == nameof(IEventHub.SendMessageAsync))
            .Select(c => c.GetArguments())
            .Where(args => (string) args[0]! == MessageFactory.ScanSeries)
            .Select(args => (bool) args[2]!)
            .ToList();
    }

    private List<LibraryScanProgressEventBodyDto> ScanProgressBodies()
    {
        return _eventHub.ReceivedCalls()
            .Where(c => c.GetMethodInfo().Name == nameof(IEventHub.SendMessageAsync))
            .Select(c => c.GetArguments()[1])
            .OfType<SignalRMessageDto>()
            .Select(m => m.Body)
            .OfType<LibraryScanProgressEventBodyDto>()
            .ToList();
    }

    private ScanSeriesEventBodyDto LastScannedSeries()
    {
        return _eventHub.ReceivedCalls()
            .Where(c => c.GetMethodInfo().Name == nameof(IEventHub.SendMessageAsync))
            .Select(c => c.GetArguments()[1])
            .OfType<SignalRMessageDto>()
            .Select(m => m.Body)
            .OfType<ScanSeriesEventBodyDto>()
            .Last();
    }

    // The scanner skips a folder whose write time matches the last scan to the second
    private static void TouchFolder(string root)
    {
        Directory.SetLastWriteTime(Path.Combine(root, Volume1), DateTime.Now.AddSeconds(2));
    }

    [Fact]
    public async Task FirstScan_CountsEveryChapterAsAdded()
    {
        var (_, libraryId, _) = await ScanOnce(nameof(FirstScan_CountsEveryChapterAsAdded));

        var summary = LastSummary();

        Assert.Equal(libraryId, summary.LibraryId);
        Assert.Equal(1, summary.SeriesAdded);
        Assert.Equal(3, summary.ChaptersAdded);
        Assert.Equal(0, summary.ChaptersUpdated);
        Assert.Equal(0, summary.ChaptersRemoved);
    }

    [Fact]
    public async Task ForcedRescan_WithNoDiskChange_UpdatesNothing()
    {
        var (scanner, libraryId, _) = await ScanOnce(nameof(ForcedRescan_WithNoDiskChange_UpdatesNothing));

        await scanner.ScanLibrary(libraryId, forceUpdate: true);

        var summary = LastSummary();
        Assert.Equal(0, summary.SeriesAdded);
        Assert.Equal(0, summary.ChaptersAdded);
        Assert.Equal(0, summary.ChaptersUpdated);
        Assert.Equal(0, summary.ChaptersRemoved);
    }

    [Fact]
    public async Task RescanAfterFileChanged_CountsChapterUpdated()
    {
        var (scanner, libraryId, root) = await ScanOnce(nameof(RescanAfterFileChanged_CountsChapterUpdated));

        File.SetLastWriteTime(Path.Combine(root, Files[0]), DateTime.Now.AddSeconds(2));
        TouchFolder(root);
        await scanner.ScanLibrary(libraryId);

        var summary = LastSummary();
        Assert.Equal(0, summary.ChaptersAdded);
        Assert.Equal(1, summary.ChaptersUpdated);
        Assert.Equal(0, summary.ChaptersRemoved);
    }

    [Fact]
    public async Task RescanAfterFileDeleted_CountsChapterRemoved()
    {
        var (scanner, libraryId, root) = await ScanOnce(nameof(RescanAfterFileDeleted_CountsChapterRemoved));

        File.Delete(Path.Combine(root, Files[2]));
        TouchFolder(root);
        await scanner.ScanLibrary(libraryId);

        var summary = LastSummary();
        Assert.Equal(0, summary.ChaptersAdded);
        Assert.Equal(0, summary.ChaptersUpdated);
        Assert.Equal(1, summary.ChaptersRemoved);
    }

    [Fact]
    public async Task RescanAfterSeriesFolderDeleted_CountsSeriesRemoved()
    {
        // A second series keeps the root from being empty, an empty root aborts the scan
        var (scanner, libraryId, root) = await ScanOnce(nameof(RescanAfterSeriesFolderDeleted_CountsSeriesRemoved),
            [..Files, "Accel World/Accel World v01.cbz"]);

        Directory.Delete(Path.Combine(root, "Spice and Wolf"), true);
        Directory.SetLastWriteTime(root, DateTime.Now.AddSeconds(2));
        await scanner.ScanLibrary(libraryId);

        var summary = LastSummary();
        Assert.Equal(1, summary.SeriesRemoved);
        Assert.Equal(0, summary.ChaptersAdded);
    }

    [Fact]
    public async Task ScanSeries_DuplicateSeriesRows_CountsSeriesFailed()
    {
        var (unitOfWork, context, _) = await CreateDatabase();
        var scannerHelper = new ScannerHelper(unitOfWork, testOutputHelper);
        var library = await scannerHelper.GenerateScannerData($"{nameof(ScanSeries_DuplicateSeriesRows_CountsSeriesFailed)} - Manga", Files,
            new Dictionary<string, ComicInfo>());
        var scanner = scannerHelper.CreateServices(eventHub: _eventHub);
        await scanner.ScanLibrary(library.Id);
        var scanned = LastScannedSeries();

        // Duplicate volumes are merged by the scan, a second series with the same name still fails the lookup
        var existing = await context.Series.SingleAsync(s => s.Id == scanned.SeriesId);
        context.Series.Add(new SeriesBuilder(existing.Name).WithFormat(existing.Format).WithLibraryId(existing.LibraryId).Build());
        await context.SaveChangesAsync();
        _eventHub.ClearReceivedCalls();

        await scanner.ScanSeries(scanned.SeriesId);

        var summary = LastSummary();
        Assert.Equal(1, summary.SeriesFailed);
        Assert.Equal(0, summary.ChaptersAdded);
    }

    [Fact]
    public async Task FirstScan_SendsScanSeriesToReaders()
    {
        await ScanOnce(nameof(FirstScan_SendsScanSeriesToReaders));

        Assert.Equal([false], ScanSeriesSends());
    }

    [Fact]
    public async Task ForcedRescan_WithNoDiskChange_SendsScanSeriesToReaders()
    {
        var (scanner, libraryId, _) = await ScanOnce(nameof(ForcedRescan_WithNoDiskChange_SendsScanSeriesToReaders));
        _eventHub.ClearReceivedCalls();

        await scanner.ScanLibrary(libraryId, forceUpdate: true);

        Assert.Equal([false], ScanSeriesSends());
    }

    [Fact]
    public async Task LibraryScan_ProgressHasNoSeriesScan()
    {
        await ScanOnce(nameof(LibraryScan_ProgressHasNoSeriesScan));

        var bodies = ScanProgressBodies();

        Assert.NotEmpty(bodies);
        Assert.All(bodies, b => Assert.Null(b.SeriesScan));
    }

    [Fact]
    public async Task ScanSeries_EveryProgressFrameCarriesTheSeries()
    {
        var (scanner, _, _) = await ScanOnce(nameof(ScanSeries_EveryProgressFrameCarriesTheSeries));
        var scanned = LastScannedSeries();
        _eventHub.ClearReceivedCalls();

        await scanner.ScanSeries(scanned.SeriesId);

        var bodies = ScanProgressBodies();

        Assert.True(bodies.Count >= 2, "Expected the started frame and at least one per-series update");
        Assert.All(bodies, b => Assert.Equal(new SeriesScanTargetDto(scanned.SeriesId, "Spice and Wolf"), b.SeriesScan));
    }

    [Fact]
    public async Task ScanLibrary_EndsTheJob()
    {
        await ScanOnce(nameof(ScanLibrary_EndsTheJob));

        Assert.True(LastSummary().EndsJob);
    }

    [Fact]
    public async Task ScanSeries_EndsTheJob()
    {
        var (scanner, _, _) = await ScanOnce(nameof(ScanSeries_EndsTheJob));
        var scanned = LastScannedSeries();
        _eventHub.ClearReceivedCalls();

        await scanner.ScanSeries(scanned.SeriesId);

        Assert.True(LastSummary().EndsJob);
    }

    [Fact]
    public async Task ScanLibrary_ThatThrows_StillEndsTheJob()
    {
        _eventHub.SendMessageAsync(MessageFactory.ScanSeries, Arg.Any<SignalRMessageDto>(), Arg.Any<bool>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromException(new InvalidOperationException("Boom")));

        await Assert.ThrowsAsync<InvalidOperationException>(() => ScanOnce(nameof(ScanLibrary_ThatThrows_StillEndsTheJob)));

        Assert.True(LastSummary().EndsJob);
        var failed = _eventHub.ReceivedCalls()
            .Where(c => c.GetMethodInfo().Name == nameof(IEventHub.SendMessageAsync))
            .Select(c => c.GetArguments()[1])
            .OfType<SignalRMessageDto>()
            .Single(m => m.Code == MessageEventCode.LibraryScanFailed);
        Assert.Equal("Boom", failed.SubTitle);
    }

    [Fact]
    public async Task ScanSeries_RootFailsDuringWalk_SendsScanSeriesFailed()
    {
        var (unitOfWork, context, _) = await CreateDatabase();
        var scannerHelper = new ScannerHelper(unitOfWork, testOutputHelper);
        var library = await scannerHelper.GenerateScannerData($"{nameof(ScanSeries_RootFailsDuringWalk_SendsScanSeriesFailed)} - Manga",
            Files, new Dictionary<string, ComicInfo>());
        await scannerHelper.CreateServices(eventHub: _eventHub).ScanLibrary(library.Id);
        var scanned = LastScannedSeries();
        _eventHub.ClearReceivedCalls();

        var root = library.Folders.First().Path;
        var fs = UnreadableFolders.FailListings(new FileSystem(), path => new ArgumentException($"Listing {path} failed"),
            Path.Join(root, "Spice and Wolf"), Path.Join(root, Volume1));
        var scanner = scannerHelper.CreateServices(new DirectoryService(NullLogger<DirectoryService>.Instance, fs), fs, eventHub: _eventHub);

        await Assert.ThrowsAsync<ArgumentException>(() => scanner.ScanSeries(scanned.SeriesId));

        var codes = _eventHub.ReceivedCalls()
            .Where(c => c.GetMethodInfo().Name == nameof(IEventHub.SendMessageAsync))
            .Select(c => c.GetArguments()[1])
            .OfType<SignalRMessageDto>()
            .Where(m => m.Code != null)
            .ToList();
        Assert.DoesNotContain(codes, m => m.Code == MessageEventCode.LibraryScanFailed);
        var failed = Assert.Single(codes, m => m.Code == MessageEventCode.ScanSeriesFailed);
        Assert.Equal(library.Name, failed.Body!.GetType().GetProperty("LibraryName")!.GetValue(failed.Body));
        Assert.True(await context.Series.AnyAsync(s => s.Id == scanned.SeriesId));
    }

    [Fact]
    public async Task ScanLibraries_OnlyTheLastLibraryEndsTheJob()
    {
        // ScanLibraries waits 4 hours on a library that has a scan job in storage, other classes leave theirs behind
        JobStorage.Current = new InMemoryStorage();
        var (unitOfWork, _, _) = await CreateDatabase();
        var scannerHelper = new ScannerHelper(unitOfWork, testOutputHelper);
        await scannerHelper.GenerateScannerData($"{nameof(ScanLibraries_OnlyTheLastLibraryEndsTheJob)} A - Manga", Files, new Dictionary<string, ComicInfo>());
        await scannerHelper.GenerateScannerData($"{nameof(ScanLibraries_OnlyTheLastLibraryEndsTheJob)} B - Manga", Files, new Dictionary<string, ComicInfo>());

        await scannerHelper.CreateServices(eventHub: _eventHub).ScanLibraries();

        var endsJob = Summaries().Select(s => s.EndsJob).ToList();
        Assert.True(endsJob.Count >= 2, "Expected a scan ended event per library");
        Assert.Equal([..Enumerable.Repeat(false, endsJob.Count - 1), true], endsJob);
    }
}
