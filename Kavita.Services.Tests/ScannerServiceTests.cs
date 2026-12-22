using Hangfire;
using Kavita.API.Repositories;
using Kavita.API.Services;
using Kavita.Common.Extensions;
using Kavita.Database;
using Kavita.Database.Tests;
using Kavita.Models.Entities;
using Kavita.Models.Builders;
using Kavita.Models.Entities.Enums;
using Kavita.Models.Entities.Enums.KavitaPlus;
using Kavita.Models.Entities.History;
using Kavita.Models.Entities.Progress;
using Kavita.Models.Entities.ReadingLists;
using Kavita.Models.Entities.Scrobble;
using Kavita.Models.Entities.User;
using Kavita.Models.Metadata;
using Kavita.Models.Parser;
using Kavita.Services.Builders;
using Kavita.Services.ReadingLists;
using Kavita.Services.Scanner;
using Kavita.Services.Tests.Helpers;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using NSubstitute;
using Xunit.Abstractions;

namespace Kavita.Services.Tests;

public class ScannerServiceTests: AbstractDbTest
{
    private readonly ITestOutputHelper _testOutputHelper;

    public ScannerServiceTests(ITestOutputHelper testOutputHelper): base(testOutputHelper)
    {
        _testOutputHelper = testOutputHelper;

        // Set up Hangfire to use in-memory storage for testing
        GlobalConfiguration.Configuration.UseInMemoryStorage();
    }


    protected async Task SetAllSeriesLastScannedInThePast(DataContext context, Library library, TimeSpan? duration = null)
    {
        foreach (var series in library.Series)
        {
            await SetLastScannedInThePast(context, series, duration, false);
        }
        await context.SaveChangesAsync();
    }

    protected async Task SetLastScannedInThePast(DataContext context, Series series, TimeSpan? duration = null, bool save = true)
    {
        duration ??= TimeSpan.FromMinutes(2);
        series.LastFolderScanned = DateTime.Now.Subtract(duration.Value);
        context.Series.Update(series);

        if (save)
        {
            await context.SaveChangesAsync();
        }
    }

    [Fact]
    public async Task ScanLibrary_ComicVine_PublisherFolder()
    {
        var (unitOfWork, _, _) = await CreateDatabase();
        var scannerHelper = new ScannerHelper(unitOfWork, _testOutputHelper);

        var testcase = "Publisher - ComicVine.json";
        var library = await scannerHelper.GenerateScannerData(testcase);
        var scanner = scannerHelper.CreateServices();
        await scanner.ScanLibrary(library.Id);
        var postLib = await unitOfWork.LibraryRepository.GetLibraryForIdAsync(library.Id, LibraryIncludes.Series);

        Assert.NotNull(postLib);
        Assert.Equal(4, postLib.Series.Count);
    }

    [Fact]
    public async Task ScanLibrary_ShouldCombineNestedFolder()
    {
        var (unitOfWork, _, _) = await CreateDatabase();
        var scannerHelper = new ScannerHelper(unitOfWork, _testOutputHelper);

        var testcase = "Series and Series-Series Combined - Manga.json";
        var library = await scannerHelper.GenerateScannerData(testcase);
        var scanner = scannerHelper.CreateServices();
        await scanner.ScanLibrary(library.Id);
        var postLib = await unitOfWork.LibraryRepository.GetLibraryForIdAsync(library.Id, LibraryIncludes.Series);

        Assert.NotNull(postLib);
        Assert.Single(postLib.Series);
        Assert.Equal(2, postLib.Series.First().Volumes.Count);
    }


    [Fact]
    public async Task ScanLibrary_FlatSeries()
    {
        var (unitOfWork, _, _) = await CreateDatabase();
        var scannerHelper = new ScannerHelper(unitOfWork, _testOutputHelper);

        const string testcase = "Flat Series - Manga.json";
        var library = await scannerHelper.GenerateScannerData(testcase);
        var scanner = scannerHelper.CreateServices();
        await scanner.ScanLibrary(library.Id);
        var postLib = await unitOfWork.LibraryRepository.GetLibraryForIdAsync(library.Id, LibraryIncludes.Series);

        Assert.NotNull(postLib);
        Assert.Single(postLib.Series);
        Assert.Equal(3, postLib.Series.First().Volumes.Count);

        // TODO: Trigger a deletion of ch 10
    }

    /// <summary>
    /// https://github.com/Kareadita/Kavita/issues/3410
    /// </summary>
    [Fact]
    public async Task ScanLibrary_LooseImageChapterFolders_OneSeriesPerSeriesFolder()
    {
        var (unitOfWork, _, _) = await CreateDatabase();
        var scannerHelper = new ScannerHelper(unitOfWork, _testOutputHelper);

        const string testcase = "Loose Image Chapter Folders - Manga.json";
        var library = await scannerHelper.GenerateScannerData(testcase);
        var scanner = scannerHelper.CreateServices();
        await scanner.ScanLibrary(library.Id);
        var postLib = await unitOfWork.LibraryRepository.GetLibraryForIdAsync(library.Id, LibraryIncludes.Series);

        Assert.NotNull(postLib);

        var expected = new[]
        {
            "Soul Eater", "Pokémon Adventures", "Persona 3", "To Your Eternity", "Mob Psycho 100 - Reigen",
            "Attack on Titan", "Kill la Kill", "Another 0", "Yu-Gi-Oh!", "Rurouni Kenshin", "Saint Seiya - Saintia Sho",
            "Undead Unluck", "Spy x Family", "Magi", "D.Gray-Man", "High School of the Dead", "Shaman King", "Devilman",
            "Dragon Ball", "Yaiba", "Hero Organization"
        };

        var actual = postLib.Series.Select(s => s.Name).OrderBy(n => n).ToList();
        Assert.Equal(expected.OrderBy(n => n).ToList(), actual);
    }

    /// <summary>
    /// End-to-end regression for the rename-then-full-scan bug: a UI/K+ rename (Name and
    /// NormalizedName move off the folder name, OriginalName stays) must survive a subsequent full
    /// library scan with the same Id and its data intact - not get deleted and re-created.
    /// </summary>
    [Fact]
    public async Task ScanLibrary_RenamedSeries_SurvivesFullRescan()
    {
        var (unitOfWork, context, _) = await CreateDatabase();
        var scannerHelper = new ScannerHelper(unitOfWork, _testOutputHelper);

        const string testcase = "Flat Series - Manga.json";
        var library = await scannerHelper.GenerateScannerData(testcase);
        var scanner = scannerHelper.CreateServices();
        await scanner.ScanLibrary(library.Id);

        var postLib = await unitOfWork.LibraryRepository.GetLibraryForIdAsync(library.Id, LibraryIncludes.Series);
        Assert.NotNull(postLib);
        Assert.Single(postLib.Series);

        var series = postLib.Series.First();
        var originalId = series.Id;
        var originalName = series.OriginalName;
        var originalVolumeCount = series.Volumes.Count;

        // Simulate a UI/K+ rename: Name and NormalizedName move off the folder name; OriginalName stays.
        var renamed = await unitOfWork.SeriesRepository.GetSeriesByIdAsync(originalId);
        renamed!.Name = "Completely Different Name";
        renamed.NormalizedName = "Completely Different Name".ToNormalized();
        unitOfWork.SeriesRepository.Update(renamed);
        await unitOfWork.CommitAsync();

        // Force a full rescan
        await SetAllSeriesLastScannedInThePast(context, postLib);
        await scanner.ScanLibrary(library.Id);

        var postLib2 = await unitOfWork.LibraryRepository.GetLibraryForIdAsync(library.Id, LibraryIncludes.Series);
        Assert.NotNull(postLib2);
        Assert.Single(postLib2.Series);

        var survivor = postLib2.Series.First();
        Assert.Equal(originalId, survivor.Id);
        Assert.Equal("Completely Different Name", survivor.Name);
        Assert.Equal(originalName, survivor.OriginalName);
        Assert.Equal(originalVolumeCount, survivor.Volumes.Count);
    }

    /// <summary>
    /// Legacy series predating OriginalName being populated (null) must be safely renameable once the
    /// backfill (ManualMigrateOriginalNameBackfill: OriginalName &lt;- Name) has run - i.e. a rename +
    /// full rescan keeps the same series rather than deleting and re-creating it.
    /// </summary>
    [Fact]
    public async Task ScanLibrary_LegacyNullOriginalName_AfterBackfill_SurvivesRename()
    {
        var (unitOfWork, context, _) = await CreateDatabase();
        var scannerHelper = new ScannerHelper(unitOfWork, _testOutputHelper);

        const string testcase = "Flat Series - Manga.json";
        var library = await scannerHelper.GenerateScannerData(testcase);
        var scanner = scannerHelper.CreateServices();
        await scanner.ScanLibrary(library.Id);

        var postLib = await unitOfWork.LibraryRepository.GetLibraryForIdAsync(library.Id, LibraryIncludes.Series);
        Assert.NotNull(postLib);
        Assert.Single(postLib.Series);
        var originalId = postLib.Series.First().Id;

        // Simulate a legacy row predating both OriginalName and NormalizedOriginalName being populated
        var legacy = await unitOfWork.SeriesRepository.GetSeriesByIdAsync(originalId);
        legacy!.OriginalName = null!;
        legacy.NormalizedOriginalName = string.Empty;
        unitOfWork.SeriesRepository.Update(legacy);
        await unitOfWork.CommitAsync();

        // Apply the backfills' effect (OriginalName <- Name, then NormalizedOriginalName <- normalized)
        // while Name is still the on-disk name
        var toBackfill = await unitOfWork.SeriesRepository.GetSeriesByIdAsync(originalId);
        Assert.True(string.IsNullOrEmpty(toBackfill!.OriginalName));
        Assert.True(string.IsNullOrEmpty(toBackfill.NormalizedOriginalName));

        toBackfill.OriginalName = toBackfill.Name;
        toBackfill.NormalizedOriginalName = toBackfill.OriginalName.ToNormalized();
        unitOfWork.SeriesRepository.Update(toBackfill);
        await unitOfWork.CommitAsync();

        // Now rename and force a full rescan
        var renamed = await unitOfWork.SeriesRepository.GetSeriesByIdAsync(originalId);
        renamed!.Name = "Completely Different Name";
        renamed.NormalizedName = "Completely Different Name".ToNormalized();
        unitOfWork.SeriesRepository.Update(renamed);
        await unitOfWork.CommitAsync();

        await SetAllSeriesLastScannedInThePast(context, postLib);
        await scanner.ScanLibrary(library.Id);

        var postLib2 = await unitOfWork.LibraryRepository.GetLibraryForIdAsync(library.Id, LibraryIncludes.Series);
        Assert.NotNull(postLib2);
        Assert.Single(postLib2.Series);
        Assert.Equal(originalId, postLib2.Series.First().Id);
        Assert.Equal("Completely Different Name", postLib2.Series.First().Name);
    }

    [Fact]
    public async Task ScanLibrary_FlatSeriesWithSpecialFolder()
    {
        var (unitOfWork, _, _) = await CreateDatabase();
        var scannerHelper = new ScannerHelper(unitOfWork, _testOutputHelper);

        const string testcase = "Flat Series with Specials Folder Alt Naming - Manga.json";
        var library = await scannerHelper.GenerateScannerData(testcase);
        var scanner = scannerHelper.CreateServices();
        await scanner.ScanLibrary(library.Id);
        var postLib = await unitOfWork.LibraryRepository.GetLibraryForIdAsync(library.Id, LibraryIncludes.Series);

        Assert.NotNull(postLib);
        Assert.Single(postLib.Series);
        Assert.Equal(4, postLib.Series.First().Volumes.Count);
        Assert.NotNull(postLib.Series.First().Volumes.FirstOrDefault(v => v.Chapters.FirstOrDefault(c => c.IsSpecial) != null));
    }

    [Fact]
    public async Task ScanLibrary_FlatSeriesWithSpecialFolder_AlternativeNaming()
    {
        var (unitOfWork, _, _) = await CreateDatabase();
        var scannerHelper = new ScannerHelper(unitOfWork, _testOutputHelper);

        const string testcase = "Flat Series with Specials Folder Alt Naming - Manga.json";
        var library = await scannerHelper.GenerateScannerData(testcase);
        var scanner = scannerHelper.CreateServices();
        await scanner.ScanLibrary(library.Id);
        var postLib = await unitOfWork.LibraryRepository.GetLibraryForIdAsync(library.Id, LibraryIncludes.Series);

        Assert.NotNull(postLib);
        Assert.Single(postLib.Series);
        Assert.Equal(4, postLib.Series.First().Volumes.Count);
        Assert.NotNull(postLib.Series.First().Volumes.FirstOrDefault(v => v.Chapters.FirstOrDefault(c => c.IsSpecial) != null));
    }

    [Fact]
    public async Task ScanLibrary_FlatSeriesWithSpecial()
    {
        var (unitOfWork, _, _) = await CreateDatabase();
        var scannerHelper = new ScannerHelper(unitOfWork, _testOutputHelper);

        const string testcase = "Flat Special - Manga.json";

        var library = await scannerHelper.GenerateScannerData(testcase);
        var scanner = scannerHelper.CreateServices();
        await scanner.ScanLibrary(library.Id);
        var postLib = await unitOfWork.LibraryRepository.GetLibraryForIdAsync(library.Id, LibraryIncludes.Series);

        Assert.NotNull(postLib);
        Assert.Single(postLib.Series);
        Assert.Equal(3, postLib.Series.First().Volumes.Count);
        Assert.NotNull(postLib.Series.First().Volumes.FirstOrDefault(v => v.Chapters.FirstOrDefault(c => c.IsSpecial) != null));
    }

    [Fact]
    public async Task ScanLibrary_SeriesWithUnbalancedParenthesis()
    {
        var (unitOfWork, _, _) = await CreateDatabase();
        var scannerHelper = new ScannerHelper(unitOfWork, _testOutputHelper);

        const string testcase = "Scan Library Parses as ( - Manga.json";

        var library = await scannerHelper.GenerateScannerData(testcase);
        var scanner = scannerHelper.CreateServices();
        await scanner.ScanLibrary(library.Id);
        var postLib = await unitOfWork.LibraryRepository.GetLibraryForIdAsync(library.Id, LibraryIncludes.Series);

        Assert.NotNull(postLib);
        Assert.Single(postLib.Series);

        var series = postLib.Series.First();

        Assert.Equal("Mika-nee no Tanryoku Shidou - Mika s Guide to Self-Confidence (THE IDOLM@STE", series.Name);
    }

    /// <summary>
    /// This is testing that if the first file is named A and has a localized name of B if all other files are named B, it should still group and name the series A
    /// </summary>
    [Fact]
    public async Task ScanLibrary_LocalizedSeries()
    {
        var (unitOfWork, _, _) = await CreateDatabase();
        var scannerHelper = new ScannerHelper(unitOfWork, _testOutputHelper);

        const string testcase = "Series with Localized - Manga.json";

        // Get the first file and generate a ComicInfo
        var infos = new Dictionary<string, ComicInfo>();
        infos.Add("My Dress-Up Darling v01.cbz", new ComicInfo()
        {
            Series = "My Dress-Up Darling",
            LocalizedSeries = "Sono Bisque Doll wa Koi wo Suru"
        });

        var library = await scannerHelper.GenerateScannerData(testcase, infos);


        var scanner = scannerHelper.CreateServices();
        await scanner.ScanLibrary(library.Id);
        var postLib = await unitOfWork.LibraryRepository.GetLibraryForIdAsync(library.Id, LibraryIncludes.Series);

        Assert.NotNull(postLib);
        Assert.Single(postLib.Series);
        Assert.Equal(3, postLib.Series.First().Volumes.Count);
    }

    [Fact]
    public async Task ScanLibrary_FirstChapterHasComicVineIssueLink_KeepsTheSeriesId()
    {
        var (unitOfWork, _, _) = await CreateDatabase();
        var scannerHelper = new ScannerHelper(unitOfWork, _testOutputHelper);
        var infos = new Dictionary<string, ComicInfo>
        {
            ["Chew v01.cbz"] = new() { Series = "Chew", Web = "https://comicvine.gamespot.com/chew-1-taster-s-choice-part-1-of-5/4000-159233/" },
            ["Chew v02.cbz"] = new() { Series = "Chew", Web = "https://comicvine.gamespot.com/chew/4050-18166/" },
        };
        var library = await scannerHelper.GenerateScannerData(nameof(ScanLibrary_FirstChapterHasComicVineIssueLink_KeepsTheSeriesId) + " - Manga",
            ["Chew/Chew v01.cbz", "Chew/Chew v02.cbz"], infos);
        library.InheritWebLinksFromFirstChapter = true;
        await unitOfWork.CommitAsync();

        await scannerHelper.CreateServices().ScanLibrary(library.Id);

        var series = Assert.Single((await unitOfWork.LibraryRepository.GetLibraryForIdAsync(library.Id, LibraryIncludes.Series))!.Series);
        Assert.Equal("18166", series.ComicVineId);
    }

    [Fact]
    public async Task ScanLibrary_LocalizedSeries2()
    {
        var (unitOfWork, _, _) = await CreateDatabase();
        var scannerHelper = new ScannerHelper(unitOfWork, _testOutputHelper);

        const string testcase = "Series with Localized 2 - Manga.json";

        // Get the first file and generate a ComicInfo
        var infos = new Dictionary<string, ComicInfo>();
        infos.Add("Immoral Guild v01.cbz", new ComicInfo()
        {
            Series = "Immoral Guild",
            LocalizedSeries = "Futoku no Guild" // Filename has a capital N and localizedSeries has lowercase
        });

        var library = await scannerHelper.GenerateScannerData(testcase, infos);


        var scanner = scannerHelper.CreateServices();
        await scanner.ScanLibrary(library.Id);
        var postLib = await unitOfWork.LibraryRepository.GetLibraryForIdAsync(library.Id, LibraryIncludes.Series);

        Assert.NotNull(postLib);
        Assert.Single(postLib.Series);
        var s = postLib.Series.First();
        Assert.Equal("Immoral Guild", s.Name);
        Assert.Equal("Futoku no Guild", s.LocalizedName);
        Assert.Equal(3, s.Volumes.Count);
    }


    /// <summary>
    /// Special Keywords shouldn't be removed from the series name and thus these 2 should group
    /// </summary>
    [Fact]
    public async Task ScanLibrary_ExtraShouldNotAffect()
    {
        var (unitOfWork, _, _) = await CreateDatabase();
        var scannerHelper = new ScannerHelper(unitOfWork, _testOutputHelper);

        const string testcase = "Series with Extra - Manga.json";

        // Get the first file and generate a ComicInfo
        var infos = new Dictionary<string, ComicInfo>();
        infos.Add("Vol.01.cbz", new ComicInfo()
        {
            Series = "The Novel's Extra",
        });

        var library = await scannerHelper.GenerateScannerData(testcase, infos);


        var scanner = scannerHelper.CreateServices();
        await scanner.ScanLibrary(library.Id);
        var postLib = await unitOfWork.LibraryRepository.GetLibraryForIdAsync(library.Id, LibraryIncludes.Series);

        Assert.NotNull(postLib);
        Assert.Single(postLib.Series);
        var s = postLib.Series.First();
        Assert.Equal("The Novel's Extra", s.Name);
        Assert.Equal(2, s.Volumes.Count);
    }


    /// <summary>
    /// Files under a folder with a SP marker should group into one issue
    /// </summary>
    /// <remarks>https://github.com/Kareadita/Kavita/issues/3299</remarks>
    [Fact]
    public async Task ScanLibrary_ImageSeries_SpecialGrouping()
    {
        var (unitOfWork, _, _) = await CreateDatabase();
        var scannerHelper = new ScannerHelper(unitOfWork, _testOutputHelper);

        const string testcase = "Image Series with SP Folder - Manga.json";

        var library = await scannerHelper.GenerateScannerData(testcase);


        var scanner = scannerHelper.CreateServices();
        await scanner.ScanLibrary(library.Id);
        var postLib = await unitOfWork.LibraryRepository.GetLibraryForIdAsync(library.Id, LibraryIncludes.Series);

        Assert.NotNull(postLib);
        Assert.Single(postLib.Series);
        Assert.Equal(3, postLib.Series.First().Volumes.Count);
    }

    /// <summary>
    /// This test is currently disabled because the Image parser is unable to support multiple files mapping into one single Special.
    /// https://github.com/Kareadita/Kavita/issues/3299
    /// </summary>
    public async Task ScanLibrary_ImageSeries_SpecialGrouping_NonEnglish()
    {
        var (unitOfWork, _, _) = await CreateDatabase();
        var scannerHelper = new ScannerHelper(unitOfWork, _testOutputHelper);

        const string testcase = "Image Series with SP Folder (Non English) - Image.json";

        var library = await scannerHelper.GenerateScannerData(testcase);


        var scanner = scannerHelper.CreateServices();
        await scanner.ScanLibrary(library.Id);
        var postLib = await unitOfWork.LibraryRepository.GetLibraryForIdAsync(library.Id, LibraryIncludes.Series);

        Assert.NotNull(postLib);
        Assert.Single(postLib.Series);
        var series = postLib.Series.First();
        Assert.Equal(3, series.Volumes.Count);
        var specialVolume = series.Volumes.FirstOrDefault(v => v.Name == Parser.SpecialVolume);
        Assert.NotNull(specialVolume);
        Assert.Single(specialVolume.Chapters);
        Assert.True(specialVolume.Chapters.First().IsSpecial);
        //Assert.Equal("葬送のフリーレン 公式ファンブック SP01", specialVolume.Chapters.First().Title);
    }


    [Fact]
    public async Task ScanLibrary_PublishersInheritFromChapters()
    {
        var (unitOfWork, _, _) = await CreateDatabase();
        var scannerHelper = new ScannerHelper(unitOfWork, _testOutputHelper);

        const string testcase = "Flat Special - Manga.json";

        var infos = new Dictionary<string, ComicInfo>();
        infos.Add("Uzaki-chan Wants to Hang Out! v01 (2019) (Digital) (danke-Empire).cbz", new ComicInfo()
        {
            Publisher = "Correct Publisher"
        });
        infos.Add("Uzaki-chan Wants to Hang Out! - 2022 New Years Special SP01.cbz", new ComicInfo()
        {
            Publisher = "Special Publisher"
        });
        infos.Add("Uzaki-chan Wants to Hang Out! - Ch. 103 - Kouhai and Control.cbz", new ComicInfo()
        {
            Publisher = "Chapter Publisher"
        });

        var library = await scannerHelper.GenerateScannerData(testcase, infos);


        var scanner = scannerHelper.CreateServices();
        await scanner.ScanLibrary(library.Id);
        var postLib = await unitOfWork.LibraryRepository.GetLibraryForIdAsync(library.Id, LibraryIncludes.Series);

        Assert.NotNull(postLib);
        Assert.Single(postLib.Series);
        var publishers = postLib.Series.First().Metadata.People
            .Where(p => p.Role == PersonRole.Publisher);
        Assert.Equal(3, publishers.Count());
    }


    /// <summary>
    /// Tests that pdf parser handles the loose chapters correctly
    /// https://github.com/Kareadita/Kavita/issues/3148
    /// </summary>
    [Fact]
    public async Task ScanLibrary_LooseChapters_Pdf()
    {
        var (unitOfWork, _, _) = await CreateDatabase();
        var scannerHelper = new ScannerHelper(unitOfWork, _testOutputHelper);

        const string testcase = "PDF Comic Chapters - Comic.json";

        var library = await scannerHelper.GenerateScannerData(testcase);


        var scanner = scannerHelper.CreateServices();
        await scanner.ScanLibrary(library.Id);
        var postLib = await unitOfWork.LibraryRepository.GetLibraryForIdAsync(library.Id, LibraryIncludes.Series);

        Assert.NotNull(postLib);
        Assert.Single(postLib.Series);
        var series = postLib.Series.First();
        Assert.Single(series.Volumes);
        Assert.Equal(4, series.Volumes.First().Chapters.Count);
    }

    [Fact]
    public async Task ScanLibrary_LooseChapters_Pdf_LN()
    {
        var (unitOfWork, _, _) = await CreateDatabase();
        var scannerHelper = new ScannerHelper(unitOfWork, _testOutputHelper);

        const string testcase = "PDF Comic Chapters - LightNovel.json";

        var library = await scannerHelper.GenerateScannerData(testcase);


        var scanner = scannerHelper.CreateServices();
        await scanner.ScanLibrary(library.Id);
        var postLib = await unitOfWork.LibraryRepository.GetLibraryForIdAsync(library.Id, LibraryIncludes.Series);

        Assert.NotNull(postLib);
        Assert.Single(postLib.Series);
        var series = postLib.Series.First();
        Assert.Single(series.Volumes);
        Assert.Equal(4, series.Volumes.First().Chapters.Count);
    }

    /// <summary>
    /// This is the same as doing ScanFolder as the case where it can find the series is just ScanSeries
    /// </summary>
    [Fact]
    public async Task ScanSeries_NewChapterInNestedFolder()
    {
        var (unitOfWork, _, _) = await CreateDatabase();
        var scannerHelper = new ScannerHelper(unitOfWork, _testOutputHelper);

        const string testcase = "Series with Localized - Manga.json";

        // Get the first file and generate a ComicInfo
        var infos = new Dictionary<string, ComicInfo>();
        infos.Add("My Dress-Up Darling v01.cbz", new ComicInfo()
        {
            Series = "My Dress-Up Darling",
            LocalizedSeries = "Sono Bisque Doll wa Koi wo Suru"
        });

        var library = await scannerHelper.GenerateScannerData(testcase, infos);


        var scanner = scannerHelper.CreateServices();
        await scanner.ScanLibrary(library.Id);
        var postLib = await unitOfWork.LibraryRepository.GetLibraryForIdAsync(library.Id, LibraryIncludes.Series);

        Assert.NotNull(postLib);
        Assert.Single(postLib.Series);

        var series = postLib.Series.First();
        Assert.Equal(3, series.Volumes.Count);

        // Bootstrap a new file in the nested "Sono Bisque Doll wa Koi wo Suru" directory and perform a series scan
        var testDirectory = library.Folders.First().Path;
        await scannerHelper.Scaffold(testDirectory, ["My Dress-Up Darling/Sono Bisque Doll wa Koi wo Suru ch 11.cbz"]);

        // Now that a new file exists in the subdirectory, scan again
        await scanner.ScanSeries(series.Id);
        Assert.Single(postLib.Series);
        Assert.Equal(3, series.Volumes.Count);
        Assert.Equal(2, series.Volumes.First(v => v.MinNumber.Is(Parser.LooseLeafVolumeNumber)).Chapters.Count);
    }

    [Fact]
    public async Task ScanLibrary_LocalizedSeries_MatchesFilename()
    {
        var (unitOfWork, _, _) = await CreateDatabase();
        var scannerHelper = new ScannerHelper(unitOfWork, _testOutputHelper);

        const string testcase = "Localized Name matches Filename - Manga.json";

        // Get the first file and generate a ComicInfo
        var infos = new Dictionary<string, ComicInfo>();
        infos.Add("Futoku no Guild v01.cbz", new ComicInfo()
        {
            Series = "Immoral Guild",
            LocalizedSeries = "Futoku no Guild"
        });

        var library = await scannerHelper.GenerateScannerData(testcase, infos);


        var scanner = scannerHelper.CreateServices();
        await scanner.ScanLibrary(library.Id);
        var postLib = await unitOfWork.LibraryRepository.GetLibraryForIdAsync(library.Id, LibraryIncludes.Series);

        Assert.NotNull(postLib);
        Assert.Single(postLib.Series);
        var s = postLib.Series.First();
        Assert.Equal("Immoral Guild", s.Name);
        Assert.Equal("Futoku no Guild", s.LocalizedName);
        Assert.Single(s.Volumes);
    }

    [Fact]
    public async Task ScanLibrary_LocalizedSeries_MatchesFilename_SameNames()
    {
        var (unitOfWork, _, _) = await CreateDatabase();
        var scannerHelper = new ScannerHelper(unitOfWork, _testOutputHelper);

        const string testcase = "Localized Name matches Filename - Manga.json";

        // Get the first file and generate a ComicInfo
        var infos = new Dictionary<string, ComicInfo>();
        infos.Add("Futoku no Guild v01.cbz", new ComicInfo()
        {
            Series = "Futoku no Guild",
            LocalizedSeries = "Futoku no Guild"
        });

        var library = await scannerHelper.GenerateScannerData(testcase, infos);


        var scanner = scannerHelper.CreateServices();
        await scanner.ScanLibrary(library.Id);
        var postLib = await unitOfWork.LibraryRepository.GetLibraryForIdAsync(library.Id, LibraryIncludes.Series);

        Assert.NotNull(postLib);
        Assert.Single(postLib.Series);
        var s = postLib.Series.First();
        Assert.Equal("Futoku no Guild", s.Name);
        Assert.Equal("Futoku no Guild", s.LocalizedName);
        Assert.Single(s.Volumes);
    }

    [Fact]
    public async Task ScanLibrary_ExcludePattern_Works()
    {
        var (unitOfWork, _, _) = await CreateDatabase();
        var scannerHelper = new ScannerHelper(unitOfWork, _testOutputHelper);

        const string testcase = "Exclude Pattern 1 - Manga.json";

        // Get the first file and generate a ComicInfo
        var infos = new Dictionary<string, ComicInfo>();
        var library = await scannerHelper.GenerateScannerData(testcase, infos);

        library.LibraryExcludePatterns = [new LibraryExcludePattern() {  Pattern = "**/Extra/*"  }];
        unitOfWork.LibraryRepository.Update(library);
        await unitOfWork.CommitAsync();


        var scanner = scannerHelper.CreateServices();
        await scanner.ScanLibrary(library.Id);
        var postLib = await unitOfWork.LibraryRepository.GetLibraryForIdAsync(library.Id, LibraryIncludes.Series);

        Assert.NotNull(postLib);
        Assert.Single(postLib.Series);
        var s = postLib.Series.First();
        Assert.Equal(2, s.Volumes.Count);
    }

    [Fact]
    public async Task ScanLibrary_ExcludePattern_FlippedSlashes_Works()
    {
        var (unitOfWork, _, _) = await CreateDatabase();
        var scannerHelper = new ScannerHelper(unitOfWork, _testOutputHelper);

        const string testcase = "Exclude Pattern 1 - Manga.json";

        // Get the first file and generate a ComicInfo
        var infos = new Dictionary<string, ComicInfo>();
        var library = await scannerHelper.GenerateScannerData(testcase, infos);

        library.LibraryExcludePatterns = [new LibraryExcludePattern() {  Pattern = "**\\Extra\\*"  }];
        unitOfWork.LibraryRepository.Update(library);
        await unitOfWork.CommitAsync();


        var scanner = scannerHelper.CreateServices();
        await scanner.ScanLibrary(library.Id);
        var postLib = await unitOfWork.LibraryRepository.GetLibraryForIdAsync(library.Id, LibraryIncludes.Series);

        Assert.NotNull(postLib);
        Assert.Single(postLib.Series);
        var s = postLib.Series.First();
        Assert.Equal(2, s.Volumes.Count);
    }

    [Fact]
    public async Task ScanLibrary_MultipleRoots_MultipleScans_DataPersists_Forced()
    {
        var (unitOfWork, _, _) = await CreateDatabase();
        var scannerHelper = new ScannerHelper(unitOfWork, _testOutputHelper);

        const string testcase = "Multiple Roots - Manga.json";

        // Get the first file and generate a ComicInfo
        var infos = new Dictionary<string, ComicInfo>();
        var library = await scannerHelper.GenerateScannerData(testcase, infos);

        var testDirectoryPath = library.Folders.First().Path;
        library.Folders =
        [
            new FolderPath() {Path = Path.Join(testDirectoryPath, "Root 1")},
            new FolderPath() {Path = Path.Join(testDirectoryPath, "Root 2")}
        ];

        unitOfWork.LibraryRepository.Update(library);
        await unitOfWork.CommitAsync();


        var scanner = scannerHelper.CreateServices();
        await scanner.ScanLibrary(library.Id);
        var postLib = await unitOfWork.LibraryRepository.GetLibraryForIdAsync(library.Id, LibraryIncludes.Series);

        Assert.NotNull(postLib);
        Assert.Equal(2, postLib.Series.Count);
        var s = postLib.Series.First(s => s.Name == "Plush");
        Assert.Equal(2, s.Volumes.Count);
        var s2 = postLib.Series.First(s => s.Name == "Accel");
        Assert.Single(s2.Volumes);

        // Make a change (copy a file into only 1 root)
        var root1PlushFolder = Path.Join(testDirectoryPath, "Root 1/Antarctic Press/Plush");
        File.Copy(Path.Join(root1PlushFolder, "Plush v02.cbz"), Path.Join(root1PlushFolder, "Plush v03.cbz"));

        // Rescan to ensure nothing changes yet again
        await scanner.ScanLibrary(library.Id, true);

        postLib = await unitOfWork.LibraryRepository.GetLibraryForIdAsync(library.Id, LibraryIncludes.Series);
        Assert.Equal(2, postLib.Series.Count);
        s = postLib.Series.First(s => s.Name == "Plush");
        Assert.Equal(3, s.Volumes.Count);
        s2 = postLib.Series.First(s => s.Name == "Accel");
        Assert.Single(s2.Volumes);
    }

    /// <summary>
    /// Regression bug appeared where multi-root and one root gets a new file, on next scan of library,
    /// the series in the other root are deleted. (This is actually failing because the file in Root 1 isn't being detected)
    /// </summary>
    [Fact]
    public async Task ScanLibrary_MultipleRoots_MultipleScans_DataPersists_NonForced()
    {
        var (unitOfWork, context, _) = await CreateDatabase();
        var scannerHelper = new ScannerHelper(unitOfWork, _testOutputHelper);

        const string testcase = "Multiple Roots - Manga.json";

        // Get the first file and generate a ComicInfo
        var infos = new Dictionary<string, ComicInfo>();
        var library = await scannerHelper.GenerateScannerData(testcase, infos);

        var testDirectoryPath = library.Folders.First().Path;
        library.Folders =
        [
            new FolderPath() {Path = Path.Join(testDirectoryPath, "Root 1")},
            new FolderPath() {Path = Path.Join(testDirectoryPath, "Root 2")}
        ];

        unitOfWork.LibraryRepository.Update(library);
        await unitOfWork.CommitAsync();


        var scanner = scannerHelper.CreateServices();
        await scanner.ScanLibrary(library.Id);
        var postLib = await unitOfWork.LibraryRepository.GetLibraryForIdAsync(library.Id, LibraryIncludes.Series);

        Assert.NotNull(postLib);
        Assert.Equal(2, postLib.Series.Count);
        var s = postLib.Series.First(s => s.Name == "Plush");
        Assert.Equal(2, s.Volumes.Count);
        var s2 = postLib.Series.First(s => s.Name == "Accel");
        Assert.Single(s2.Volumes);

        // Make a change (copy a file into only 1 root)
        var root1PlushFolder = Path.Join(testDirectoryPath, "Root 1/Antarctic Press/Plush");
        File.Copy(Path.Join(root1PlushFolder, "Plush v02.cbz"), Path.Join(root1PlushFolder, "Plush v03.cbz"));

        // Emulate time passage by updating lastFolderScan to be a min in the past
        await SetLastScannedInThePast(context, s);

        // Rescan to ensure nothing changes yet again
        await scanner.ScanLibrary(library.Id, false);

        postLib = await unitOfWork.LibraryRepository.GetLibraryForIdAsync(library.Id, LibraryIncludes.Series);
        Assert.NotNull(postLib);
        Assert.Equal(2, postLib.Series.Count);
        s = postLib.Series.First(series => series.Name == "Plush");
        Assert.Equal(3, s.Volumes.Count);
        s2 = postLib.Series.First(series => series.Name == "Accel");
        Assert.Single(s2.Volumes);
    }

    [Fact]
    public async Task ScanLibrary_AlternatingRemoval_IssueReplication()
    {
        // https://github.com/Kareadita/Kavita/issues/3476#issuecomment-2661635558
        var (unitOfWork, context, _) = await CreateDatabase();
        var scannerHelper = new ScannerHelper(unitOfWork, _testOutputHelper);

        const string testcase = "Alternating Removal - Manga.json";

        // Setup: Generate test library
        var infos = new Dictionary<string, ComicInfo>();
        var library = await scannerHelper.GenerateScannerData(testcase, infos);

        var testDirectoryPath = library.Folders.First().Path;

        library.Folders =
        [
            new FolderPath() { Path = Path.Combine(testDirectoryPath, "Root 1") },
            new FolderPath() { Path = Path.Combine(testDirectoryPath, "Root 2") }
        ];

        unitOfWork.LibraryRepository.Update(library);
        await unitOfWork.CommitAsync();

        var scanner = scannerHelper.CreateServices();

        // First Scan: Everything should be added
        await scanner.ScanLibrary(library.Id);
        var postLib = await unitOfWork.LibraryRepository.GetLibraryForIdAsync(library.Id, LibraryIncludes.Series);

        Assert.NotNull(postLib);
        Assert.Contains(postLib.Series, s => s.Name == "Accel");
        Assert.Contains(postLib.Series, s => s.Name == "Plush");

        // Second Scan: Remove Root 2, expect Accel to be removed
        library.Folders = [new FolderPath() { Path = Path.Combine(testDirectoryPath, "Root 1") }];
        unitOfWork.LibraryRepository.Update(library);
        await unitOfWork.CommitAsync();

        // Emulate time passage by updating lastFolderScan to be a min in the past
        foreach (var s in postLib.Series)
        {
            s.LastFolderScanned = DateTime.Now.Subtract(TimeSpan.FromMinutes(1));
            context.Series.Update(s);
        }
        await context.SaveChangesAsync();

        await scanner.ScanLibrary(library.Id);
        postLib = await unitOfWork.LibraryRepository.GetLibraryForIdAsync(library.Id, LibraryIncludes.Series);

        Assert.DoesNotContain(postLib.Series, s => s.Name == "Accel"); // Ensure Accel is gone
        Assert.Contains(postLib.Series, s => s.Name == "Plush");

        // Third Scan: Re-add Root 2, Accel should come back
        library.Folders =
        [
            new FolderPath() { Path = Path.Combine(testDirectoryPath, "Root 1") },
            new FolderPath() { Path = Path.Combine(testDirectoryPath, "Root 2") }
        ];
        unitOfWork.LibraryRepository.Update(library);
        await unitOfWork.CommitAsync();

        // Emulate time passage by updating lastFolderScan to be a min in the past
        foreach (var s in postLib.Series)
        {
            s.LastFolderScanned = DateTime.Now.Subtract(TimeSpan.FromMinutes(1));
            context.Series.Update(s);
        }
        await context.SaveChangesAsync();

        await scanner.ScanLibrary(library.Id);
        postLib = await unitOfWork.LibraryRepository.GetLibraryForIdAsync(library.Id, LibraryIncludes.Series);

        Assert.NotNull(postLib);
        Assert.Contains(postLib.Series, s => s.Name == "Accel"); // Accel should be back
        Assert.Contains(postLib.Series, s => s.Name == "Plush");

        // Emulate time passage by updating lastFolderScan to be a min in the past
        await SetAllSeriesLastScannedInThePast(context, postLib);

        // Fourth Scan: Run again to check stability (should not remove Accel)
        await scanner.ScanLibrary(library.Id);
        postLib = await unitOfWork.LibraryRepository.GetLibraryForIdAsync(library.Id, LibraryIncludes.Series);

        Assert.NotNull(postLib);
        Assert.Contains(postLib.Series, s => s.Name == "Accel");
        Assert.Contains(postLib.Series, s => s.Name == "Plush");
    }

    [Fact]
    public async Task ScanLibrary_DeleteSeriesInUI_ComeBack()
    {
        var (unitOfWork, _, _) = await CreateDatabase();
        var scannerHelper = new ScannerHelper(unitOfWork, _testOutputHelper);

        const string testcase = "Delete Series In UI - Manga.json";

        // Setup: Generate test library
        var infos = new Dictionary<string, ComicInfo>();
        var library = await scannerHelper.GenerateScannerData(testcase, infos);

        var testDirectoryPath = library.Folders.First().Path;

        library.Folders =
        [
            new FolderPath() { Path = Path.Combine(testDirectoryPath, "Root 1") },
            new FolderPath() { Path = Path.Combine(testDirectoryPath, "Root 2") }
        ];

        unitOfWork.LibraryRepository.Update(library);
        await unitOfWork.CommitAsync();

        var scanner = scannerHelper.CreateServices();

        // First Scan: Everything should be added
        await scanner.ScanLibrary(library.Id);
        var postLib = await unitOfWork.LibraryRepository.GetLibraryForIdAsync(library.Id, LibraryIncludes.Series);

        Assert.NotNull(postLib);
        Assert.Contains(postLib.Series, s => s.Name == "Accel");
        Assert.Contains(postLib.Series, s => s.Name == "Plush");

        // Second Scan: Delete the Series
        library.Series = [];
        await unitOfWork.CommitAsync();

        postLib = await unitOfWork.LibraryRepository.GetLibraryForIdAsync(library.Id, LibraryIncludes.Series);
        Assert.NotNull(postLib);
        Assert.Empty(postLib.Series);

        await scanner.ScanLibrary(library.Id);
        postLib = await unitOfWork.LibraryRepository.GetLibraryForIdAsync(library.Id, LibraryIncludes.Series);

        Assert.NotNull(postLib);
        Assert.Contains(postLib.Series, s => s.Name == "Accel"); // Ensure Accel is gone
        Assert.Contains(postLib.Series, s => s.Name == "Plush");
    }

    [Fact]
    public async Task SubFolders_NoRemovals_ChangesFound()
    {
        var (unitOfWork, context, _) = await CreateDatabase();
        var scannerHelper = new ScannerHelper(unitOfWork, _testOutputHelper);

        const string testcase = "Subfolders always scanning all series changes - Manga.json";
        var infos = new Dictionary<string, ComicInfo>();
        var library = await scannerHelper.GenerateScannerData(testcase, infos);
        var testDirectoryPath = library.Folders.First().Path;

        unitOfWork.LibraryRepository.Update(library);
        await unitOfWork.CommitAsync();

        var scanner = scannerHelper.CreateServices();
        await scanner.ScanLibrary(library.Id);

        var postLib = await unitOfWork.LibraryRepository.GetLibraryForIdAsync(library.Id, LibraryIncludes.Series);
        Assert.NotNull(postLib);
        Assert.Equal(4, postLib.Series.Count);

        var spiceAndWolf = postLib.Series.First(x => x.Name == "Spice and Wolf");
        Assert.Equal(2, spiceAndWolf.Volumes.Count);
        Assert.Equal(3, spiceAndWolf.Volumes.Sum(v => v.Chapters.Count));

        var frieren = postLib.Series.First(x => x.Name == "Frieren - Beyond Journey's End");
        Assert.Single(frieren.Volumes);
        Assert.Equal(2, frieren.Volumes.Sum(v => v.Chapters.Count));

        var executionerAndHerWayOfLife = postLib.Series.First(x => x.Name == "The Executioner and Her Way of Life");
        Assert.Equal(2, executionerAndHerWayOfLife.Volumes.Count);
        Assert.Equal(2, executionerAndHerWayOfLife.Volumes.Sum(v => v.Chapters.Count));

        await SetAllSeriesLastScannedInThePast(context, postLib);

        // Add a new chapter to a volume of the series, and scan. Validate that no chapters were lost, and the new
        // chapter was added
        var executionerCopyDir = Path.Join(Path.Join(testDirectoryPath, "The Executioner and Her Way of Life"),
            "The Executioner and Her Way of Life Vol. 1");
        File.Copy(Path.Join(executionerCopyDir, "The Executioner and Her Way of Life Vol. 1 Ch. 0001.cbz"),
            Path.Join(executionerCopyDir, "The Executioner and Her Way of Life Vol. 1 Ch. 0002.cbz"));

        await scanner.ScanLibrary(library.Id);
        await unitOfWork.CommitAsync();

        postLib = await unitOfWork.LibraryRepository.GetLibraryForIdAsync(library.Id, LibraryIncludes.Series);
        Assert.NotNull(postLib);
        Assert.Equal(4, postLib.Series.Count);

        spiceAndWolf = postLib.Series.First(x => x.Name == "Spice and Wolf");
        Assert.Equal(2, spiceAndWolf.Volumes.Count);
        Assert.Equal(3, spiceAndWolf.Volumes.Sum(v => v.Chapters.Count));

        frieren = postLib.Series.First(x => x.Name == "Frieren - Beyond Journey's End");
        Assert.Single(frieren.Volumes);
        Assert.Equal(2, frieren.Volumes.Sum(v => v.Chapters.Count));

        executionerAndHerWayOfLife = postLib.Series.First(x => x.Name == "The Executioner and Her Way of Life");
        Assert.Equal(2, executionerAndHerWayOfLife.Volumes.Count);
        Assert.Equal(3, executionerAndHerWayOfLife.Volumes.Sum(v => v.Chapters.Count)); // Incremented by 1
    }

    [Fact]
    public async Task RemovalPickedUp_NoOtherChanges()
    {
        var (unitOfWork, _, _) = await CreateDatabase();
        var scannerHelper = new ScannerHelper(unitOfWork, _testOutputHelper);

        const string testcase = "Series removed when no other changes are made - Manga.json";
        var infos = new Dictionary<string, ComicInfo>();
        var library = await scannerHelper.GenerateScannerData(testcase, infos);
        var testDirectoryPath = library.Folders.First().Path;

        unitOfWork.LibraryRepository.Update(library);
        await unitOfWork.CommitAsync();

        var scanner = scannerHelper.CreateServices();
        await scanner.ScanLibrary(library.Id);

        var postLib = await unitOfWork.LibraryRepository.GetLibraryForIdAsync(library.Id, LibraryIncludes.Series);
        Assert.NotNull(postLib);
        Assert.Equal(2, postLib.Series.Count);

        var executionerCopyDir = Path.Join(testDirectoryPath, "The Executioner and Her Way of Life");
        Directory.Delete(executionerCopyDir, true);

        await scanner.ScanLibrary(library.Id);
        await unitOfWork.CommitAsync();

        postLib = await unitOfWork.LibraryRepository.GetLibraryForIdAsync(library.Id, LibraryIncludes.Series);
        Assert.NotNull(postLib);
        Assert.Single(postLib.Series);
        Assert.Single(postLib.Series, s => s.Name == "Spice and Wolf");
        Assert.Equal(2, postLib.Series.First().Volumes.Count);
    }

    [Fact]
    public async Task ScanLibrary_RemovedVolume_NotCountedInSeriesMetadata()
    {
        var (unitOfWork, context, _) = await CreateDatabase();
        var scannerHelper = new ScannerHelper(unitOfWork, _testOutputHelper);

        const string testcase = "Removed Volume Metadata - Manga";
        var infos = new Dictionary<string, ComicInfo>
        {
            ["Spice and Wolf Vol. 1.cbz"] = new() { Volume = "1", Count = 2 },
            ["Spice and Wolf Vol. 2.cbz"] = new() { Volume = "2", Count = 2 },
        };
        var library = await scannerHelper.GenerateScannerData(testcase, [
            "Spice and Wolf/Spice and Wolf Vol. 1.cbz",
            "Spice and Wolf/Spice and Wolf Vol. 2.cbz",
        ], infos);

        var scanner = scannerHelper.CreateServices();
        await scanner.ScanLibrary(library.Id);

        var postLib = await unitOfWork.LibraryRepository.GetLibraryForIdAsync(library.Id, LibraryIncludes.Series);
        Assert.NotNull(postLib);
        var series = postLib.Series.Single();
        Assert.Equal(2, series.Volumes.Count);
        Assert.Equal(2, series.Pages);
        Assert.Equal(2, series.Metadata.MaxCount);
        Assert.Equal(PublicationStatus.Completed, series.Metadata.PublicationStatus);

        // Vol 2 is removed from disk, so the scan deletes it
        await scannerHelper.UpdateTestData(testcase, ["Spice and Wolf/Spice and Wolf Vol. 1.cbz"], infos);
        await SetAllSeriesLastScannedInThePast(context, postLib);

        await scanner.ScanLibrary(library.Id);

        postLib = await unitOfWork.LibraryRepository.GetLibraryForIdAsync(library.Id, LibraryIncludes.Series);
        Assert.NotNull(postLib);
        series = postLib.Series.Single();

        Assert.Single(series.Volumes);
        Assert.Equal(1, series.Pages);
        Assert.Equal(series.Volumes.Sum(v => v.Pages), series.Pages);

        // The deleted volume no longer determines the series' metadata
        Assert.Equal(1, series.Metadata.MaxCount);
        Assert.Equal(PublicationStatus.Ended, series.Metadata.PublicationStatus);

        // And its file went with it
        Assert.Equal(1, context.MangaFile.Count());
    }

    [Fact]
    public async Task ScanLibrary_RemovedChapter_NotCountedInSeriesMetadata()
    {
        var (unitOfWork, context, _) = await CreateDatabase();
        var scannerHelper = new ScannerHelper(unitOfWork, _testOutputHelper);

        const string testcase = "Removed Chapter Metadata - Manga";
        var infos = new Dictionary<string, ComicInfo>
        {
            ["Spice and Wolf Vol. 1 Ch. 0001.cbz"] = new() { Count = 2 },
            ["Spice and Wolf Vol. 1 Ch. 0002.cbz"] = new() { Count = 2 },
        };
        var library = await scannerHelper.GenerateScannerData(testcase, [
            "Spice and Wolf/Spice and Wolf Vol. 1 Ch. 0001.cbz",
            "Spice and Wolf/Spice and Wolf Vol. 1 Ch. 0002.cbz",
        ], infos);

        var scanner = scannerHelper.CreateServices();
        await scanner.ScanLibrary(library.Id);

        var postLib = await unitOfWork.LibraryRepository.GetLibraryForIdAsync(library.Id, LibraryIncludes.Series);
        Assert.NotNull(postLib);
        var series = postLib.Series.Single();
        Assert.Single(series.Volumes);
        Assert.Equal(2, series.Volumes.First().Chapters.Count);
        Assert.Equal(2, series.Metadata.MaxCount);
        Assert.Equal(PublicationStatus.Completed, series.Metadata.PublicationStatus);

        // Chapter 2 is removed from disk
        await scannerHelper.UpdateTestData(testcase, ["Spice and Wolf/Spice and Wolf Vol. 1 Ch. 0001.cbz"], infos);
        await SetAllSeriesLastScannedInThePast(context, postLib);

        await scanner.ScanLibrary(library.Id);

        postLib = await unitOfWork.LibraryRepository.GetLibraryForIdAsync(library.Id, LibraryIncludes.Series);
        Assert.NotNull(postLib);
        series = postLib.Series.Single();

        var volume = Assert.Single(series.Volumes);
        Assert.Equal(series.Volumes.Sum(v => v.Pages), series.Pages);

        // The deleted chapter no longer determines the series' metadata
        Assert.Single(volume.Chapters);
        Assert.Equal(1, series.Metadata.MaxCount);
        Assert.Equal(PublicationStatus.Ended, series.Metadata.PublicationStatus);
    }

    [Fact]
    public async Task SubFoldersNoSubFolders_CorrectPickupAfterAdd()
    {
        // This test case is used in multiple tests and can result in conflict if not separated
        var (unitOfWork, context, _) = await CreateDatabase();
        var scannerHelper = new ScannerHelper(unitOfWork, _testOutputHelper);

        const string testcase = "Subfolders and files at root (2) - Manga.json";
        var infos = new Dictionary<string, ComicInfo>();
        var library = await scannerHelper.GenerateScannerData(testcase, infos);
        var testDirectoryPath = library.Folders.First().Path;

        unitOfWork.LibraryRepository.Update(library);
        await unitOfWork.CommitAsync();

        var scanner = scannerHelper.CreateServices();
        await scanner.ScanLibrary(library.Id);

        var postLib = await unitOfWork.LibraryRepository.GetLibraryForIdAsync(library.Id, LibraryIncludes.Series);
        Assert.NotNull(postLib);
        Assert.Single(postLib.Series);

        var spiceAndWolf = postLib.Series.First(x => x.Name == "Spice and Wolf");
        Assert.Equal(3, spiceAndWolf.Volumes.Count);
        Assert.Equal(4, spiceAndWolf.Volumes.Sum(v => v.Chapters.Count));

        await SetLastScannedInThePast(context, spiceAndWolf);

        // Add volume to Spice and Wolf series directory
        var spiceAndWolfDir = Path.Join(testDirectoryPath, "Spice and Wolf");
        File.Copy(Path.Join(spiceAndWolfDir, "Spice and Wolf Vol. 1.cbz"),
            Path.Join(spiceAndWolfDir, "Spice and Wolf Vol. 4.cbz"));

        await scanner.ScanLibrary(library.Id);

        postLib = await unitOfWork.LibraryRepository.GetLibraryForIdAsync(library.Id, LibraryIncludes.Series);
        Assert.NotNull(postLib);
        Assert.Single(postLib.Series);

        spiceAndWolf = postLib.Series.First(x => x.Name == "Spice and Wolf");
        Assert.Equal(4, spiceAndWolf.Volumes.Count);
        Assert.Equal(5, spiceAndWolf.Volumes.Sum(v => v.Chapters.Count));

        await SetLastScannedInThePast(context, spiceAndWolf);

        // Add file in subfolder
        spiceAndWolfDir = Path.Join(spiceAndWolfDir, "Spice and Wolf Vol. 3");
        File.Copy(Path.Join(spiceAndWolfDir, "Spice and Wolf Vol. 3 Ch. 0012.cbz"),
            Path.Join(spiceAndWolfDir, "Spice and Wolf Vol. 3 Ch. 0013.cbz"));

        await scanner.ScanLibrary(library.Id);

        postLib = await unitOfWork.LibraryRepository.GetLibraryForIdAsync(library.Id, LibraryIncludes.Series);
        Assert.NotNull(postLib);
        Assert.Single(postLib.Series);

        spiceAndWolf = postLib.Series.First(x => x.Name == "Spice and Wolf");
        Assert.Equal(4, spiceAndWolf.Volumes.Count);
        Assert.Equal(6, spiceAndWolf.Volumes.Sum(v => v.Chapters.Count));

    }

    /// <summary>
    /// When a series has all its files inside one volume subfolder, LowestFolderPath points at that subfolder.
    /// Adding a sibling volume folder leaves the first one untouched on disk, so it is skipped and only contributes
    /// stub ParserInfos. The scan must not treat that as "these files are gone".
    /// </summary>
    [Fact]
    public async Task NestedVolumeFolders_AddSiblingVolume_DoesNotDeleteUnchangedVolume()
    {
        var (unitOfWork, _, _) = await CreateDatabase();
        var scannerHelper = new ScannerHelper(unitOfWork, _testOutputHelper);

        const string testcase = "Nested Volume Folders - Manga.json";
        var library = await scannerHelper.GenerateScannerData(testcase, new Dictionary<string, ComicInfo>());
        var testDirectoryPath = library.Folders.First().Path;

        unitOfWork.LibraryRepository.Update(library);
        await unitOfWork.CommitAsync();

        var scanner = scannerHelper.CreateServices();
        await scanner.ScanLibrary(library.Id);

        var postLib = await unitOfWork.LibraryRepository.GetLibraryForIdAsync(library.Id, LibraryIncludes.Series);
        Assert.NotNull(postLib);
        var spiceAndWolf = postLib.Series.First(x => x.Name == "Spice and Wolf");

        var seriesDir = Path.Join(testDirectoryPath, "Spice and Wolf");
        var volumeOneDir = Path.Join(seriesDir, "Spice and Wolf Vol. 1");

        Assert.Single(spiceAndWolf.Volumes);
        Assert.Equal(2, spiceAndWolf.Volumes.Sum(v => v.Chapters.Count));
        Assert.Equal(Parser.NormalizePath(volumeOneDir), Parser.NormalizePath(spiceAndWolf.LowestFolderPath!));

        // Add a new volume folder alongside the existing one. Vol. 1's own write time is untouched,
        // so the scanner skips it and sends no real ParserInfos for those two chapters
        await scannerHelper.Scaffold(testDirectoryPath,
            ["Spice and Wolf/Spice and Wolf Vol. 2/Spice and Wolf Vol. 2 Ch. 0003.cbz"]);

        await scanner.ScanLibrary(library.Id);
        await unitOfWork.CommitAsync();

        postLib = await unitOfWork.LibraryRepository.GetLibraryForIdAsync(library.Id, LibraryIncludes.Series);
        Assert.NotNull(postLib);
        spiceAndWolf = postLib.Series.First(x => x.Name == "Spice and Wolf");

        Assert.Equal(2, spiceAndWolf.Volumes.Count);
        Assert.Equal(3, spiceAndWolf.Volumes.Sum(v => v.Chapters.Count));

        var volumeOne = spiceAndWolf.Volumes.First(v => v.Name == "1");
        Assert.Equal(2, volumeOne.Chapters.Count);
        Assert.Equal(2, volumeOne.Chapters.Sum(c => c.Files.Count));

        var files = await unitOfWork.SeriesRepository.GetFilesForSeriesAsync(spiceAndWolf.Id);
        Assert.Equal(3, files.Count);
        Assert.Equal(2, files.Count(f => f.FilePath.Contains("Spice and Wolf Vol. 1")));
    }

    /// <summary>
    /// Same skipped-folder setup, but the new file belongs to the volume that already exists. The volume itself
    /// survives, which isolates the chapter and file level reconcile from the volume level one.
    /// </summary>
    [Fact]
    public async Task SplitVolumeFolders_AddFileInNewFolder_DoesNotDeleteUnchangedChapter()
    {
        var (unitOfWork, _, _) = await CreateDatabase();
        var scannerHelper = new ScannerHelper(unitOfWork, _testOutputHelper);

        const string testcase = "Split Volume Folders - Manga.json";
        var library = await scannerHelper.GenerateScannerData(testcase, new Dictionary<string, ComicInfo>());
        var testDirectoryPath = library.Folders.First().Path;

        unitOfWork.LibraryRepository.Update(library);
        await unitOfWork.CommitAsync();

        var scanner = scannerHelper.CreateServices();
        await scanner.ScanLibrary(library.Id);

        var postLib = await unitOfWork.LibraryRepository.GetLibraryForIdAsync(library.Id, LibraryIncludes.Series);
        Assert.NotNull(postLib);
        var spiceAndWolf = postLib.Series.First(x => x.Name == "Spice and Wolf");

        Assert.Single(spiceAndWolf.Volumes);
        Assert.Single(spiceAndWolf.Volumes.First().Chapters);
        Assert.Equal(Parser.NormalizePath(Path.Join(testDirectoryPath, "Spice and Wolf", "Scans A")),
            Parser.NormalizePath(spiceAndWolf.LowestFolderPath!));

        // Scans A is left alone on disk, so it is skipped. The new file parses to Volume 1, so Volume 1 stays
        // mapped and only its existing chapter is missing from the scan
        await scannerHelper.Scaffold(testDirectoryPath,
            ["Spice and Wolf/Scans B/Spice and Wolf Vol. 1 Ch. 0002.cbz"]);

        await scanner.ScanLibrary(library.Id);
        await unitOfWork.CommitAsync();

        postLib = await unitOfWork.LibraryRepository.GetLibraryForIdAsync(library.Id, LibraryIncludes.Series);
        Assert.NotNull(postLib);
        spiceAndWolf = postLib.Series.First(x => x.Name == "Spice and Wolf");

        Assert.Single(spiceAndWolf.Volumes);
        Assert.Equal(2, spiceAndWolf.Volumes.First().Chapters.Count);

        var files = await unitOfWork.SeriesRepository.GetFilesForSeriesAsync(spiceAndWolf.Id);
        Assert.Equal(2, files.Count);
        Assert.Contains(files, f => f.FilePath.Contains("Scans A"));
        Assert.Contains(files, f => f.FilePath.Contains("Scans B"));
    }

    [Fact]
    public async Task NestedVolumeFolders_ChapterNumberCollision_DoesNotReuseSkippedChapter()
    {
        var (unitOfWork, _, _) = await CreateDatabase();
        var scannerHelper = new ScannerHelper(unitOfWork, _testOutputHelper);

        const string testcase = "Nested Volume Folders - Manga.json";
        var library = await scannerHelper.GenerateScannerData(testcase, new Dictionary<string, ComicInfo>());
        var testDirectoryPath = library.Folders.First().Path;

        var scanner = scannerHelper.CreateServices();
        await scanner.ScanLibrary(library.Id);

        var postLib = await unitOfWork.LibraryRepository.GetLibraryForIdAsync(library.Id, LibraryIncludes.Series);
        Assert.NotNull(postLib);
        var spiceAndWolf = postLib.Series.First(x => x.Name == "Spice and Wolf");

        var volumeOneChapterIds = spiceAndWolf.Volumes.Single().Chapters.Select(c => c.Id).ToHashSet();
        Assert.Equal(2, volumeOneChapterIds.Count);

        // Vol. 1's folder is never touched, so the scan skips it. The new file re-uses chapter number 1
        await scannerHelper.Scaffold(testDirectoryPath,
            ["Spice and Wolf/Spice and Wolf Vol. 2/Spice and Wolf Vol. 2 Ch. 0001.cbz"]);

        await scanner.ScanLibrary(library.Id);
        await unitOfWork.CommitAsync();

        postLib = await unitOfWork.LibraryRepository.GetLibraryForIdAsync(library.Id, LibraryIncludes.Series);
        Assert.NotNull(postLib);
        spiceAndWolf = postLib.Series.First(x => x.Name == "Spice and Wolf");

        Assert.Equal(2, spiceAndWolf.Volumes.Count);

        // The skipped chapter stays where it is, with only its own file
        var volumeOne = spiceAndWolf.Volumes.First(v => v.Name == "1");
        Assert.Equal(volumeOneChapterIds, volumeOne.Chapters.Select(c => c.Id).ToHashSet());
        Assert.Equal(2, volumeOne.Chapters.Sum(c => c.Files.Count));

        var volumeTwo = spiceAndWolf.Volumes.First(v => v.Name == "2");
        var newChapter = Assert.Single(volumeTwo.Chapters);
        Assert.Single(newChapter.Files);
        Assert.Contains("Spice and Wolf Vol. 2", newChapter.Files.First().FilePath);

        var files = await unitOfWork.SeriesRepository.GetFilesForSeriesAsync(spiceAndWolf.Id);
        Assert.Equal(3, files.Count);
    }

    /// <summary>
    /// https://github.com/Kareadita/Kavita/issues/5135
    /// </summary>
    [Fact]
    public async Task ScanLibrary_LooseChaptersReparsedIntoExistingVolumes_NonForcedScanKeepsFiles()
    {
        var (unitOfWork, context, _) = await CreateDatabase();
        var scannerHelper = new ScannerHelper(unitOfWork, _testOutputHelper);
        var (library, tomeFiles) = await SeedLooseChaptersFromV0914(scannerHelper, context);
        var scanner = scannerHelper.CreateServices();

        // Normal scan, no changes (File change older than scan time)
        await scanner.ScanLibrary(library.Id);
        context.ChangeTracker.Clear();

        var files = await GetSeriesXFiles(context);
        Assert.Equal(6, files.Count);

        // Update tome file content
        foreach (var tome in tomeFiles)
        {
            File.SetLastWriteTime(tome, DateTime.Now);
        }

        await scanner.ScanLibrary(library.Id);
        context.ChangeTracker.Clear();

        files = await GetSeriesXFiles(context);
        Assert.Equal(6, files.Count);
        AssertTomeFilesInVolumes(files, tomeFiles);

        // Force scan brings them back
        await scanner.ScanLibrary(library.Id, forceUpdate: true);
        context.ChangeTracker.Clear();

        files = await GetSeriesXFiles(context);
        Assert.Equal(6, files.Count);
        AssertTomeFilesInVolumes(files, tomeFiles);
    }

    [Fact]
    public async Task ScanLibrary_LooseChaptersReparsedIntoExistingVolumes_ForcedScanKeepsFiles()
    {
        var (unitOfWork, context, _) = await CreateDatabase();
        var scannerHelper = new ScannerHelper(unitOfWork, _testOutputHelper);
        var (library, tomeFiles) = await SeedLooseChaptersFromV0914(scannerHelper, context);
        var scanner = scannerHelper.CreateServices();

        await scanner.ScanLibrary(library.Id, forceUpdate: true);
        context.ChangeTracker.Clear();

        var files = await GetSeriesXFiles(context);
        Assert.Equal(6, files.Count);
        AssertTomeFilesInVolumes(files, tomeFiles);
    }

    private static async Task<(Library Library, List<string> TomeFiles)> SeedLooseChaptersFromV0914(
        ScannerHelper scannerHelper, DataContext context)
    {
        const string testcase = "Loose Chapters Reparsed Into Existing Volumes - Manga.json";
        var library = await scannerHelper.GenerateScannerData(testcase);

        var root = library.Folders.First().Path;
        var volumeFolder = Path.Join(root, "Series X");
        var tomeFolder = Path.Join(root, "Series X Complete (01-03) [Group] CBR FR");
        var tomeFiles = Enumerable.Range(1, 3)
            .Select(n => Path.Join(tomeFolder, $"Series X [Group] - Tome #0{n} - [V3].cbr"))
            .ToList();

        var series = new SeriesBuilder("Series X")
            .WithFormat(MangaFormat.Archive)
            .WithLibraryId(library.Id)
            .Build();
        series.FolderPath = volumeFolder;
        series.UpdateLastFolderScanned(DateTime.Now);

        for (var n = 1; n <= 3; n++)
        {
            series.Volumes.Add(new VolumeBuilder($"{n}")
                .WithChapter(new ChapterBuilder(Parser.DefaultChapter)
                    .WithFile(LegacyFile(Path.Join(volumeFolder, $"Series X Vol {n}.cbz")))
                    .Build())
                .Build());
        }

        var looseVolume = new VolumeBuilder(Parser.LooseLeafVolume).Build();
        for (var n = 1; n <= 3; n++)
        {
            looseVolume.Chapters.Add(new ChapterBuilder($"{n}")
                .WithFile(LegacyFile(tomeFiles[n - 1]))
                .Build());
        }
        series.Volumes.Add(looseVolume);

        context.Series.Add(series);
        await context.SaveChangesAsync();
        context.ChangeTracker.Clear();

        return (library, tomeFiles);

        // Before v0.9.2 files had no stored write time
        static MangaFile LegacyFile(string path)
        {
            var file = new MangaFileBuilder(path, MangaFormat.Archive)
                .WithExtension(Path.GetExtension(path))
                .WithBytes(new FileInfo(path).Length)
                .Build();

            file.FileLastWriteTimeUtc = null;

            return file;
        }
    }

    private static Task<List<MangaFile>> GetSeriesXFiles(DataContext context) => context.MangaFile
        .Include(f => f.Chapter).ThenInclude(c => c.Volume)
        .Where(f => f.Chapter.Volume.Series.Name == "Series X")
        .AsNoTracking()
        .ToListAsync();

    private static void AssertTomeFilesInVolumes(List<MangaFile> files, List<string> tomeFiles)
    {
        Assert.DoesNotContain(files, f => f.Chapter.Volume.LookupName == Parser.LooseLeafVolume);
        for (var n = 1; n <= 3; n++)
        {
            var tomePath = Parser.NormalizePath(tomeFiles[n - 1]);
            var tome = files.Single(f => Parser.NormalizePath(f.FilePath) == tomePath);
            Assert.Equal($"{n}", tome.Chapter.Volume.LookupName);
        }
    }

    /// <summary>
    /// Ensure when Kavita scans, the sort order of chapters is correct
    /// </summary>
    [Fact]
    public async Task ScanLibrary_SortOrderWorks()
    {
        var (unitOfWork, _, _) = await CreateDatabase();
        var scannerHelper = new ScannerHelper(unitOfWork, _testOutputHelper);

        const string testcase = "Sort Order - Manga.json";

        var library = await scannerHelper.GenerateScannerData(testcase);


        var scanner = scannerHelper.CreateServices();
        await scanner.ScanLibrary(library.Id);
        var postLib = await unitOfWork.LibraryRepository.GetLibraryForIdAsync(library.Id, LibraryIncludes.Series);
        Assert.NotNull(postLib);

        // Get the loose leaf volume and confirm each chapter aligns with expectation of Sort Order
        var series = postLib.Series.First();
        Assert.NotNull(series);

        var volume = series.Volumes.FirstOrDefault();
        Assert.NotNull(volume);

        var sortedChapters = volume.Chapters.OrderBy(c => c.SortOrder).ToList();
        Assert.True(sortedChapters[0].SortOrder.Is(1f));
        Assert.True(sortedChapters[1].SortOrder.Is(4f));
        Assert.True(sortedChapters[2].SortOrder.Is(5f));
    }


    [Fact]
    public async Task ScanLibrary_MetadataDisabled_NoOverrides()
    {
        var (unitOfWork, _, _) = await CreateDatabase();
        var scannerHelper = new ScannerHelper(unitOfWork, _testOutputHelper);

        const string testcase = "Series with Localized No Metadata - Manga.json";

        // Get the first file and generate a ComicInfo
        var infos = new Dictionary<string, ComicInfo>();
        infos.Add("Immoral Guild v01.cbz", new ComicInfo()
        {
            Series = "Immoral Guild",
            LocalizedSeries = "Futoku no Guild" // Filename has a capital N and localizedSeries has lowercase
        });

        var library = await scannerHelper.GenerateScannerData(testcase, infos);

        // Disable metadata
        library.EnableMetadata = false;
        unitOfWork.LibraryRepository.Update(library);
        await unitOfWork.CommitAsync();

        var scanner = scannerHelper.CreateServices();
        await scanner.ScanLibrary(library.Id);

        var postLib = await unitOfWork.LibraryRepository.GetLibraryForIdAsync(library.Id, LibraryIncludes.Series);

        // Validate that there are 2 series
        Assert.NotNull(postLib);
        Assert.Equal(2, postLib.Series.Count);

        Assert.Contains(postLib.Series, x => x.Name == "Immoral Guild");
        Assert.Contains(postLib.Series, x => x.Name == "Futoku No Guild");
    }

    /// <summary>
    /// Test that if we have 3 directories with
    /// </summary>
    [Fact]
    public async Task ScanLibrary_MetadataDisabled_NoCombining()
    {
        var (unitOfWork, _, _) = await CreateDatabase();
        var scannerHelper = new ScannerHelper(unitOfWork, _testOutputHelper);

        const string testcase = "Series with slight differences No Metadata - Manga.json";

        // Mark every series with metadata saying it belongs to Toradora
        var infos = new Dictionary<string, ComicInfo>
        {
            {"Toradora v01.cbz", new ComicInfo()
            {
                Series = "Toradora",
            }},
            {"Toradora! v01.cbz", new ComicInfo()
            {
                Series = "Toradora",
            }},
            {"Toradora! Light Novel v01.cbz", new ComicInfo()
            {
                Series = "Toradora",
            }},

        };

        var library = await scannerHelper.GenerateScannerData(testcase, infos);

        // Disable metadata
        library.EnableMetadata = false;
        unitOfWork.LibraryRepository.Update(library);
        await unitOfWork.CommitAsync();

        var scanner = scannerHelper.CreateServices();
        await scanner.ScanLibrary(library.Id);

        var postLib = await unitOfWork.LibraryRepository.GetLibraryForIdAsync(library.Id, LibraryIncludes.Series);

        // Validate that there are 2 series
        Assert.NotNull(postLib);
        Assert.Equal(3, postLib.Series.Count);

        Assert.Contains(postLib.Series, x => x.Name == "Toradora");
        Assert.Contains(postLib.Series, x => x.Name == "Toradora!");
        Assert.Contains(postLib.Series, x => x.Name == "Toradora! Light Novel");
    }

    [Fact]
    public async Task ScanLibrary_SortName_NoPrefix()
    {
        var (unitOfWork, _, _) = await CreateDatabase();
        var scannerHelper = new ScannerHelper(unitOfWork, _testOutputHelper);

        const string testcase = "Series with Prefix - Book.json";

        var library = await scannerHelper.GenerateScannerData(testcase);

        library.RemovePrefixForSortName = true;
        unitOfWork.LibraryRepository.Update(library);
        await unitOfWork.CommitAsync();

        var scanner = scannerHelper.CreateServices();
        await scanner.ScanLibrary(library.Id);

        var postLib = await unitOfWork.LibraryRepository.GetLibraryForIdAsync(library.Id, LibraryIncludes.Series);

        Assert.NotNull(postLib);
        Assert.Single(postLib.Series);

        Assert.Equal("The Avengers", postLib.Series.First().Name);
        Assert.Equal("Avengers", postLib.Series.First().SortName);
    }

    /// <summary>
    /// When parsing rules change, a file that used to map to one chapter and now maps to another must shed the
    /// old chapter. Ex: "Blade Runner 2019 - Volume 1.pdf" used to parse as Volume 1/Chapter 2019 and now parses
    /// as Volume 1 only, but Chapter 2019 lingered in the library forever, even on a forced scan.
    /// </summary>
    [Fact]
    public async Task ScanLibrary_ChapterNoLongerParsed_IsRemovedOnRescan()
    {
        var (unitOfWork, context, _) = await CreateDatabase();
        var scannerHelper = new ScannerHelper(unitOfWork, _testOutputHelper);

        const string testcase = "Stale Chapter - Book.json";
        var library = await scannerHelper.GenerateScannerData(testcase);
        var scanner = scannerHelper.CreateServices();
        await scanner.ScanLibrary(library.Id);

        var postLib = await unitOfWork.LibraryRepository.GetLibraryForIdAsync(library.Id, LibraryIncludes.Series);
        Assert.NotNull(postLib);
        Assert.Single(postLib.Series);

        var volume = postLib.Series.First().Volumes.Single();
        var chapter = volume.Chapters.Single();
        var expectedRange = chapter.Range;
        Assert.NotEqual("2019", expectedRange);

        // Simulate what the old parser wrote to the DB for this exact file: Chapter 2019
        var stale = await unitOfWork.ChapterRepository.GetChapterAsync(chapter.Id);
        stale!.Range = "2019";
        stale.MinNumber = 2019f;
        stale.MaxNumber = 2019f;
        unitOfWork.ChapterRepository.Update(stale);
        await unitOfWork.CommitAsync();

        // Force a full rescan, which is what a user would reach for
        await SetAllSeriesLastScannedInThePast(context, postLib);
        await scanner.ScanLibrary(library.Id, true);

        var postLib2 = await unitOfWork.LibraryRepository.GetLibraryForIdAsync(library.Id, LibraryIncludes.Series);
        Assert.NotNull(postLib2);
        Assert.Single(postLib2.Series);

        var volume2 = postLib2.Series.First().Volumes.Single();
        Assert.DoesNotContain(volume2.Chapters, c => c.Range == "2019");
        var survivor = Assert.Single(volume2.Chapters);
        Assert.Equal(expectedRange, survivor.Range);
        Assert.Single(survivor.Files);
    }

    [Fact]
    public async Task ScanLibrary_AddingChapterMarkersDoesNotRecreateEntities()
    {
        var (unitOfWork, context, _) = await CreateDatabase();
        var scannerHelper = new ScannerHelper(unitOfWork, _testOutputHelper);

        const string testcase = "Changing Chapter Markers - Manga.json";
        var library = await scannerHelper.GenerateScannerData(testcase);
        var scanner = scannerHelper.CreateServices();

        await scanner.ScanLibrary(library.Id);

        var postLib = await unitOfWork.LibraryRepository.GetLibraryForIdAsync(library.Id, LibraryIncludes.Series);
        Assert.NotNull(postLib);
        Assert.Single(postLib.Series);
        Assert.Equal(2, postLib.Series.First().Volumes.Count);

        var firstRunVolumeIds = postLib.Series.First().Volumes.Select(v => v.Id).ToHashSet();
        var firstRunChapterIds = postLib.Series.First().Volumes.SelectMany(v => v.Chapters).Select(c => c.Id).ToHashSet();

        await scannerHelper.UpdateTestData(testcase, new Dictionary<string, ComicInfo>()
        {
            ["Spice and Wolf Vol. 1.cbz"] = new()
            {
                Number = "1-6"
            },
            ["Spice and Wolf Vol. 2.cbz"] = new()
            {
                Number = "7-12"
            }
        });

        await SetAllSeriesLastScannedInThePast(context, postLib);

        await scanner.ScanLibrary(library.Id);

        postLib = await unitOfWork.LibraryRepository.GetLibraryForIdAsync(library.Id, LibraryIncludes.Series);
        Assert.NotNull(postLib);
        Assert.Single(postLib.Series);
        Assert.Equal(2, postLib.Series.First().Volumes.Count);

        var secondRunVolumeIds = postLib.Series.First().Volumes.Select(v => v.Id).ToHashSet();
        var secondRunChapterIds = postLib.Series.First().Volumes.SelectMany(v => v.Chapters).Select(c => c.Id).ToHashSet();

        Assert.Equal(firstRunVolumeIds, secondRunVolumeIds);
        Assert.Equal(firstRunChapterIds, secondRunChapterIds);

        var volume1 = postLib.Series.First().Volumes.Single(v => v.LookupName == "1");
        var volume2 = postLib.Series.First().Volumes.Single(v => v.LookupName == "2");

        Assert.Single(volume1.Chapters);
        Assert.Single(volume2.Chapters);
        Assert.Equal("1-6", volume1.Chapters[0].Range);
        Assert.Equal("7-12", volume2.Chapters[0].Range);
    }

    [Fact]
    public async Task ScanLibrary_AddingVolumeMarkersDoesNotRecreateEntities()
    {
        var (unitOfWork, context, _) = await CreateDatabase();
        var scannerHelper = new ScannerHelper(unitOfWork, _testOutputHelper);

        const string testcase = "Changing Volume Markers - Manga.json";
        var library = await scannerHelper.GenerateScannerData(testcase);
        var scanner = scannerHelper.CreateServices();

        await scanner.ScanLibrary(library.Id);

        var postLib = await unitOfWork.LibraryRepository.GetLibraryForIdAsync(library.Id, LibraryIncludes.Series);
        Assert.NotNull(postLib);
        Assert.Single(postLib.Series);
        Assert.Single(postLib.Series.First().Volumes);
        Assert.Equal(5, postLib.Series.First().Volumes[0].Chapters.Count);

        var firstRunVolumeIds = postLib.Series.First().Volumes.Select(v => v.Id).ToHashSet();
        var firstRunChapterIds = postLib.Series.First().Volumes.SelectMany(v => v.Chapters).Select(c => c.Id).ToHashSet();

        // Assign all to volume 1
        await scannerHelper.UpdateTestData(testcase, new Dictionary<string, ComicInfo>
        {
            ["Adachi and Shimamura Ch. 0001.cbz"] = new()
            {
                Volume = "1"
            },
            ["Adachi and Shimamura Ch. 0002.cbz"] = new()
            {
                Volume = "1"
            },
            ["Adachi and Shimamura Ch. 0003.cbz"] = new()
            {
                Volume = "1"
            },
            ["Adachi and Shimamura Ch. 0004.cbz"] = new()
            {
                Volume = "1"
            },
            ["Adachi and Shimamura Ch. 0005.cbz"] = new()
            {
                Volume = "1"
            },
        });

        await SetAllSeriesLastScannedInThePast(context, postLib);

        await scanner.ScanLibrary(library.Id);

        postLib = await unitOfWork.LibraryRepository.GetLibraryForIdAsync(library.Id, LibraryIncludes.Series);
        Assert.NotNull(postLib);
        Assert.Single(postLib.Series);
        Assert.Single(postLib.Series.First().Volumes);

        Assert.Equal(5, postLib.Series.First().Volumes[0].Chapters.Count);

        var seriesId = postLib.Series.First().Id;
        var secondRunVolumeIds = postLib.Series.First().Volumes.Select(v => v.Id).ToHashSet();
        var secondRunChapterIds = postLib.Series.First().Volumes.SelectMany(v => v.Chapters).Select(c => c.Id).ToHashSet();

        // Volume recreated, underlying chapters are re-used
        Assert.NotEqual(firstRunVolumeIds, secondRunVolumeIds);
        Assert.Equal(firstRunChapterIds, secondRunChapterIds);

        Assert.Equal("1", postLib.Series.First().Volumes[0].LookupName);

        // Assign some to volume 2
        await scannerHelper.UpdateTestData(testcase, new Dictionary<string, ComicInfo>
        {
            ["Adachi and Shimamura Ch. 0001.cbz"] = new()
            {
                Volume = "1"
            },
            ["Adachi and Shimamura Ch. 0002.cbz"] = new()
            {
                Volume = "1"
            },
            ["Adachi and Shimamura Ch. 0003.cbz"] = new()
            {
                Volume = "1"
            },
            ["Adachi and Shimamura Ch. 0004.cbz"] = new()
            {
                Volume = "2"
            },
            ["Adachi and Shimamura Ch. 0005.cbz"] = new()
            {
                Volume = "2"
            },
        });

        await SetAllSeriesLastScannedInThePast(context, postLib);

        await scanner.ScanLibrary(library.Id);

        postLib = await unitOfWork.LibraryRepository.GetLibraryForIdAsync(library.Id, LibraryIncludes.Series);
        Assert.NotNull(postLib);
        Assert.Single(postLib.Series);
        Assert.Equal(seriesId, postLib.Series.First().Id);
        Assert.Equal(2, postLib.Series.First().Volumes.Count);

        var volume1 = postLib.Series.First().Volumes[0];
        var volume2 = postLib.Series.First().Volumes[1];

        Assert.Equal(3, volume1.Chapters.Count);
        Assert.Equal(2, volume2.Chapters.Count);

        // Volume 1 is re-used
        Assert.Equal(secondRunVolumeIds.First(), volume1.Id);

        var thirdRunChapterIds = postLib.Series.First().Volumes.SelectMany(v => v.Chapters).Select(c => c.Id).ToHashSet();

        // All chapters are re-used. Chapter number did not change!
        Assert.Equal(secondRunChapterIds, thirdRunChapterIds);
    }

    [Fact]
    public async Task ScanLibrary_AddingVolumeMarkerForExistingVolumeMovesChapter()
    {
        var (unitOfWork, context, _) = await CreateDatabase();
        var scannerHelper = new ScannerHelper(unitOfWork, _testOutputHelper);

        const string testcase = "Adding Volume Marker For Existing Volume - Manga";
        List<string> files = [
            "Adachi and Shimamura/Adachi and Shimamura Vol. 1.cbz",
            "Adachi and Shimamura/Adachi and Shimamura Ch. 0002.cbz",
        ];
        var library = await scannerHelper.GenerateScannerData(testcase, files);
        var scanner = scannerHelper.CreateServices();

        await scanner.ScanLibrary(library.Id);

        var postLib = await unitOfWork.LibraryRepository.GetLibraryForIdAsync(library.Id, LibraryIncludes.Series);
        Assert.NotNull(postLib);
        var series = Assert.Single(postLib.Series);
        Assert.Equal(2, series.Volumes.Count);

        var volume1Id = series.Volumes.Single(v => v.LookupName == "1").Id;
        var looseVolume = series.Volumes.Single(v => v.LookupName == Parser.LooseLeafVolume);
        var looseVolumeId = looseVolume.Id;
        var chapter2Id = Assert.Single(looseVolume.Chapters).Id;

        // Move chapter 2 into volume 1, leaving the loose leaf volume empty
        await scannerHelper.UpdateTestData(testcase, files, new Dictionary<string, ComicInfo>
        {
            ["Adachi and Shimamura Ch. 0002.cbz"] = new()
            {
                Volume = "1"
            },
        });

        await SetAllSeriesLastScannedInThePast(context, postLib);

        await scanner.ScanLibrary(library.Id);
        context.ChangeTracker.Clear();

        var volumes = await context.Volume
            .Where(v => v.SeriesId == series.Id)
            .Include(v => v.Chapters).ThenInclude(c => c.Files)
            .AsNoTracking()
            .ToListAsync();

        var volume1 = Assert.Single(volumes);
        Assert.Equal(volume1Id, volume1.Id);
        Assert.NotEqual(looseVolumeId, volume1.Id);
        Assert.Equal(2, volume1.Chapters.Count);

        var chapter2 = Assert.Single(volume1.Chapters, c => c.Id == chapter2Id);
        var file = Assert.Single(chapter2.Files);
        Assert.EndsWith("Ch. 0002.cbz", file.FilePath);
    }

    [Fact]
    public async Task ScanLibrary_SplittingVolumeRecreatesEntities()
    {
        var (unitOfWork, context, _) = await CreateDatabase();
        var scannerHelper = new ScannerHelper(unitOfWork, _testOutputHelper);

        const string testcase = "Splitting Volume Recreates Entities - Manga";
        var library = await scannerHelper.GenerateScannerData(testcase, [
            "I Want to Love You Till Your Dying Day/I Want to Love You Till Your Dying Day Vol. 1.cbz"
        ], null);

        var scanner = scannerHelper.CreateServices();

        await scanner.ScanLibrary(library.Id);

        var postLib = await unitOfWork.LibraryRepository.GetLibraryForIdAsync(library.Id, LibraryIncludes.Series);
        Assert.NotNull(postLib);
        Assert.Single(postLib.Series);
        Assert.Single(postLib.Series.First().Volumes);
        Assert.Single(postLib.Series.First().Volumes[0].Chapters);

        var volumeId = postLib.Series.First().Volumes[0].Id;
        var chapterId = postLib.Series.First().Volumes[0].Chapters[0].Id;

        await scannerHelper.UpdateTestData(testcase, [
            "I Want to Love You Till Your Dying Day/I Want to Love You Till Your Dying Day Vol. 1 Ch. 1-3.cbz",
            "I Want to Love You Till Your Dying Day/I Want to Love You Till Your Dying Day Vol. 1 Ch. 4-6.cbz"
        ], null);

        await SetAllSeriesLastScannedInThePast(context, postLib);

        await scanner.ScanLibrary(library.Id);

        postLib = await unitOfWork.LibraryRepository.GetLibraryForIdAsync(library.Id, LibraryIncludes.Series);
        Assert.NotNull(postLib);
        Assert.Single(postLib.Series);
        Assert.Single(postLib.Series.First().Volumes);
        Assert.Equal(2, postLib.Series.First().Volumes[0].Chapters.Count);

        Assert.Equal(volumeId, postLib.Series.First().Volumes[0].Id);

        var newChapterIds = postLib.Series.First().Volumes[0].Chapters.Select(c => c.Id).ToHashSet();
        Assert.DoesNotContain(chapterId, newChapterIds);
    }

    [Fact]
    public async Task ScanLibrary_UpdateVolumeRecreatesEntityIfChaptersRepeat()
    {
        var (unitOfWork, context, _) = await CreateDatabase();
        var scannerHelper = new ScannerHelper(unitOfWork, _testOutputHelper);

        const string testcase = "Updated Volume Recreates Entities repeated chapters - Manga";
        var library = await scannerHelper.GenerateScannerData(testcase, [
            // This series doesn't actually do this. It does happen in Anthology sometimes
            "The Moon on a Rainy Night/The Moon on a Rainy Night Vol. 1 Ch. 1.cbz",
            "The Moon on a Rainy Night/The Moon on a Rainy Night Vol. 2 Ch. 1.cbz"
        ], null);

        var scanner = scannerHelper.CreateServices();

        await scanner.ScanLibrary(library.Id);

        var postLib = await unitOfWork.LibraryRepository.GetLibraryForIdAsync(library.Id, LibraryIncludes.Series);
        Assert.NotNull(postLib);
        Assert.Single(postLib.Series);
        Assert.Equal(2, postLib.Series.First().Volumes.Count);

        var volume1Id = postLib.Series.First().Volumes.Single(v => v.LookupName == "1").Id;
        var volume1Chapter1Id =  postLib.Series.First().Volumes.Single(v => v.LookupName == "1").Chapters[0].Id;
        var volume2Id = postLib.Series.First().Volumes.Single(v => v.LookupName == "2").Id;
        var volume2Chapter1Id = postLib.Series.First().Volumes.Single(v => v.LookupName == "2").Chapters[0].Id;


        await scannerHelper.UpdateTestData(testcase, [
            // This series doesn't actually do this. It does happen in Anthology sometimes
            "The Moon on a Rainy Night/The Moon on a Rainy Night Vol. 1 Ch. 1.cbz",
            "The Moon on a Rainy Night/The Moon on a Rainy Night Vol. 3 Ch. 1.cbz"
        ], null);

        await SetAllSeriesLastScannedInThePast(context, postLib);

        await scanner.ScanLibrary(library.Id);

        postLib = await unitOfWork.LibraryRepository.GetLibraryForIdAsync(library.Id, LibraryIncludes.Series);
        Assert.NotNull(postLib);
        Assert.Single(postLib.Series);
        Assert.Equal(2, postLib.Series.First().Volumes.Count);

        Assert.Equal(volume1Id, postLib.Series.First().Volumes.Single(v => v.LookupName == "1").Id);
        Assert.Equal(volume1Chapter1Id, postLib.Series.First().Volumes.Single(v => v.LookupName == "1").Chapters[0].Id);
        // Volume 2 is deleted, and volume 3 got created
        Assert.NotEqual(volume2Id, postLib.Series.First().Volumes.Single(v => v.LookupName == "3").Id);
        // Since there are two chapter 1's, we cannot re-use the chapter, and it got recreated
        Assert.NotEqual(volume2Chapter1Id, postLib.Series.First().Volumes.Single(v => v.LookupName == "3").Chapters[0].Id);

    }

    [Fact]
    public async Task ScanLibrary_VolumeSpelledTwoWays_SharesOneVolume()
    {
        var (unitOfWork, _, _) = await CreateDatabase();
        var scannerHelper = new ScannerHelper(unitOfWork, _testOutputHelper);

        const string testcase = "Volume Spelled Two Ways - Manga";
        var library = await scannerHelper.GenerateScannerData(testcase, [
            "Spelled Twice/Spelled Twice Ch. 1.cbz",
            "Spelled Twice/Spelled Twice Ch. 2.cbz"
        ], new Dictionary<string, ComicInfo>
        {
            ["Spelled Twice Ch. 1.cbz"] = new() { Volume = "1.0" },
            ["Spelled Twice Ch. 2.cbz"] = new() { Volume = "1" },
        });

        var scanner = scannerHelper.CreateServices();
        await scanner.ScanLibrary(library.Id);

        var postLib = await unitOfWork.LibraryRepository.GetLibraryForIdAsync(library.Id, LibraryIncludes.Series);
        Assert.NotNull(postLib);
        var volume = Assert.Single(Assert.Single(postLib.Series).Volumes);
        Assert.Equal("1", volume.LookupName);
        Assert.Equal(2, volume.Chapters.Count);
    }

    [Fact]
    public async Task ScanLibrary_CorrectTrackingWithMetadata()
    {
        var (unitOfWork, context, _) = await CreateDatabase();
        var scannerHelper = new ScannerHelper(unitOfWork, _testOutputHelper);

        const string testcase = "Commits in UpdateChapters don't cause deletion - Manga";
        var library = await scannerHelper.GenerateScannerData(testcase, [
            "The Moon on a Rainy Night/The Moon on a Rainy Night Vol. 1.cbz",
            "The Moon on a Rainy Night/The Moon on a Rainy Night Vol. 2.cbz"
        ], new Dictionary<string, ComicInfo>
        {
            ["The Moon on a Rainy Night Vol. 2.cbz"] = new()
            {
                Genre = "Romance,Girls Love"
            }
        });

        var scanner = scannerHelper.CreateServices();

        await scanner.ScanLibrary(library.Id);

        var postLib = await unitOfWork.LibraryRepository.GetLibraryForIdAsync(library.Id, LibraryIncludes.Series);
        Assert.NotNull(postLib);
        Assert.Single(postLib.Series);
        Assert.Equal(2, postLib.Series.First().Volumes.Count);

        await scannerHelper.UpdateTestData(testcase, [
            "The Moon on a Rainy Night/The Moon on a Rainy Night Vol. 1.cbz",
        ]);

        await SetAllSeriesLastScannedInThePast(context, postLib);

        await scanner.ScanLibrary(library.Id);

        postLib = await unitOfWork.LibraryRepository.GetLibraryForIdAsync(library.Id, LibraryIncludes.Series);
        Assert.NotNull(postLib);
        Assert.Single(postLib.Series);
        Assert.Single(postLib.Series.First().Volumes);
    }

    [Fact]
    public async Task ScanLibrary_DuplicateVolumeRows_MergeAndKeepUserData()
    {
        var (unitOfWork, context, _) = await CreateDatabase();
        var scannerHelper = new ScannerHelper(unitOfWork, _testOutputHelper);
        var library = await scannerHelper.GenerateScannerData("Duplicate Volumes User Data - Manga",
            ["Witch Hat Atelier/Witch Hat Atelier v01.cbz", "Witch Hat Atelier/Witch Hat Atelier v12.cbz",
             "Witch Hat Atelier/Witch Hat Atelier v12 c100.cbz"]);
        var scanner = scannerHelper.CreateServices();
        await scanner.ScanLibrary(library.Id);

        var user = await context.AppUser.SingleAsync();
        var series = await context.Series
            .Include(s => s.Volumes).ThenInclude(v => v.Chapters).ThenInclude(c => c.Files)
            .SingleAsync();
        var keptVolume = series.Volumes.Single(v => v.LookupName == "12");
        var keptChapter = keptVolume.Chapters.Single(c => c.Range != "100");
        var chapter100 = keptVolume.Chapters.Single(c => c.Range == "100");
        var file = keptChapter.Files.Single();

        // The 2024 shape: a second volume 12 holding a duplicate of the volume's chapter, plus chapter 100 moved into it
        var duplicateChapter = new ChapterBuilder(keptChapter.Range, keptChapter.Range)
            .WithFile(new MangaFileBuilder(file.FilePath, file.Format, file.Pages).Build())
            .Build();
        var duplicateVolume = new VolumeBuilder("12").WithSeriesId(series.Id).WithChapter(duplicateChapter).Build();
        context.Volume.Add(duplicateVolume);
        await context.SaveChangesAsync();
        chapter100.VolumeId = duplicateVolume.Id;

        context.AppUserProgresses.Add(new AppUserProgress
        {
            AppUserId = user.Id, SeriesId = series.Id, LibraryId = library.Id, VolumeId = duplicateVolume.Id,
            ChapterId = duplicateChapter.Id, PagesRead = 5,
        });
        context.AppUserProgresses.Add(new AppUserProgress
        {
            AppUserId = user.Id, SeriesId = series.Id, LibraryId = library.Id, VolumeId = keptVolume.Id,
            ChapterId = keptChapter.Id, PagesRead = 2,
        });
        context.AppUserBookmark.Add(new AppUserBookmark
        {
            AppUserId = user.Id, SeriesId = series.Id, VolumeId = duplicateVolume.Id, ChapterId = duplicateChapter.Id, Page = 3,
        });
        context.AppUserBookmark.Add(new AppUserBookmark
        {
            AppUserId = user.Id, SeriesId = series.Id, VolumeId = duplicateVolume.Id, ChapterId = duplicateChapter.Id, Page = 4, ImageOffset = 1,
        });
        context.AppUserBookmark.Add(new AppUserBookmark
        {
            AppUserId = user.Id, SeriesId = series.Id, VolumeId = keptVolume.Id, ChapterId = keptChapter.Id, Page = 4, ImageOffset = 0,
        });
        context.ScrobbleEvent.Add(new ScrobbleEvent
        {
            ScrobbleEventType = ScrobbleEventType.ChapterRead, ScrobbleProvider = ScrobbleProvider.AniList,
            Format = PlusMediaFormat.Manga, SeriesId = series.Id, LibraryId = library.Id, AppUserId = user.Id,
            ChapterId = duplicateChapter.Id,
        });
        context.ScrobbleRuleHistory.Add(new ScrobbleRuleHistory
        {
            AppUserId = user.Id, Provider = ScrobbleProvider.AniList, RuleKind = TransitionRuleKind.Inactive,
            SeriesId = series.Id, ChapterId = duplicateChapter.Id, RuleHash = "dup",
        });
        context.ScrobbleRuleHistory.Add(new ScrobbleRuleHistory
        {
            AppUserId = user.Id, Provider = ScrobbleProvider.AniList, RuleKind = TransitionRuleKind.Inactive,
            SeriesId = series.Id, ChapterId = keptChapter.Id, RuleHash = "kept",
        });
        context.ScrobbleRuleHistory.Add(new ScrobbleRuleHistory
        {
            AppUserId = user.Id, Provider = ScrobbleProvider.MangaBaka, RuleKind = TransitionRuleKind.Inactive,
            SeriesId = series.Id, ChapterId = duplicateChapter.Id, RuleHash = "moved",
        });
        context.ReadingListRemapRule.Add(new ReadingListRemapRule
        {
            NormalizedCblSeriesName = "witchhatatelier", CblNumber = "99", SeriesId = series.Id,
            VolumeId = duplicateVolume.Id, ChapterId = duplicateChapter.Id, AppUserId = user.Id,
        });
        context.ReadingList.Add(new ReadingListBuilder("List")
            .WithAppUserId(user.Id)
            .WithItem(new ReadingListItemBuilder(0, series.Id, duplicateVolume.Id, duplicateChapter.Id).Build())
            .WithItem(new ReadingListItemBuilder(1, series.Id, duplicateVolume.Id, chapter100.Id).Build())
            .Build());
        await context.SaveChangesAsync();
        context.ChangeTracker.Clear();

        await scanner.ScanLibrary(library.Id, forceUpdate: true);
        context.ChangeTracker.Clear();

        var volumes = await context.Volume.AsNoTracking()
            .Where(v => v.SeriesId == series.Id)
            .Include(v => v.Chapters)
            .ToListAsync();
        Assert.Equal(2, volumes.Count);
        Assert.Equal(2, volumes.Single(v => v.LookupName == "12").Chapters.Count);

        var progress = await context.AppUserProgresses.AsNoTracking().SingleAsync(p => p.AppUserId == user.Id);
        Assert.Equal(keptChapter.Id, progress.ChapterId);
        Assert.Equal(5, progress.PagesRead);

        var bookmarks = await context.AppUserBookmark.AsNoTracking().OrderBy(b => b.Page).ThenBy(b => b.ImageOffset).ToListAsync();
        Assert.Equal([(3, 0), (4, 0), (4, 1)], bookmarks.Select(b => (b.Page, b.ImageOffset)));
        Assert.All(bookmarks, b => Assert.Equal(keptChapter.Id, b.ChapterId));
        Assert.All(bookmarks, b => Assert.Equal(keptVolume.Id, b.VolumeId));

        var scrobbleEvent = await context.ScrobbleEvent.AsNoTracking().SingleAsync();
        Assert.Equal(keptChapter.Id, scrobbleEvent.ChapterId);

        var ruleHistory = await context.ScrobbleRuleHistory.AsNoTracking().OrderBy(h => h.RuleHash).ToListAsync();
        Assert.Equal(["kept", "moved"], ruleHistory.Select(h => h.RuleHash));
        Assert.All(ruleHistory, h => Assert.Equal(keptChapter.Id, h.ChapterId));

        var remapRule = await context.ReadingListRemapRule.AsNoTracking().SingleAsync();
        Assert.Equal(keptChapter.Id, remapRule.ChapterId);
        Assert.Equal(keptVolume.Id, remapRule.VolumeId);

        var items = await context.ReadingListItem.AsNoTracking().OrderBy(i => i.Order).ToListAsync();
        Assert.Equal([keptChapter.Id, chapter100.Id], items.Select(i => i.ChapterId));
        Assert.All(items, i => Assert.Equal(keptVolume.Id, i.VolumeId));
    }

    [Fact]
    public async Task Scan_LockedTeenSeries_MatureIssue_RaisesSeriesAndItsReadingLists()
    {
        var (unitOfWork, context, _) = await CreateDatabase();
        var scannerHelper = new ScannerHelper(unitOfWork, _testOutputHelper);
        const string testcase = "Locked Teen Series Mature Issue - Manga";
        string[] files = ["Chew/Chew v01.cbz", "Chew/Chew v02.cbz"];
        var infos = new Dictionary<string, ComicInfo>
        {
            ["Chew v01.cbz"] = new() { Series = "Chew", AgeRating = "Teen" },
            ["Chew v02.cbz"] = new() { Series = "Chew", AgeRating = "Teen" },
        };
        var library = await scannerHelper.GenerateScannerData(testcase, [.. files], infos);
        var scanner = scannerHelper.CreateServices(readingListService: new ReadingListService(unitOfWork,
            Substitute.For<ILogger<ReadingListService>>(), new EntityNamingService(), Substitute.For<IImageFileService>(),
            Substitute.For<ICompositeCoverService>()));
        await scanner.ScanLibrary(library.Id);

        var series = await context.Series.Include(s => s.Metadata).Include(s => s.Volumes).ThenInclude(v => v.Chapters).SingleAsync();
        series.Metadata.AgeRatingLocked = true;
        var user = new AppUserBuilder("reader", "reader@localhost").Build();
        context.AppUser.Add(user);
        await context.SaveChangesAsync();
        var chapter = series.Volumes.First().Chapters.First();
        context.ReadingList.Add(new ReadingListBuilder("List")
            .WithAppUserId(user.Id)
            .WithRating(AgeRating.Teen)
            .WithItem(new ReadingListItemBuilder(0, series.Id, chapter.VolumeId, chapter.Id).Build())
            .Build());
        await context.SaveChangesAsync();
        context.ChangeTracker.Clear();

        infos["Chew v02.cbz"] = new() { Series = "Chew", AgeRating = "Mature 17+" };
        await scannerHelper.UpdateTestData(testcase, [.. files], infos);
        await scanner.ScanLibrary(library.Id, forceUpdate: true);
        context.ChangeTracker.Clear();

        Assert.Equal(AgeRating.Mature17Plus, (await context.SeriesMetadata.SingleAsync()).AgeRating);
        Assert.Equal(AgeRating.Mature17Plus, (await context.ReadingList.SingleAsync()).AgeRating);
    }
}
