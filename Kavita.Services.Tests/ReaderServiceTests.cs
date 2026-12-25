using System.IO.Abstractions.TestingHelpers;
using Hangfire;
using Hangfire.InMemory;
using Kavita.API.Database;
using Kavita.API.Repositories;
using Kavita.API.Services;
using Kavita.API.Services.Plus;
using Kavita.API.Services.Reading;
using Kavita.API.Services.SignalR;
using Kavita.Common;
using Kavita.Common.Extensions;
using Kavita.Database;
using Kavita.Database.Tests;
using Kavita.Models.Builders;
using Kavita.Models.DTOs.Progress;
using Kavita.Models.DTOs.Reader;
using Kavita.Models.Entities;
using Kavita.Models.Entities.Enums;
using Kavita.Models.Entities.Progress;
using Kavita.Models.Entities.User;
using Kavita.Services.Builders;
using Kavita.Services.Reading;
using Kavita.Services.Images;
using Kavita.Services.Scanner;
using Kavita.Services.Tests.Helpers;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using NSubstitute;
using Xunit.Abstractions;

namespace Kavita.Services.Tests;

public class ReaderServiceTests(ITestOutputHelper testOutputHelper) : AbstractDbTest(testOutputHelper)
{
    private readonly ITestOutputHelper _testOutputHelper = testOutputHelper;

    private ReaderService Setup(IUnitOfWork unitOfWork)
    {
        return new ReaderService(unitOfWork, Substitute.For<ILogger<ReaderService>>(),
         Substitute.For<IEventHub>(), Substitute.For<IImagePipeline>(),
             new DirectoryService(Substitute.For<ILogger<DirectoryService>>(), new MockFileSystem()),
         Substitute.For<IScrobblingService>(), Substitute.For<IReadingSessionService>(),
         Substitute.For<IClientInfoAccessor>(), Substitute.For<IEntityNamingService>(),
         Substitute.For<ILocalizationService>(), Substitute.For<IBookService>());
    }

    /// <summary>
    /// A finished reading session on one chapter. Setup mocks the reading session service, so saving progress adds none
    /// </summary>
    private static async Task AddReadingSession(DataContext context, int userId, int chapterId, int seriesId, DateTime readAtUtc)
    {
        var chapter = await context.Chapter.Include(c => c.Volume).ThenInclude(v => v.Series).SingleAsync(c => c.Id == chapterId);
        context.AppUserReadingSession.Add(new AppUserReadingSession
        {
            AppUserId = userId,
            IsActive = false,
            StartTimeUtc = readAtUtc,
            EndTimeUtc = readAtUtc,
            ActivityData =
            [
                new AppUserReadingSessionActivityData
                {
                    ChapterId = chapterId,
                    VolumeId = chapter.VolumeId,
                    SeriesId = seriesId,
                    LibraryId = chapter.Volume.Series.LibraryId,
                    StartTimeUtc = readAtUtc,
                    EndTimeUtc = readAtUtc,
                }
            ],
        });
        await context.SaveChangesAsync();
    }

    #region FormatBookmarkFolderPath

    [Theory]
    [InlineData("/manga/", 1, 1, 1, "/manga/1/1/1")]
    [InlineData("C:/manga/", 1, 1, 10001, "C:/manga/1/1/10001")]
    public void FormatBookmarkFolderPathTest(string baseDir, int userId, int seriesId, int chapterId, string expected)
    {
        Assert.Equal(expected, ReaderService.FormatBookmarkFolderPath(baseDir, userId, seriesId, chapterId));
    }

    #endregion

    #region CapPageToChapter

    [Fact]
    public async Task CapPageToChapterTest()
    {
        var (unitOfWork, context, _) = await CreateDatabase();
                var readerService = Setup(unitOfWork);

       var library = new LibraryBuilder("Test Lib", LibraryType.Manga).Build();
        context.Library.Add(library);
        await context.SaveChangesAsync();

        var series = new SeriesBuilder("Test")
           .WithLibraryId(library.Id)
            .WithVolume(new VolumeBuilder(Parser.LooseLeafVolume)
                .WithChapter(new ChapterBuilder(Parser.DefaultChapter)
                    .WithPages(1)
                    .Build())
                .Build())
            .Build();



        context.Series.Add(series);


        await context.SaveChangesAsync();

        var chapter = await context.Chapter.FirstAsync(cp => cp.Id == 1);


        Assert.Equal(0, readerService.CapPageToChapter(chapter, -1));
        Assert.Equal(1, readerService.CapPageToChapter(chapter, 10));
    }

    #endregion

    #region SaveReadingProgress

    [Fact]
    public async Task SaveReadingProgress_ShouldCreateNewEntity()
    {
        var (unitOfWork, context, _) = await CreateDatabase();
                var readerService = Setup(unitOfWork);

       var library = new LibraryBuilder("Test Lib", LibraryType.Manga).Build();
        context.Library.Add(library);
        await context.SaveChangesAsync();

        var series = new SeriesBuilder("Test")
           .WithLibraryId(library.Id)
            .WithVolume(new VolumeBuilder(Parser.LooseLeafVolume)
                .WithChapter(new ChapterBuilder(Parser.DefaultChapter)
                    .WithPages(1)
                    .Build())
                .Build())
            .Build();


        context.Series.Add(series);

        context.AppUser.Add(new AppUser()
        {
            UserName = "majora2007",
            Libraries = [library]
        });

        await context.SaveChangesAsync();


        JobStorage.Current = new InMemoryStorage();
        var successful = await readerService.SaveReadingProgress(new ProgressDto()
        {
            ChapterId = 1,
            PageNum = 1,
            SeriesId = 1,
            VolumeId = 1,
            LibraryId = 1,
            BookScrollId = null
        }, 1);

        Assert.True(successful);
        Assert.NotNull(await unitOfWork.AppUserProgressRepository.GetUserProgressAsync(1, 1));
    }

    [Fact]
    public async Task SaveReadingProgress_ShouldUpdateExisting()
    {
        var (unitOfWork, context, _) = await CreateDatabase();
                var readerService = Setup(unitOfWork);

       var library = new LibraryBuilder("Test Lib", LibraryType.Manga).Build();
        context.Library.Add(library);
        await context.SaveChangesAsync();

        var series = new SeriesBuilder("Test")
           .WithLibraryId(library.Id)
            .WithVolume(new VolumeBuilder(Parser.LooseLeafVolume)
                .WithChapter(new ChapterBuilder(Parser.DefaultChapter)
                    .WithPages(1)
                    .Build())
                .Build())
            .Build();


        context.Series.Add(series);

        context.AppUser.Add(new AppUser()
        {
            UserName = "majora2007",
            Libraries = [library]
        });

        await context.SaveChangesAsync();

        JobStorage.Current = new InMemoryStorage();
        var successful = await readerService.SaveReadingProgress(new ProgressDto()
        {
            ChapterId = 1,
            PageNum = 1,
            SeriesId = 1,
            VolumeId = 1,
            LibraryId = 1,
            BookScrollId = null
        }, 1);

        Assert.True(successful);
        Assert.NotNull(await unitOfWork.AppUserProgressRepository.GetUserProgressAsync(1, 1));

        Assert.True(await readerService.SaveReadingProgress(new ProgressDto()
        {
            ChapterId = 1,
            PageNum = 1,
            SeriesId = 1,
            VolumeId = 1,
            LibraryId = 1,
            BookScrollId = "/h1/"
        }, 1));

        var userProgress = await unitOfWork.AppUserProgressRepository.GetUserProgressAsync(1, 1);
        Assert.NotNull(userProgress);
        Assert.Equal("/h1/", userProgress.BookScrollId);

    }


    #endregion

    #region MarkChaptersAsRead

    [Fact]
    public async Task MarkChaptersAsReadTest()
    {
        var (unitOfWork, context, _) = await CreateDatabase();
                var readerService = Setup(unitOfWork);

       var library = new LibraryBuilder("Test Lib", LibraryType.Manga).Build();
        context.Library.Add(library);
        await context.SaveChangesAsync();

        var series = new SeriesBuilder("Test")
           .WithLibraryId(library.Id)
            .WithVolume(new VolumeBuilder(Parser.LooseLeafVolume)
                .WithChapter(new ChapterBuilder(Parser.DefaultChapter)
                    .WithPages(1)
                    .Build())
                .WithChapter(new ChapterBuilder(Parser.DefaultChapter)
                    .WithPages(2)
                    .Build())
                .Build())
            .Build();


        context.Series.Add(series);

        context.AppUser.Add(new AppUser()
        {
            UserName = "majora2007"
        });

        await context.SaveChangesAsync();



        var volumes = await unitOfWork.VolumeRepository.GetVolumesForSeriesAsync(1);
        await readerService.MarkChaptersAsRead(await unitOfWork.UserRepository.GetUserByIdAsync(1), 1, volumes.First().Chapters);
        await context.SaveChangesAsync();

        var userProgress = await context.AppUserProgresses.Where(p => p.AppUserId == 1).ToListAsync();
        Assert.NotNull(userProgress);
        Assert.Equal(2, userProgress.Count);
    }
    #endregion

    #region MarkChapterAsUnread

    [Fact]
    public async Task MarkChapterAsUnreadTest()
    {
        var (unitOfWork, context, _) = await CreateDatabase();
                var readerService = Setup(unitOfWork);

       var library = new LibraryBuilder("Test Lib", LibraryType.Manga).Build();
        context.Library.Add(library);
        await context.SaveChangesAsync();

        var series = new SeriesBuilder("Test")
           .WithLibraryId(library.Id)
            .WithVolume(new VolumeBuilder(Parser.LooseLeafVolume)
                .WithChapter(new ChapterBuilder(Parser.DefaultChapter)
                    .WithPages(1)
                    .Build())
                .WithChapter(new ChapterBuilder(Parser.DefaultChapter)
                    .WithPages(2)
                    .Build())
                .Build())
            .Build();


        context.Series.Add(series);

        context.AppUser.Add(new AppUser()
        {
            UserName = "majora2007"
        });

        await context.SaveChangesAsync();



        var volumes = (await unitOfWork.VolumeRepository.GetVolumesForSeriesAsync(1)).ToList();
        await readerService.MarkChaptersAsRead(await unitOfWork.UserRepository.GetUserByIdAsync(1), 1, volumes[0].Chapters);

        await context.SaveChangesAsync();
        Assert.Equal(2, (await context.AppUserProgresses.Where(p => p.AppUserId == 1).ToListAsync()).Count);

        await readerService.MarkChaptersAsUnread(await unitOfWork.UserRepository.GetUserByIdAsync(1), 1, volumes[0].Chapters);
        await context.SaveChangesAsync();

        var progresses = await context.AppUserProgresses.Where(p => p.AppUserId == 1).ToListAsync();
        Assert.Equal(0, progresses.Max(p => p.PagesRead));
        Assert.Equal(2, progresses.Count);
    }

    #endregion

    #region BulkMarkChapters

    [Fact]
    public async Task BulkMarkChapters_SeveralSeries_MarksEachUnderItsOwnSeries()
    {
        var (unitOfWork, context, _) = await CreateDatabase();
        var readerService = Setup(unitOfWork);
        var (user, visible, _, _) = await SeedBulkSeries(context);
        var other = await AddSeriesWithOneChapter(context, "Other", visible.Volume.Series.LibraryId, AgeRating.Everyone);
        int[] chapterIds = [visible.Id, other.Id];

        Assert.True(await readerService.BulkMarkChaptersAsRead(user, chapterIds, false));

        var progress = await context.AppUserProgresses.AsNoTracking().ToListAsync();
        Assert.Equal(2, progress.Count);
        Assert.All(progress, p => Assert.Equal(10, p.PagesRead));
        Assert.Equal(visible.Volume.SeriesId, progress.Single(p => p.ChapterId == visible.Id).SeriesId);
        Assert.Equal(other.Volume.SeriesId, progress.Single(p => p.ChapterId == other.Id).SeriesId);

        Assert.True(await readerService.BulkMarkChaptersAsUnread(user, chapterIds));

        Assert.All(await context.AppUserProgresses.AsNoTracking().ToListAsync(), p => Assert.Equal(0, p.PagesRead));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task BulkMarkChapters_OneChapterOutOfReach_ChangesNothing(bool hiddenByLibrary)
    {
        var (unitOfWork, context, _) = await CreateDatabase();
        var readerService = Setup(unitOfWork);
        var (user, visible, inHiddenLibrary, mature) = await SeedBulkSeries(context);
        var outOfReach = hiddenByLibrary ? inHiddenLibrary : mature;

        await Assert.ThrowsAsync<KavitaNotFoundException>(() =>
            readerService.BulkMarkChaptersAsRead(user, [visible.Id, outOfReach.Id], false));
        Assert.Empty(await context.AppUserProgresses.AsNoTracking().ToListAsync());

        await readerService.BulkMarkChaptersAsRead(user, [visible.Id], false);

        await Assert.ThrowsAsync<KavitaNotFoundException>(() =>
            readerService.BulkMarkChaptersAsUnread(user, [visible.Id, outOfReach.Id]));
        Assert.Equal(10, (await context.AppUserProgresses.AsNoTracking().SingleAsync()).PagesRead);
    }

    /// <summary>
    /// A Teen user with one library: a chapter they can read, one in a library they don't have, and one in a Mature series
    /// </summary>
    private static async Task<(AppUser User, Chapter Visible, Chapter InHiddenLibrary, Chapter Mature)> SeedBulkSeries(DataContext context)
    {
        var library = new LibraryBuilder("Visible", LibraryType.Manga).Build();
        var hidden = new LibraryBuilder("Hidden", LibraryType.Manga).Build();
        context.Library.AddRange(library, hidden);

        var user = new AppUserBuilder("teen", "").WithLibrary(library).Build();
        user.AgeRestriction = AgeRating.Teen;
        context.AppUser.Add(user);
        await context.SaveChangesAsync();

        return (user,
            await AddSeriesWithOneChapter(context, "Visible", library.Id, AgeRating.Everyone),
            await AddSeriesWithOneChapter(context, "Hidden", hidden.Id, AgeRating.Everyone),
            await AddSeriesWithOneChapter(context, "Mature", library.Id, AgeRating.Mature));
    }

    private static async Task<Chapter> AddSeriesWithOneChapter(DataContext context, string name, int libraryId, AgeRating rating)
    {
        var chapter = new ChapterBuilder("1").WithPages(10).Build();
        context.Series.Add(new SeriesBuilder(name)
            .WithLibraryId(libraryId)
            .WithMetadata(new SeriesMetadataBuilder().WithAgeRating(rating).Build())
            .WithVolume(new VolumeBuilder("1").WithChapter(chapter).Build())
            .Build());
        await context.SaveChangesAsync();

        return chapter;
    }

    #endregion

    #region GetNextChapterIdAsync

    [Fact]
    public async Task GetNextChapterIdAsync_ShouldGetNextVolume()
    {
        // V1 -> V2
        var (unitOfWork, context, _) = await CreateDatabase();
                var readerService = Setup(unitOfWork);

       var library = new LibraryBuilder("Test Lib", LibraryType.Manga).Build();
        context.Library.Add(library);
        await context.SaveChangesAsync();

        var series = new SeriesBuilder("Test")
           .WithLibraryId(library.Id)
            .WithVolume(new VolumeBuilder("1")
                .WithChapter(new ChapterBuilder("1").Build())
                .WithChapter(new ChapterBuilder("2").Build())
                .Build())

            .WithVolume(new VolumeBuilder("2")
                .WithChapter(new ChapterBuilder("21").Build())
                .WithChapter(new ChapterBuilder("22").Build())
                .Build())

            .WithVolume(new VolumeBuilder("3")
                .WithChapter(new ChapterBuilder("31").Build())
                .WithChapter(new ChapterBuilder("32").Build())
                .Build())
            .Build();


        context.Series.Add(series);

        context.AppUser.Add(new AppUser()
        {
            UserName = "majora2007"
        });

        await context.SaveChangesAsync();



        var nextChapter = await readerService.GetNextChapterIdAsync(1, 1, 1, 1);
        var actualChapter = await unitOfWork.ChapterRepository.GetChapterAsync(nextChapter);
        Assert.NotNull(actualChapter);
        Assert.Equal("2", actualChapter.Range);
    }

    [Fact]
    public async Task GetNextChapterIdAsync_ShouldGetNextVolume_WhenUsingRanges()
    {
        // V1 -> V2
        var (unitOfWork, context, _) = await CreateDatabase();
                var readerService = Setup(unitOfWork);

       var library = new LibraryBuilder("Test Lib", LibraryType.Manga).Build();
        context.Library.Add(library);
        await context.SaveChangesAsync();

        var series = new SeriesBuilder("Test")
           .WithLibraryId(library.Id)
            .WithVolume(new VolumeBuilder("1-2")
                .WithChapter(new ChapterBuilder(Parser.DefaultChapter).Build())
                .Build())

            .WithVolume(new VolumeBuilder("3-4")
                .WithChapter(new ChapterBuilder("1").Build())
                .Build())
            .Build();


        context.Series.Add(series);

        context.AppUser.Add(new AppUser()
        {
            UserName = "majora2007"
        });

        await context.SaveChangesAsync();

        var nextChapter = await readerService.GetNextChapterIdAsync(1, 1, 1, 1);
        var actualChapter = await unitOfWork.ChapterRepository.GetChapterAsync(nextChapter);
        Assert.NotNull(actualChapter);
        Assert.Equal("3-4", actualChapter.Volume.Name);
        Assert.Equal("1", actualChapter.Range);
    }

    [Fact]
    public async Task GetNextChapterIdAsync_ShouldGetNextVolume_OnlyFloats()
    {
        // V1 -> V2
        var (unitOfWork, context, _) = await CreateDatabase();
                var readerService = Setup(unitOfWork);

       var library = new LibraryBuilder("Test Lib", LibraryType.Manga).Build();
        context.Library.Add(library);
        await context.SaveChangesAsync();

        var series = new SeriesBuilder("Test")
           .WithLibraryId(library.Id)
            .WithVolume(new VolumeBuilder("1.0")
                .WithChapter(new ChapterBuilder("1").Build())
                .Build())

            .WithVolume(new VolumeBuilder("2.1")
                .WithChapter(new ChapterBuilder("21").Build())
                .Build())

            .WithVolume(new VolumeBuilder("2.2")
                .WithChapter(new ChapterBuilder("31").Build())
                .Build())

            .WithVolume(new VolumeBuilder("3.1")
                .WithChapter(new ChapterBuilder("31").Build())
                .Build())


            .Build();


        context.Series.Add(series);

        context.AppUser.Add(new AppUser()
        {
            UserName = "majora2007"
        });

        await context.SaveChangesAsync();



        var nextChapter = await readerService.GetNextChapterIdAsync(1, 2, 2, 1);
        var actualChapter = await unitOfWork.ChapterRepository.GetChapterAsync(nextChapter);
        Assert.NotNull(actualChapter);
        Assert.Equal("31", actualChapter.Range);
    }

    [Fact]
    public async Task GetNextChapterIdAsync_ShouldRollIntoNextVolume()
    {
        var (unitOfWork, context, _) = await CreateDatabase();
                var readerService = Setup(unitOfWork);

       var library = new LibraryBuilder("Test Lib", LibraryType.Manga).Build();
        context.Library.Add(library);
        await context.SaveChangesAsync();

        var series = new SeriesBuilder("Test")
           .WithLibraryId(library.Id)
            .WithVolume(new VolumeBuilder("1")
                .WithChapter(new ChapterBuilder("1").Build())
                .WithChapter(new ChapterBuilder("2").Build())
                .Build())

            .WithVolume(new VolumeBuilder("2")
                .WithChapter(new ChapterBuilder("21").Build())
                .WithChapter(new ChapterBuilder("22").Build())
                .Build())

            .WithVolume(new VolumeBuilder("3")
                .WithChapter(new ChapterBuilder("31").Build())
                .WithChapter(new ChapterBuilder("32").Build())
                .Build())
            .Build();


        context.Series.Add(series);


        context.AppUser.Add(new AppUser()
        {
            UserName = "majora2007"
        });

        await context.SaveChangesAsync();

        var nextChapter = await readerService.GetNextChapterIdAsync(1, 1, 2, 1);
        var actualChapter = await unitOfWork.ChapterRepository.GetChapterAsync(nextChapter);
        Assert.NotNull(actualChapter);
        Assert.Equal("21", actualChapter.Range);
    }

    [Fact]
    public async Task GetNextChapterIdAsync_ShouldRollIntoNextVolumeWithFloat()
    {
        var (unitOfWork, context, _) = await CreateDatabase();
                var readerService = Setup(unitOfWork);

       var library = new LibraryBuilder("Test Lib", LibraryType.Manga).Build();
        context.Library.Add(library);
        await context.SaveChangesAsync();

        var series = new SeriesBuilder("Test")
           .WithLibraryId(library.Id)
            .WithVolume(new VolumeBuilder("1")
                .WithChapter(new ChapterBuilder("1").Build())
                .WithChapter(new ChapterBuilder("2").Build())
                .Build())

            .WithVolume(new VolumeBuilder("1.5")
                .WithChapter(new ChapterBuilder("21").Build())
                .WithChapter(new ChapterBuilder("22").Build())
                .Build())

            .WithVolume(new VolumeBuilder("3")
                .WithChapter(new ChapterBuilder("31").Build())
                .WithChapter(new ChapterBuilder("32").Build())
                .Build())
            .Build();


        context.Series.Add(series);


        context.AppUser.Add(new AppUser()
        {
            UserName = "majora2007"
        });

        await context.SaveChangesAsync();


        var nextChapter = await readerService.GetNextChapterIdAsync(1, 1, 2, 1);
        var actualChapter = await unitOfWork.ChapterRepository.GetChapterAsync(nextChapter);
        Assert.NotNull(actualChapter);
        Assert.Equal("21", actualChapter.Range);
    }

    [Fact]
    public async Task GetNextChapterIdAsync_ShouldRollIntoChaptersFromVolume()
    {
        var (unitOfWork, context, _) = await CreateDatabase();
                var readerService = Setup(unitOfWork);

       var library = new LibraryBuilder("Test Lib", LibraryType.Manga).Build();
        context.Library.Add(library);
        await context.SaveChangesAsync();

        var series = new SeriesBuilder("Test")
           .WithLibraryId(library.Id)
            .WithVolume(new VolumeBuilder(Parser.LooseLeafVolume)
                .WithChapter(new ChapterBuilder("21").Build())
                .WithChapter(new ChapterBuilder("22").Build())
                .Build())

            .WithVolume(new VolumeBuilder("1")
                .WithChapter(new ChapterBuilder("1").Build())
                .WithChapter(new ChapterBuilder("2").Build())
                .Build())
            .Build();


        context.Series.Add(series);

        context.AppUser.Add(new AppUser()
        {
            UserName = "majora2007"
        });

        await context.SaveChangesAsync();

        var nextChapter = await readerService.GetNextChapterIdAsync(1, 2, 4, 1);
        Assert.NotEqual(-1, nextChapter);
        var actualChapter = await unitOfWork.ChapterRepository.GetChapterAsync(nextChapter);
        Assert.NotNull(actualChapter);
        Assert.Equal("21", actualChapter.Range);
    }

    [Fact]
    public async Task GetNextChapterIdAsync_ShouldRollIntoNextChapter_WhenVolumesAreOnlyOneChapter_AndNextChapterIs0()
    {
        var (unitOfWork, context, _) = await CreateDatabase();
                var readerService = Setup(unitOfWork);

       var library = new LibraryBuilder("Test Lib", LibraryType.Manga).Build();
        context.Library.Add(library);
        await context.SaveChangesAsync();

        var series = new SeriesBuilder("Test")
           .WithLibraryId(library.Id)
            .WithVolume(new VolumeBuilder(Parser.LooseLeafVolume)
                .WithChapter(new ChapterBuilder("66").Build())
                .WithChapter(new ChapterBuilder("67").Build())
                .Build())

            .WithVolume(new VolumeBuilder("1")
                .WithChapter(new ChapterBuilder("1").Build())
                .Build())

            .WithVolume(new VolumeBuilder("2")
                .WithChapter(new ChapterBuilder(Parser.DefaultChapter).Build())
                .Build())
            .Build();


        context.Series.Add(series);


        context.AppUser.Add(new AppUser()
        {
            UserName = "majora2007"
        });

        await context.SaveChangesAsync();



        var nextChapter = await readerService.GetNextChapterIdAsync(1, 2, 3, 1);
        Assert.NotEqual(-1, nextChapter);
        var actualChapter = await unitOfWork.ChapterRepository.GetChapterAsync(nextChapter);
        Assert.NotNull(actualChapter);
        Assert.Equal(Parser.DefaultChapter, actualChapter.Range);
    }

    [Fact]
    public async Task GetNextChapterIdAsync_ShouldFindNoNextChapterFromSpecial()
    {
        var (unitOfWork, context, _) = await CreateDatabase();
                var readerService = Setup(unitOfWork);

       var library = new LibraryBuilder("Test Lib", LibraryType.Manga).Build();
        context.Library.Add(library);
        await context.SaveChangesAsync();

        var series = new SeriesBuilder("Test")
           .WithLibraryId(library.Id)
            .WithVolume(new VolumeBuilder("1")
                .WithChapter(new ChapterBuilder("1").Build())
                .WithChapter(new ChapterBuilder("2").Build())
                .Build())

            .WithVolume(new VolumeBuilder(Parser.SpecialVolume)
                .WithChapter(new ChapterBuilder("A.cbz").WithIsSpecial(true).WithSortOrder(Parser.SpecialVolumeNumber).Build())
                .WithChapter(new ChapterBuilder("B.cbz").WithIsSpecial(true).WithSortOrder(Parser.SpecialVolumeNumber + 1).Build())
                .Build())
            .Build();


        context.Series.Add(series);
        context.AppUser.Add(new AppUser()
        {
            UserName = "majora2007"
        });

        await context.SaveChangesAsync();

        var nextChapter = await readerService.GetNextChapterIdAsync(1, 2, 4, 1);
        Assert.Equal(-1, nextChapter);
    }

    [Fact]
    public async Task GetNextChapterIdAsync_ShouldFindNoNextChapterFromVolume()
    {
        var (unitOfWork, context, _) = await CreateDatabase();
                var readerService = Setup(unitOfWork);

       var library = new LibraryBuilder("Test Lib", LibraryType.Manga).Build();
        context.Library.Add(library);
        await context.SaveChangesAsync();

        var series = new SeriesBuilder("Test")
           .WithLibraryId(library.Id)
            .WithVolume(new VolumeBuilder("1")
                .WithChapter(new ChapterBuilder("1").Build())
                .WithChapter(new ChapterBuilder("2").Build())
                .Build())
            .Build();


        context.Series.Add(series);
        context.AppUser.Add(new AppUser()
        {
            UserName = "majora2007"
        });

        await context.SaveChangesAsync();

        var nextChapter = await readerService.GetNextChapterIdAsync(1, 1, 2, 1);
        Assert.Equal(-1, nextChapter);
    }

    [Fact]
    public async Task GetNextChapterIdAsync_ShouldFindNoNextChapterFromLastChapter_NoSpecials()
    {
        var (unitOfWork, context, _) = await CreateDatabase();
                var readerService = Setup(unitOfWork);

       var library = new LibraryBuilder("Test Lib", LibraryType.Manga).Build();
        context.Library.Add(library);
        await context.SaveChangesAsync();

        var series = new SeriesBuilder("Test")
           .WithLibraryId(library.Id)
            .WithVolume(new VolumeBuilder(Parser.LooseLeafVolume)
                .WithChapter(new ChapterBuilder("1").Build())
                .WithChapter(new ChapterBuilder("2").Build())
                .Build())
            .Build();


        context.Series.Add(series);
        context.AppUser.Add(new AppUser()
        {
            UserName = "majora2007"
        });

        await context.SaveChangesAsync();

        var nextChapter = await readerService.GetNextChapterIdAsync(1, 1, 2, 1);
        Assert.Equal(-1, nextChapter);
    }

    // This is commented out because, while valid, I can't solve how to make this pass (https://github.com/Kareadita/Kavita/issues/2099)
    [Fact]
    public async Task GetNextChapterIdAsync_ShouldFindNoNextChapterFromLastChapter_NoSpecials_FirstIsVolume()
    {
        var (unitOfWork, context, _) = await CreateDatabase();
                var readerService = Setup(unitOfWork);

       var library = new LibraryBuilder("Test Lib", LibraryType.Manga).Build();
        context.Library.Add(library);
        await context.SaveChangesAsync();

        var series = new SeriesBuilder("Test")
           .WithLibraryId(library.Id)
            .WithVolume(new VolumeBuilder(Parser.LooseLeafVolume)
                .WithChapter(new ChapterBuilder("1").Build())
                .WithChapter(new ChapterBuilder("2").Build())
                .Build())
            .WithVolume(new VolumeBuilder("1")
                .WithChapter(new ChapterBuilder(Parser.DefaultChapter).Build())
                .Build())
            .Build();


        context.Series.Add(series);
        context.AppUser.Add(new AppUser()
        {
            UserName = "majora2007"
        });

        await context.SaveChangesAsync();

        var nextChapter = await readerService.GetNextChapterIdAsync(1, 1, 2, 1);
        Assert.Equal(-1, nextChapter);
    }

    [Fact]
    public async Task GetNextChapterIdAsync_ShouldFindNoNextChapterFromLastChapter_WithSpecials()
    {
        var (unitOfWork, context, _) = await CreateDatabase();
                var readerService = Setup(unitOfWork);

       var library = new LibraryBuilder("Test Lib", LibraryType.Manga).Build();
        context.Library.Add(library);
        await context.SaveChangesAsync();

        var series = new SeriesBuilder("Test")
           .WithLibraryId(library.Id)
            .WithVolume(new VolumeBuilder(Parser.LooseLeafVolume)
                .WithChapter(new ChapterBuilder("1").Build())
                .WithChapter(new ChapterBuilder("2").Build())
                .Build())

            .WithVolume(new VolumeBuilder(Parser.SpecialVolume)
                .WithChapter(new ChapterBuilder(Parser.DefaultChapter)
                    .WithIsSpecial(true)
                    .WithSortOrder(Parser.SpecialVolumeNumber + 1)
                    .Build())
                .Build())

            .WithVolume(new VolumeBuilder("1")
                .WithChapter(new ChapterBuilder("2").Build())
                .Build())
            .Build();


        context.Series.Add(series);
        context.AppUser.Add(new AppUser()
        {
            UserName = "majora2007"
        });

        await context.SaveChangesAsync();

        var nextChapter = await readerService.GetNextChapterIdAsync(1, 2, 3, 1);
        Assert.Equal(-1, nextChapter);
    }



    [Fact]
    public async Task GetNextChapterIdAsync_ShouldMoveFromVolumeToSpecial_NoLooseLeafChapters()
    {
        var (unitOfWork, context, _) = await CreateDatabase();
                var readerService = Setup(unitOfWork);

       var library = new LibraryBuilder("Test Lib", LibraryType.Manga).Build();
        context.Library.Add(library);
        await context.SaveChangesAsync();

        var series = new SeriesBuilder("Test")
           .WithLibraryId(library.Id)
            .WithVolume(new VolumeBuilder("1")
                .WithChapter(new ChapterBuilder("1").Build())
                .WithChapter(new ChapterBuilder("2").Build())
                .Build())

            .WithVolume(new VolumeBuilder(Parser.SpecialVolume)
                .WithChapter(new ChapterBuilder("A.cbz")
                    .WithIsSpecial(true)
                    .WithSortOrder(Parser.SpecialVolumeNumber + 1)
                    .Build())
                .WithChapter(new ChapterBuilder("B.cbz")
                    .WithIsSpecial(true)
                    .WithSortOrder(Parser.SpecialVolumeNumber + 2)
                    .Build())
                .Build())
            .Build();


        context.Series.Add(series);


        context.AppUser.Add(new AppUser()
        {
            UserName = "majora2007"
        });

        await context.SaveChangesAsync();

        var nextChapter = await readerService.GetNextChapterIdAsync(1, 1, 2, 1);
        Assert.NotEqual(-1, nextChapter);
        var actualChapter = await unitOfWork.ChapterRepository.GetChapterAsync(nextChapter);
        Assert.NotNull(actualChapter);
        Assert.Equal("A.cbz", actualChapter.Range);
    }

    [Theory]
    [InlineData(true, 3, "184")]
    [InlineData(true, 2, "A.cbz")]
    [InlineData(false, 4, "185")]
    public async Task NextAndPrev_LooseLeafVolumesAndSpecials_FollowReadingOrder(bool next, int chapterId, string expectedRange)
    {
        var (unitOfWork, context, _) = await CreateDatabase();
        var readerService = Setup(unitOfWork);

        var library = new LibraryBuilder("Test Lib", LibraryType.Manga).Build();
        context.Library.Add(library);
        await context.SaveChangesAsync();

        var series = new SeriesBuilder("Test")
            .WithLibraryId(library.Id)
            .WithVolume(new VolumeBuilder(Parser.LooseLeafVolume)
                .WithChapter(new ChapterBuilder("184").Build())
                .WithChapter(new ChapterBuilder("185").Build())
                .Build())
            .WithVolume(new VolumeBuilder("21")
                .WithChapter(new ChapterBuilder(Parser.DefaultChapter).Build())
                .Build())
            .WithVolume(new VolumeBuilder(Parser.SpecialVolume)
                .WithChapter(new ChapterBuilder("A.cbz")
                    .WithIsSpecial(true)
                    .WithSortOrder(Parser.SpecialVolumeNumber + 1)
                    .WithPages(1)
                    .Build())
                .Build())
            .Build();

        context.Series.Add(series);
        context.AppUser.Add(new AppUser { UserName = "majora2007" });
        await context.SaveChangesAsync();

        var chapter = await unitOfWork.ChapterRepository.GetChapterAsync(chapterId);
        var resultId = next
            ? await readerService.GetNextChapterIdAsync(1, chapter!.VolumeId, chapterId, 1)
            : await readerService.GetPrevChapterIdAsync(1, chapter!.VolumeId, chapterId, 1);

        var actual = resultId == -1 ? null : await unitOfWork.ChapterRepository.GetChapterAsync(resultId);
        Assert.Equal(expectedRange, actual?.Range);
    }

    [Fact]
    public async Task GetContinuePoint_FullyReadAnchor_ReturnsNextEvenIfRead()
    {
        var (unitOfWork, context, _) = await CreateDatabase();
        var readerService = Setup(unitOfWork);

        var library = new LibraryBuilder("Test Lib", LibraryType.Manga).Build();
        context.Library.Add(library);
        await context.SaveChangesAsync();

        var series = new SeriesBuilder("Test")
            .WithLibraryId(library.Id)
            .WithVolume(new VolumeBuilder(Parser.LooseLeafVolume)
                .WithChapter(new ChapterBuilder("184").WithPages(1).Build())
                .WithChapter(new ChapterBuilder("185").WithPages(1).Build())
                .Build())
            .WithVolume(new VolumeBuilder("1")
                .WithChapter(new ChapterBuilder(Parser.DefaultChapter).WithPages(1).Build())
                .Build())
            .WithVolume(new VolumeBuilder("2")
                .WithChapter(new ChapterBuilder(Parser.DefaultChapter).WithPages(1).Build())
                .Build())
            .WithVolume(new VolumeBuilder(Parser.SpecialVolume)
                .WithChapter(new ChapterBuilder("Omake").WithIsSpecial(true).WithSortOrder(Parser.SpecialVolumeNumber + 1).WithPages(1).Build())
                .Build())
            .Build();

        context.Series.Add(series);
        var user = new AppUser { UserName = "majora2007", Libraries = [library] };
        context.AppUser.Add(user);
        await context.SaveChangesAsync();

        // Everything read long ago, then volume 2 read again last night
        await readerService.MarkSeriesAsRead(user, 1);
        await unitOfWork.CommitAsync();
        var longAgo = new DateTime(2025, 8, 7, 0, 0, 0, DateTimeKind.Utc);
        await AddReadingSession(context, user.Id, 1, 1, longAgo);
        await AddReadingSession(context, user.Id, 2, 1, longAgo);
        await AddReadingSession(context, user.Id, 3, 1, longAgo);
        await AddReadingSession(context, user.Id, 5, 1, longAgo);
        await AddReadingSession(context, user.Id, 4, 1, new DateTime(2026, 12, 11, 0, 0, 0, DateTimeKind.Utc));

        var continuePoint = await readerService.GetContinuePoint(1, 1);

        Assert.Equal("184", continuePoint.Range);
    }

    [Fact]
    public async Task GetContinuePoint_NewerPartlyReadLooseChapter_WinsOverOlderPartlyReadVolume()
    {
        var (unitOfWork, context, _) = await CreateDatabase();
        var readerService = Setup(unitOfWork);

        var library = new LibraryBuilder("Test Lib", LibraryType.Manga).Build();
        context.Library.Add(library);
        await context.SaveChangesAsync();

        var series = new SeriesBuilder("Test")
            .WithLibraryId(library.Id)
            .WithVolume(new VolumeBuilder("1")
                .WithChapter(new ChapterBuilder(Parser.DefaultChapter).WithPages(10).Build())
                .Build())
            .WithVolume(new VolumeBuilder("2")
                .WithChapter(new ChapterBuilder(Parser.DefaultChapter).WithPages(10).Build())
                .Build())
            .WithVolume(new VolumeBuilder(Parser.LooseLeafVolume)
                .WithChapter(new ChapterBuilder("184").WithPages(10).Build())
                .Build())
            .Build();

        context.Series.Add(series);
        context.AppUser.Add(new AppUser { UserName = "majora2007", Libraries = [library] });
        await context.SaveChangesAsync();

        foreach (var (chapterId, page) in new[] { (1, 10), (2, 4), (3, 3) })
        {
            await readerService.SaveReadingProgress(new ProgressDto
            {
                ChapterId = chapterId, PageNum = page, VolumeId = chapterId, SeriesId = 1, LibraryId = 1,
            }, 1);
        }
        await AddReadingSession(context, 1, 1, 1, new DateTime(2024, 3, 10, 0, 0, 0, DateTimeKind.Utc));
        await AddReadingSession(context, 1, 3, 1, new DateTime(2026, 12, 11, 0, 0, 0, DateTimeKind.Utc));
        await AddReadingSession(context, 1, 2, 1, new DateTime(2024, 3, 10, 0, 0, 0, DateTimeKind.Utc));

        var continuePoint = await readerService.GetContinuePoint(1, 1);

        Assert.Equal("184", continuePoint.Range);
    }

    [Fact]
    public async Task GetNextChapterIdAsync_ShouldMoveFromLooseLeafChapterToSpecial()
    {
        var (unitOfWork, context, _) = await CreateDatabase();
                var readerService = Setup(unitOfWork);

       var library = new LibraryBuilder("Test Lib", LibraryType.Manga).Build();
        context.Library.Add(library);
        await context.SaveChangesAsync();

        var series = new SeriesBuilder("Test")
           .WithLibraryId(library.Id)
            .WithVolume(new VolumeBuilder(Parser.LooseLeafVolume)
                .WithChapter(new ChapterBuilder("1").Build())
                .WithChapter(new ChapterBuilder("2").Build())
                .Build())

            .WithVolume(new VolumeBuilder(Parser.SpecialVolume)
                .WithChapter(new ChapterBuilder("A.cbz")
                    .WithIsSpecial(true)
                    .WithSortOrder(Parser.SpecialVolumeNumber + 1)
                    .WithPages(1)
                    .Build())
                .Build())
            .Build();


        context.Series.Add(series);

        context.AppUser.Add(new AppUser()
        {
            UserName = "majora2007"
        });

        await context.SaveChangesAsync();


        var nextChapter = await readerService.GetNextChapterIdAsync(1, 1, 2, 1);
        Assert.NotEqual(-1, nextChapter);
        var actualChapter = await unitOfWork.ChapterRepository.GetChapterAsync(nextChapter);
        Assert.NotNull(actualChapter);
        Assert.Equal("A.cbz", actualChapter.Range);
    }

    [Fact]
    public async Task GetNextChapterIdAsync_ShouldFindNoNextChapterFromSpecial_WithVolumeAndLooseLeafChapters()
    {
        var (unitOfWork, context, _) = await CreateDatabase();
                var readerService = Setup(unitOfWork);

       var library = new LibraryBuilder("Test Lib", LibraryType.Manga).Build();
        context.Library.Add(library);
        await context.SaveChangesAsync();

        var series = new SeriesBuilder("Test")
           .WithLibraryId(library.Id)
            .WithVolume(new VolumeBuilder(Parser.LooseLeafVolume)
                .WithChapter(new ChapterBuilder("1").Build())
                .WithChapter(new ChapterBuilder("2").Build())
                .Build())

            .WithVolume(new VolumeBuilder("1")
                .WithChapter(new ChapterBuilder(Parser.DefaultChapter).Build())
                .Build())

            .WithVolume(new VolumeBuilder(Parser.SpecialVolume)
                .WithChapter(new ChapterBuilder("A.cbz")
                    .WithIsSpecial(true)
                    .WithSortOrder(Parser.SpecialVolumeNumber + 1)
                    .WithPages(1)
                    .Build())
                .Build())
            .Build();


        context.Series.Add(series);

        context.AppUser.Add(new AppUser()
        {
            UserName = "majora2007"
        });

        await context.SaveChangesAsync();

        var nextChapter = await readerService.GetNextChapterIdAsync(1, 3, 4, 1);
        Assert.Equal(-1, nextChapter);
    }


    [Fact]
    public async Task GetNextChapterIdAsync_ShouldMoveFromSpecialToSpecial()
    {
        var (unitOfWork, context, _) = await CreateDatabase();
                var readerService = Setup(unitOfWork);

       var library = new LibraryBuilder("Test Lib", LibraryType.Manga).Build();
        context.Library.Add(library);
        await context.SaveChangesAsync();

        var series = new SeriesBuilder("Test")
           .WithLibraryId(library.Id)
            .WithVolume(new VolumeBuilder("1")
                .WithChapter(new ChapterBuilder("1").Build())
                .WithChapter(new ChapterBuilder("2").Build())
                .Build())
            .WithVolume(new VolumeBuilder(Parser.SpecialVolume)
                .WithChapter(new ChapterBuilder("A.cbz")
                    .WithIsSpecial(true)
                    .WithSortOrder(Parser.SpecialVolumeNumber + 1)
                    .Build())
                .WithChapter(new ChapterBuilder("B.cbz")
                    .WithIsSpecial(true)
                    .WithSortOrder(Parser.SpecialVolumeNumber + 2)
                    .Build())
                .Build())
            .Build();


        context.Series.Add(series);

        context.AppUser.Add(new AppUser()
        {
            UserName = "majora2007"
        });

        await context.SaveChangesAsync();


        var nextChapter = await readerService.GetNextChapterIdAsync(1, 2, 3, 1);
        Assert.NotEqual(-1, nextChapter);
        var actualChapter = await unitOfWork.ChapterRepository.GetChapterAsync(nextChapter);
        Assert.NotNull(actualChapter);
        Assert.Equal("B.cbz", actualChapter.Range);
    }

    [Fact]
    public async Task GetNextChapterIdAsync_ShouldRollIntoNextVolume_WhenAllVolumesHaveAChapterToo()
    {
        var (unitOfWork, context, _) = await CreateDatabase();
                var readerService = Setup(unitOfWork);

       var library = new LibraryBuilder("Test Lib", LibraryType.Manga).Build();
        context.Library.Add(library);
        await context.SaveChangesAsync();

        var series = new SeriesBuilder("Test")
           .WithLibraryId(library.Id)
            .WithVolume(new VolumeBuilder("1")
                .WithChapter(new ChapterBuilder("12").Build())
                .Build())

            .WithVolume(new VolumeBuilder("2")
                .WithChapter(new ChapterBuilder("12").Build())
                .Build())
            .Build();


        context.Series.Add(series);

        var user = new AppUserBuilder("majora2007", "fake").Build();

        context.AppUser.Add(user);

        await context.SaveChangesAsync();

        await readerService.MarkChaptersAsRead(user, 1, new List<Chapter>()
        {
            series.Volumes[0].Chapters[0]
        });

        var nextChapter = await readerService.GetNextChapterIdAsync(1, 1, 1, 1);
        var actualChapter = await unitOfWork.ChapterRepository.GetChapterAsync(nextChapter, ChapterIncludes.Volumes);
        Assert.Equal(2, actualChapter.Volume.MinNumber);
    }

    #endregion

    #region GetPrevChapterIdAsync

    [Fact]
    public async Task GetPrevChapterIdAsync_ShouldGetPrevVolume()
    {
        // V1 -> V2
        var (unitOfWork, context, _) = await CreateDatabase();
                var readerService = Setup(unitOfWork);

       var library = new LibraryBuilder("Test Lib", LibraryType.Manga).Build();
        context.Library.Add(library);
        await context.SaveChangesAsync();

        var series = new SeriesBuilder("Test")
           .WithLibraryId(library.Id)
            .WithVolume(new VolumeBuilder("1")
                .WithChapter(new ChapterBuilder("1").Build())
                .WithChapter(new ChapterBuilder("2").Build())
                .Build())

            .WithVolume(new VolumeBuilder("2")
                .WithChapter(new ChapterBuilder("21").Build())
                .WithChapter(new ChapterBuilder("22").Build())
                .Build())

            .WithVolume(new VolumeBuilder("3")
                .WithChapter(new ChapterBuilder("31").Build())
                .WithChapter(new ChapterBuilder("32").Build())
                .Build())
            .Build();


        context.Series.Add(series);

        context.AppUser.Add(new AppUser()
        {
            UserName = "majora2007"
        });

        await context.SaveChangesAsync();



        var prevChapter = await readerService.GetPrevChapterIdAsync(1, 1, 2, 1);
        var actualChapter = await unitOfWork.ChapterRepository.GetChapterAsync(prevChapter);
        Assert.NotNull(actualChapter);
        Assert.Equal("1", actualChapter.Range);
    }

    [Fact]
    public async Task GetPrevChapterIdAsync_ShouldGetPrevVolume_WithFloatVolume()
    {
        // V1 -> V2
        var (unitOfWork, context, _) = await CreateDatabase();
                var readerService = Setup(unitOfWork);

       var library = new LibraryBuilder("Test Lib", LibraryType.Manga).Build();
        context.Library.Add(library);
        await context.SaveChangesAsync();

        var series = new SeriesBuilder("Test")
           .WithLibraryId(library.Id)
            .WithVolume(new VolumeBuilder("1")
                .WithChapter(new ChapterBuilder("1").Build())
                .WithChapter(new ChapterBuilder("2").Build())
                .Build())

            .WithVolume(new VolumeBuilder("1.5")
                .WithChapter(new ChapterBuilder("21").Build())
                .WithChapter(new ChapterBuilder("22").Build())
                .Build())

            .WithVolume(new VolumeBuilder("3")
                .WithChapter(new ChapterBuilder("31").Build())
                .WithChapter(new ChapterBuilder("32").Build())
                .Build())
            .Build();

        context.Series.Add(series);
        context.AppUser.Add(new AppUser()
        {
            UserName = "majora2007"
        });

        await context.SaveChangesAsync();



        var prevChapter = await readerService.GetPrevChapterIdAsync(1, 3, 5, 1);
        var actualChapter = await unitOfWork.ChapterRepository.GetChapterAsync(prevChapter);
        Assert.NotNull(actualChapter);
        Assert.Equal("22", actualChapter.Range);
    }

    [Fact]
    public async Task GetPrevChapterIdAsync_ShouldGetPrevVolume_2()
    {
        var (unitOfWork, context, _) = await CreateDatabase();
                var readerService = Setup(unitOfWork);

       var library = new LibraryBuilder("Test Lib", LibraryType.Manga).Build();
        context.Library.Add(library);
        await context.SaveChangesAsync();

        var series = new SeriesBuilder("Test")
           .WithLibraryId(library.Id)
            .WithVolume(new VolumeBuilder(Parser.LooseLeafVolume)
                .WithChapter(new ChapterBuilder("40").WithPages(1).Build())
                .WithChapter(new ChapterBuilder("50").WithPages(1).Build())
                .WithChapter(new ChapterBuilder("60").WithPages(1).Build())
                .Build())

            .WithVolume(new VolumeBuilder(Parser.SpecialVolume)
                .WithChapter(new ChapterBuilder("Some Special Title")
                    .WithIsSpecial(true)
                    .WithSortOrder(Parser.SpecialVolumeNumber + 1)
                    .WithPages(1)
                    .Build())
                .Build())

            .WithVolume(new VolumeBuilder("1997")
                .WithChapter(new ChapterBuilder("1").WithPages(1).Build())
                .Build())

            .WithVolume(new VolumeBuilder("2001")
                .WithChapter(new ChapterBuilder("21").WithPages(1).Build())
                .Build())

            .WithVolume(new VolumeBuilder("2005")
                .WithChapter(new ChapterBuilder("31").WithPages(1).Build())
                .Build())
            .Build();

        context.Series.Add(series);
        context.AppUser.Add(new AppUser()
        {
            UserName = "majora2007"
        });

        await context.SaveChangesAsync();



        // prevChapter should be id from ch.21 from volume 2001
        var prevChapter = await readerService.GetPrevChapterIdAsync(1, 5, 7, 1);

        var actualChapter = await unitOfWork.ChapterRepository.GetChapterAsync(prevChapter);
        Assert.NotNull(actualChapter);
        Assert.Equal("21", actualChapter.Range);
    }

    [Fact]
    public async Task GetPrevChapterIdAsync_ShouldRollIntoPrevVolume()
    {
        var (unitOfWork, context, _) = await CreateDatabase();
                var readerService = Setup(unitOfWork);

       var library = new LibraryBuilder("Test Lib", LibraryType.Manga).Build();
        context.Library.Add(library);
        await context.SaveChangesAsync();

        var series = new SeriesBuilder("Test")
           .WithLibraryId(library.Id)
            .WithVolume(new VolumeBuilder("1")
                .WithChapter(new ChapterBuilder("1").WithPages(1).Build())
                .WithChapter(new ChapterBuilder("2").WithPages(1).Build())
                .Build())

            .WithVolume(new VolumeBuilder("2")
                .WithChapter(new ChapterBuilder("21").WithPages(1).Build())
                .WithChapter(new ChapterBuilder("22").WithPages(1).Build())
                .Build())

            .WithVolume(new VolumeBuilder("3")
                .WithChapter(new ChapterBuilder("31").WithPages(1).Build())
                .WithChapter(new ChapterBuilder("32").WithPages(1).Build())
                .Build())
            .Build();


        context.Series.Add(series);

        context.AppUser.Add(new AppUser()
        {
            UserName = "majora2007"
        });

        await context.SaveChangesAsync();




        var prevChapter = await readerService.GetPrevChapterIdAsync(1, 2, 3, 1);
        var actualChapter = await unitOfWork.ChapterRepository.GetChapterAsync(prevChapter);
        Assert.NotNull(actualChapter);
        Assert.Equal("2", actualChapter.Range);
    }

    [Fact]
    public async Task GetPrevChapterIdAsync_ShouldMoveFromSpecialToVolume()
    {
        var (unitOfWork, context, _) = await CreateDatabase();
                var readerService = Setup(unitOfWork);

       var library = new LibraryBuilder("Test Lib", LibraryType.Manga).Build();
        context.Library.Add(library);
        await context.SaveChangesAsync();

        var series = new SeriesBuilder("Test")
           .WithLibraryId(library.Id)
            .WithVolume(new VolumeBuilder("1")
                .WithChapter(new ChapterBuilder("1").Build())
                .WithChapter(new ChapterBuilder("2").Build())
                .Build())

            .WithVolume(new VolumeBuilder(Parser.SpecialVolume)
                .WithChapter(new ChapterBuilder("A.cbz").WithIsSpecial(true).WithSortOrder(Parser.SpecialVolumeNumber + 1).Build())
                .WithChapter(new ChapterBuilder("B.cbz").WithIsSpecial(true).WithSortOrder(Parser.SpecialVolumeNumber + 2).Build())
                .Build())
            .Build();


        context.Series.Add(series);

        context.AppUser.Add(new AppUser()
        {
            UserName = "majora2007"
        });

        await context.SaveChangesAsync();




        var prevChapter = await readerService.GetPrevChapterIdAsync(1, 2, 3, 1);
        Assert.Equal(2, prevChapter);
        var actualChapter = await unitOfWork.ChapterRepository.GetChapterAsync(prevChapter);
        Assert.NotNull(actualChapter);
        Assert.Equal("2", actualChapter.Range);
    }

    [Fact]
    public async Task GetPrevChapterIdAsync_ShouldFindNoPrevChapterFromVolume()
    {
        var (unitOfWork, context, _) = await CreateDatabase();
        var readerService = Setup(unitOfWork);

        var library = new LibraryBuilder("Test Lib", LibraryType.Manga).Build();
        context.Library.Add(library);
        await context.SaveChangesAsync();

        var series = new SeriesBuilder("Test")
            .WithLibraryId(library.Id)
            .WithVolume(new VolumeBuilder("1")
                .WithChapter(new ChapterBuilder("1").Build())
                .WithChapter(new ChapterBuilder("2").Build())
                .Build())
            .Build();

        context.Series.Add(series);

        context.AppUser.Add(new AppUser()
        {
            UserName = "majora2007"
        });

        await context.SaveChangesAsync();


        var prevChapter = await readerService.GetPrevChapterIdAsync(1, 1, 1, 1);
        Assert.Equal(-1, prevChapter);
    }

    [Fact]
    public async Task GetPrevChapterIdAsync_ShouldFindNoPrevChapterFromVolumeWithZeroChapter()
    {
        var (unitOfWork, context, _) = await CreateDatabase();
        var readerService = Setup(unitOfWork);

        var library = new LibraryBuilder("Test Lib", LibraryType.Manga).Build();
        context.Library.Add(library);
        await context.SaveChangesAsync();

        var series = new SeriesBuilder("Test")
            .WithVolume(new VolumeBuilder("1")
                .WithChapter(new ChapterBuilder(Parser.DefaultChapter).Build())
                .Build())
            .WithLibraryId(library.Id)
            .Build();

        context.Series.Add(series);

        context.AppUser.Add(new AppUser()
        {
            UserName = "majora2007"
        });

        await context.SaveChangesAsync();




        var prevChapter = await readerService.GetPrevChapterIdAsync(1, 1, 1, 1);
        Assert.Equal(-1, prevChapter);
    }

    [Fact]
    public async Task GetPrevChapterIdAsync_ShouldFindNoPrevChapterFromVolumeWithZeroChapterAndHasNormalChapters()
    {
        var (unitOfWork, context, _) = await CreateDatabase();
        var readerService = Setup(unitOfWork);

        var library = new LibraryBuilder("Test Lib", LibraryType.Manga).Build();
        context.Library.Add(library);
        await context.SaveChangesAsync();

        var series = new SeriesBuilder("Test")
            .WithVolume(new VolumeBuilder(Parser.LooseLeafVolume)
                .WithChapter(new ChapterBuilder("1").Build())
                .WithChapter(new ChapterBuilder("2").Build())
                .Build())

            .WithVolume(new VolumeBuilder("1")
                .WithChapter(new ChapterBuilder(Parser.DefaultChapter).Build())
                .Build())
            .WithLibraryId(library.Id)
            .Build();

        context.Series.Add(series);

        context.AppUser.Add(new AppUser()
        {
            UserName = "majora2007"
        });

        await context.SaveChangesAsync();

        var prevChapter = await readerService.GetPrevChapterIdAsync(1, 2, 3, 1);
        Assert.Equal(-1, prevChapter);
    }

    [Fact]
    public async Task GetPrevChapterIdAsync_ShouldFindNoPrevChapterFromVolumeWithZeroChapterAndHasNormalChapters2()
    {
        var (unitOfWork, context, _) = await CreateDatabase();
        var readerService = Setup(unitOfWork);

        var library = new LibraryBuilder("Test Lib", LibraryType.Manga).Build();
        context.Library.Add(library);
        await context.SaveChangesAsync();

        var series = new SeriesBuilder("Test")
            .WithVolume(new VolumeBuilder(Parser.LooseLeafVolume)
                .WithChapter(new ChapterBuilder("5").Build())
                .WithChapter(new ChapterBuilder("6").Build())
                .WithChapter(new ChapterBuilder("7").Build())
                .Build())

            .WithVolume(new VolumeBuilder("1")
                .WithChapter(new ChapterBuilder("1").Build())
                .WithChapter(new ChapterBuilder("2").Build())
                .Build())

            .WithVolume(new VolumeBuilder("2")
                .WithChapter(new ChapterBuilder("3").Build())
                .WithChapter(new ChapterBuilder("4").Build())
                .Build())
            .WithLibraryId(library.Id)
            .Build();

        context.Series.Add(series);


        context.AppUser.Add(new AppUser()
        {
            UserName = "majora2007"
        });

        await context.SaveChangesAsync();



        var prevChapter = await readerService.GetPrevChapterIdAsync(1, 2,5, 1);
        var chapterInfoDto = await unitOfWork.ChapterRepository.GetChapterInfoDtoAsync(prevChapter);
        Assert.Equal(1, chapterInfoDto.ChapterNumber.AsFloat());

        // This is first chapter of first volume
        prevChapter = await readerService.GetPrevChapterIdAsync(1, 2,4, 1);
        Assert.Equal(-1, prevChapter);
    }

    [Fact]
    public async Task GetPrevChapterIdAsync_ShouldFindNoPrevChapterFromChapter()
    {
        var (unitOfWork, context, _) = await CreateDatabase();
        var readerService = Setup(unitOfWork);

        var library = new LibraryBuilder("Test Lib", LibraryType.Manga).Build();
        context.Library.Add(library);
        await context.SaveChangesAsync();

        var series = new SeriesBuilder("Test")
            .WithVolume(new VolumeBuilder(Parser.LooseLeafVolume)
                .WithChapter(new ChapterBuilder("1").Build())
                .WithChapter(new ChapterBuilder("2").Build())
                .Build())
            .WithLibraryId(library.Id)
            .Build();

        context.Series.Add(series);

        context.AppUser.Add(new AppUser()
        {
            UserName = "majora2007"
        });

        await context.SaveChangesAsync();




        var prevChapter = await readerService.GetPrevChapterIdAsync(1, 1, 1, 1);
        Assert.Equal(-1, prevChapter);
    }

    [Fact]
    public async Task GetPrevChapterIdAsync_ShouldMoveFromSpecialToSpecial()
    {
        var (unitOfWork, context, _) = await CreateDatabase();
        var readerService = Setup(unitOfWork);

        var library = new LibraryBuilder("Test Lib", LibraryType.Manga).Build();
        context.Library.Add(library);
        await context.SaveChangesAsync();

        var series = new SeriesBuilder("Test")
            .WithVolume(new VolumeBuilder("1")
                .WithChapter(new ChapterBuilder("1").Build())
                .WithChapter(new ChapterBuilder("2").Build())
                .Build())
            .WithVolume(new VolumeBuilder(Parser.SpecialVolume)
                .WithChapter(new ChapterBuilder("A.cbz")
                    .WithIsSpecial(true)
                    .WithSortOrder(Parser.SpecialVolumeNumber + 1)
                    .Build())
                .WithChapter(new ChapterBuilder("B.cbz")
                    .WithIsSpecial(true)
                    .WithSortOrder(Parser.SpecialVolumeNumber + 2)
                    .Build())
                .Build())
            .WithLibraryId(library.Id)
            .Build();


        context.Series.Add(series);


        context.AppUser.Add(new AppUser()
        {
            UserName = "majora2007"
        });

        await context.SaveChangesAsync();




        var prevChapter = await readerService.GetPrevChapterIdAsync(1, 2, 4, 1);
        Assert.NotEqual(-1, prevChapter);
        var actualChapter = await unitOfWork.ChapterRepository.GetChapterAsync(prevChapter);
        Assert.NotNull(actualChapter);
        Assert.Equal("A.cbz", actualChapter.Range);
    }

    [Fact]
    public async Task GetPrevChapterIdAsync_ShouldMoveFromChapterToVolume()
    {
        var (unitOfWork, context, _) = await CreateDatabase();
        var readerService = Setup(unitOfWork);

        var library = new LibraryBuilder("Test Lib", LibraryType.Manga).Build();
        context.Library.Add(library);
        await context.SaveChangesAsync();

        var series = new SeriesBuilder("Test")
            .WithVolume(new VolumeBuilder(Parser.LooseLeafVolume)
                .WithChapter(new ChapterBuilder("1").Build())
                .WithChapter(new ChapterBuilder("2").Build())
                .Build())
            .WithVolume(new VolumeBuilder("1")
                .WithChapter(new ChapterBuilder("21").Build())
                .WithChapter(new ChapterBuilder("22").Build())
                .Build())
            .WithLibraryId(library.Id)
            .Build();


        context.Series.Add(series);

        context.AppUser.Add(new AppUser()
        {
            UserName = "majora2007"
        });

        await context.SaveChangesAsync();

        var prevChapter = await readerService.GetPrevChapterIdAsync(1, 1, 1, 1);
        Assert.NotEqual(-1, prevChapter);
        var actualChapter = await unitOfWork.ChapterRepository.GetChapterAsync(prevChapter);
        Assert.NotNull(actualChapter);
        Assert.Equal("22", actualChapter.Range);
    }

    [Fact]
    public async Task GetPrevChapterIdAsync_ShouldRollIntoPrevVolume_WhenAllVolumesHaveAChapterToo()
    {
        var (unitOfWork, context, _) = await CreateDatabase();
        var readerService = Setup(unitOfWork);

        var library = new LibraryBuilder("Test Lib", LibraryType.Manga).Build();
        context.Library.Add(library);
        await context.SaveChangesAsync();

        var series = new SeriesBuilder("Test")
            .WithVolume(new VolumeBuilder("1")
                .WithChapter(new ChapterBuilder("12").Build())
                .Build())

            .WithVolume(new VolumeBuilder("2")
                .WithChapter(new ChapterBuilder("12").Build())
                .Build())
            .WithLibraryId(library.Id)
            .Build();

        context.Series.Add(series);

        var user = new AppUserBuilder("majora2007", "fake").Build();

        context.AppUser.Add(user);

        await context.SaveChangesAsync();

        var nextChapter = await readerService.GetPrevChapterIdAsync(1, 2, 2, 1);
        var actualChapter = await unitOfWork.ChapterRepository.GetChapterAsync(nextChapter, ChapterIncludes.Volumes);
        Assert.Equal(1, actualChapter.Volume.MinNumber);
    }

    #endregion

    #region GetContinuePoint

    [Fact]
    public async Task GetContinuePoint_ShouldReturnFirstVolume_NoProgress()
    {
        var (unitOfWork, context, _) = await CreateDatabase();
        var readerService = Setup(unitOfWork);

        var library = new LibraryBuilder("Test Lib", LibraryType.Manga).Build();
        context.Library.Add(library);
        await context.SaveChangesAsync();

        var series = new SeriesBuilder("Test")
            .WithVolume(new VolumeBuilder(Parser.LooseLeafVolume)
                .WithChapter(new ChapterBuilder("95").Build())
                .WithChapter(new ChapterBuilder("96").Build())
                .Build())
            .WithVolume(new VolumeBuilder("1")
                .WithChapter(new ChapterBuilder("1").Build())
                .WithChapter(new ChapterBuilder("2").Build())
                .Build())
            .WithVolume(new VolumeBuilder("2")
                .WithChapter(new ChapterBuilder("21").Build())
                .WithChapter(new ChapterBuilder("22").Build())
                .Build())
            .WithVolume(new VolumeBuilder("3")
                .WithChapter(new ChapterBuilder("31").Build())
                .WithChapter(new ChapterBuilder("32").Build())
                .Build())
            .WithLibraryId(library.Id)
            .Build();


        context.Series.Add(series);


        context.AppUser.Add(new AppUser()
        {
            UserName = "majora2007"
        });

        await context.SaveChangesAsync();




        var nextChapter = await readerService.GetContinuePoint(1, 1);

        Assert.Equal("1", nextChapter.Range);
    }

    [Fact]
    public async Task GetContinuePoint_ShouldReturnFirstVolume_WhenFirstVolumeIsAlsoTaggedAsChapter1_WithProgress()
    {
        var (unitOfWork, context, _) = await CreateDatabase();
        var readerService = Setup(unitOfWork);
        var library = new LibraryBuilder("Test Lib", LibraryType.Manga).Build();
        context.Library.Add(library);
        await context.SaveChangesAsync();

        var series = new SeriesBuilder("Test")
            .WithVolume(new VolumeBuilder("1")
                .WithChapter(new ChapterBuilder("1").WithPages(3).Build())
                .Build())
            .WithVolume(new VolumeBuilder("2")
                .WithChapter(new ChapterBuilder(Parser.DefaultChapter).WithPages(1).Build())
                .Build())
            .WithPages(4)
            .WithLibraryId(library.Id)
            .Build();

        context.Series.Add(series);

        context.AppUser.Add(new AppUser()
        {
            UserName = "majora2007",
            Libraries = [library]
        });

        await context.SaveChangesAsync();




        await readerService.SaveReadingProgress(new ProgressDto()
        {
            PageNum = 2,
            ChapterId = 1,
            SeriesId = 1,
            VolumeId = 1,
            LibraryId = 1,
        }, 1);
        var nextChapter = await readerService.GetContinuePoint(1, 1);

        Assert.Equal("1", nextChapter.Range);
    }

    [Fact]
    public async Task GetContinuePoint_ShouldReturnFirstVolume_WhenFirstVolumeIsAlsoTaggedAsChapter1Through11_WithProgress()
    {
        var (unitOfWork, context, _) = await CreateDatabase();
        var readerService = Setup(unitOfWork);

        var library = new LibraryBuilder("Test Lib", LibraryType.Manga).Build();
        context.Library.Add(library);
        await context.SaveChangesAsync();

        var series = new SeriesBuilder("Test")
            .WithVolume(new VolumeBuilder("1")
                .WithChapter(new ChapterBuilder("1", "1-11").WithPages(3).Build())
                .Build())
            .WithVolume(new VolumeBuilder("2")
                .WithChapter(new ChapterBuilder(Parser.DefaultChapter).WithPages(1).Build())
                .Build())
            .WithPages(4)
            .WithLibraryId(library.Id)
            .Build();


        context.Series.Add(series);

        context.AppUser.Add(new AppUser()
        {
            UserName = "majora2007",
            Libraries = [library]
        });

        await context.SaveChangesAsync();




        await readerService.SaveReadingProgress(new ProgressDto()
        {
            PageNum = 2,
            ChapterId = 1,
            SeriesId = 1,
            VolumeId = 1,
            LibraryId = 1,
        }, 1);
        var nextChapter = await readerService.GetContinuePoint(1, 1);

        Assert.Equal("1-11", nextChapter.Range);
    }

    [Fact]
    public async Task GetContinuePoint_ShouldReturnFirstNonSpecial()
    {
        var (unitOfWork, context, _) = await CreateDatabase();
        var readerService = Setup(unitOfWork);

        var library = new LibraryBuilder("Test Lib", LibraryType.Manga).Build();
        context.Library.Add(library);
        await context.SaveChangesAsync();

        var series = new SeriesBuilder("Test")
            .WithVolume(new VolumeBuilder("1")
                .WithChapter(new ChapterBuilder("1").WithPages(1).Build())
                .WithChapter(new ChapterBuilder("2").WithPages(1).Build())
                .Build())

            .WithVolume(new VolumeBuilder("2")
                .WithChapter(new ChapterBuilder("21").WithPages(1).Build())
                .WithChapter(new ChapterBuilder("22").WithPages(1).Build())
                .Build())
            .WithVolume(new VolumeBuilder("3")
                .WithChapter(new ChapterBuilder("31").WithPages(1).Build())
                .WithChapter(new ChapterBuilder("32").WithPages(1).Build())
                .Build())
            .WithLibraryId(library.Id)
            .Build();


        context.Series.Add(series);

        context.AppUser.Add(new AppUser()
        {
            UserName = "majora2007",
            Libraries = [library]
        });

        await context.SaveChangesAsync();




        // Save progress on first volume chapters and 1st of second volume
        await readerService.SaveReadingProgress(new ProgressDto()
        {
            PageNum = 1,
            ChapterId = 1,
            SeriesId = 1,
            VolumeId = 1,
            LibraryId = 1,
        }, 1);
        await readerService.SaveReadingProgress(new ProgressDto()
        {
            PageNum = 1,
            ChapterId = 2,
            SeriesId = 1,
            VolumeId = 1,
            LibraryId = 1,
        }, 1);
        await readerService.SaveReadingProgress(new ProgressDto()
        {
            PageNum = 1,
            ChapterId = 3,
            SeriesId = 1,
            VolumeId = 2,
            LibraryId = 1,
        }, 1);

        await context.SaveChangesAsync();

        var nextChapter = await readerService.GetContinuePoint(1, 1);

        Assert.Equal("22", nextChapter.Range);


    }

    [Fact]
    public async Task GetContinuePoint_ShouldReturnFirstNonSpecial2()
    {
        var (unitOfWork, context, _) = await CreateDatabase();
        var readerService = Setup(unitOfWork);

        var library = new LibraryBuilder("Test Lib", LibraryType.Manga).Build();
        context.Library.Add(library);
        await context.SaveChangesAsync();

        var series = new SeriesBuilder("Test")
            // Loose chapters
            .WithVolume(new VolumeBuilder(Parser.LooseLeafVolume)
                .WithChapter(new ChapterBuilder("45").WithPages(1).Build())
                .WithChapter(new ChapterBuilder("46").WithPages(1).Build())
                .WithChapter(new ChapterBuilder("47").WithPages(1).Build())
                .WithChapter(new ChapterBuilder("48").WithPages(1).Build())
                .Build())
            .WithVolume(new VolumeBuilder(Parser.SpecialVolume)
                .WithChapter(new ChapterBuilder("Some Special Title")
                    .WithSortOrder(Parser.SpecialVolumeNumber + 1)
                    .WithIsSpecial(true).WithPages(1)
                    .Build())
                .Build())
            // One file volume
            .WithVolume(new VolumeBuilder("1")
                .WithChapter(new ChapterBuilder(Parser.DefaultChapter).WithPages(1).Build()) // Read
                .Build())
            // Chapter-based volume
            .WithVolume(new VolumeBuilder("2")
                .WithChapter(new ChapterBuilder("21").WithPages(1).Build()) // Read
                .WithChapter(new ChapterBuilder("22").WithPages(1).Build())
                .Build())
            // Chapter-based volume
            .WithVolume(new VolumeBuilder("3")
                .WithChapter(new ChapterBuilder("31").WithPages(1).Build())
                .WithChapter(new ChapterBuilder("32").WithPages(1).Build())
                .Build())
            .WithLibraryId(library.Id)
            .Build();

        context.Series.Add(series);

        context.AppUser.Add(new AppUser()
        {
            UserName = "majora2007",
            Libraries = [library]
        });

        await context.SaveChangesAsync();



        // Save progress on first volume and 1st chapter of second volume
        await readerService.SaveReadingProgress(new ProgressDto()
        {
            PageNum = 1,
            ChapterId = 6, // Chapter 0 volume 1 id
            SeriesId = 1,
            VolumeId = 2, // Volume 1 id
            LibraryId = 1,
        }, 1);


        await readerService.SaveReadingProgress(new ProgressDto()
        {
            PageNum = 1,
            ChapterId = 7, // Chapter 21 volume 2 id
            SeriesId = 1,
            VolumeId = 3, // Volume 2 id
            LibraryId = 1,
        }, 1);

        await context.SaveChangesAsync();

        var nextChapter = await readerService.GetContinuePoint(1, 1);

        Assert.Equal("22", nextChapter.Range);


    }


    [Fact]
    public async Task GetContinuePoint_ShouldReturnFirstChapter_WhenHasSpecial()
    {
        var (unitOfWork, context, _) = await CreateDatabase();
        var readerService = Setup(unitOfWork);

        var library = new LibraryBuilder("Test Lib", LibraryType.Manga).Build();
        context.Library.Add(library);
        await context.SaveChangesAsync();

        var series = new SeriesBuilder("Test")
            // Loose chapters
            .WithVolume(new VolumeBuilder(Parser.LooseLeafVolume)
                .WithChapter(new ChapterBuilder("1").WithPages(1).Build())
                .WithChapter(new ChapterBuilder("2").WithPages(1).Build())
                .Build())
            .WithVolume(new VolumeBuilder(Parser.SpecialVolume)
                .WithChapter(new ChapterBuilder("Prologue").WithIsSpecial(true).WithSortOrder(Parser.SpecialVolumeNumber + 1).WithPages(1).Build())
                .Build())
            .WithLibraryId(library.Id)
            .Build();


        context.Series.Add(series);

        context.AppUser.Add(new AppUser()
        {
            UserName = "majora2007"
        });

        await context.SaveChangesAsync();

        var nextChapter = await readerService.GetContinuePoint(1, 1);

        Assert.Equal("1", nextChapter.Range);
    }

    [Fact]
    public async Task GetContinuePoint_ShouldReturnFirstVolume_WhenHasSpecial_LightNovel()
    {
        var (unitOfWork, context, _) = await CreateDatabase();
        var readerService = Setup(unitOfWork);

        var library = new LibraryBuilder("Test Lib", LibraryType.LightNovel).Build();
        context.Library.Add(library);
        await context.SaveChangesAsync();

        var series = new SeriesBuilder("Test")
            // Loose chapters
            .WithVolume(new VolumeBuilder("1")
                .WithChapter(new ChapterBuilder(Parser.DefaultChapter)
                    .WithSortOrder(Parser.DefaultChapterNumber).WithPages(1).Build())
                .Build())
            .WithVolume(new VolumeBuilder("2")
                .WithChapter(new ChapterBuilder(Parser.DefaultChapter)
                    .WithSortOrder(Parser.DefaultChapterNumber).WithPages(1).Build())
                .Build())
            .WithVolume(new VolumeBuilder("12")
                .WithChapter(new ChapterBuilder(Parser.DefaultChapter)
                    .WithSortOrder(Parser.DefaultChapterNumber).WithPages(1).Build())
                .Build())
            .WithVolume(new VolumeBuilder("99.9")
                .WithChapter(new ChapterBuilder(Parser.DefaultChapter)
                    .WithSortOrder(Parser.DefaultChapterNumber).WithPages(1).Build())
                .Build())
            .WithVolume(new VolumeBuilder(Parser.SpecialVolume)
                .WithChapter(new ChapterBuilder(Parser.DefaultChapter, "Short Stories").WithIsSpecial(true)
                    .WithSortOrder(0).WithPages(1).Build())
                .Build())
            .WithLibraryId(library.Id)
            .Build();


        context.Series.Add(series);

        context.AppUser.Add(new AppUser()
        {
            UserName = "majora2007"
        });

        await context.SaveChangesAsync();

        var nextChapter = await readerService.GetContinuePoint(1, 1);
        var volume = await context.Volume.FirstOrDefaultAsync(v => v.Id == nextChapter.VolumeId);

        Assert.Equal(1f, volume.MinNumber);
    }

    [Fact]
    public async Task GetContinuePoint_ShouldReturnFirstSpecial()
    {
        var (unitOfWork, context, _) = await CreateDatabase();
        var readerService = Setup(unitOfWork);

        var library = new LibraryBuilder("Test Lib", LibraryType.Manga).Build();
        context.Library.Add(library);
        await context.SaveChangesAsync();

        var series = new SeriesBuilder("Test")
            .WithVolume(new VolumeBuilder("1")
                .WithChapter(new ChapterBuilder("1").WithPages(1).Build())
                .WithChapter(new ChapterBuilder("2").WithPages(1).Build())
                .Build())
            .WithVolume(new VolumeBuilder("2")
                .WithChapter(new ChapterBuilder("21").WithPages(1).Build())
                .Build())
            .WithVolume(new VolumeBuilder(Parser.LooseLeafVolume)
                .WithChapter(new ChapterBuilder("31").WithPages(1).Build())
                .WithChapter(new ChapterBuilder("32").WithPages(1).Build())
                .Build())
            .WithLibraryId(library.Id)
            .Build();

        context.Series.Add(series);

        context.AppUser.Add(new AppUser()
        {
            UserName = "majora2007",
            Libraries = [library]
        });

        await context.SaveChangesAsync();




        // Save progress on first volume chapters and 1st of second volume
        await readerService.SaveReadingProgress(new ProgressDto()
        {
            PageNum = 1,
            ChapterId = 1,
            SeriesId = 1,
            VolumeId = 1,
            LibraryId = 1,
        }, 1);
        await readerService.SaveReadingProgress(new ProgressDto()
        {
            PageNum = 1,
            ChapterId = 2,
            SeriesId = 1,
            VolumeId = 1,
            LibraryId = 1,
        }, 1);
        await readerService.SaveReadingProgress(new ProgressDto()
        {
            PageNum = 1,
            ChapterId = 3,
            SeriesId = 1,
            VolumeId = 2,
            LibraryId = 1,
        }, 1);

        await context.SaveChangesAsync();

        var nextChapter = await readerService.GetContinuePoint(1, 1);

        Assert.Equal("31", nextChapter.Range);
    }

    [Fact]
    public async Task GetContinuePoint_ShouldReturnFirstChapter_WhenNonRead_LooseLeafChaptersAndVolumes()
    {
        var (unitOfWork, context, _) = await CreateDatabase();
        var readerService = Setup(unitOfWork);

        var library = new LibraryBuilder("Test Lib", LibraryType.Manga).Build();
        context.Library.Add(library);
        await context.SaveChangesAsync();

        var series = new SeriesBuilder("Test")
            .WithVolume(new VolumeBuilder(Parser.LooseLeafVolume)
                .WithChapter(new ChapterBuilder("230").WithPages(1).Build())
                .WithChapter(new ChapterBuilder("231").WithPages(1).Build())
                .Build())

            .WithVolume(new VolumeBuilder("1")
                .WithChapter(new ChapterBuilder("1").WithPages(1).Build())
                .WithChapter(new ChapterBuilder("2").WithPages(1).Build())
                .Build())
            .WithVolume(new VolumeBuilder("2")
                .WithChapter(new ChapterBuilder("21").WithPages(1).Build())
                .Build())
            .WithLibraryId(library.Id)
            .Build();


        context.Series.Add(series);


        context.AppUser.Add(new AppUser()
        {
            UserName = "majora2007"
        });

        await context.SaveChangesAsync();


        var nextChapter = await readerService.GetContinuePoint(1, 1);

        Assert.Equal("1", nextChapter.Range);
    }

    [Fact]
    public async Task GetContinuePoint_ShouldReturnLooseChapter_WhenAllVolumesRead_HasSpecialAndLooseChapters_Unread()
    {
        var (unitOfWork, context, _) = await CreateDatabase();
        var readerService = Setup(unitOfWork);

        var library = new LibraryBuilder("Test Lib", LibraryType.Manga).Build();
        context.Library.Add(library);
        await context.SaveChangesAsync();

        var series = new SeriesBuilder("Test")
            .WithLibraryId(library.Id)
            .WithVolume(new VolumeBuilder(Parser.LooseLeafVolume)
                .WithChapter(new ChapterBuilder("100").WithPages(1).Build())
                .WithChapter(new ChapterBuilder("101").WithPages(1).Build())
                .Build())
            .WithVolume(new VolumeBuilder(Parser.SpecialVolume)
                .WithChapter(new ChapterBuilder("Christmas Eve").WithIsSpecial(true).WithSortOrder(Parser.SpecialVolumeNumber + 1).WithPages(1).Build())
                .Build())

            .WithVolume(new VolumeBuilder("1")
                .WithChapter(new ChapterBuilder(Parser.DefaultChapter).WithPages(1).Build())
                .Build())
            .WithVolume(new VolumeBuilder("2")
                .WithChapter(new ChapterBuilder(Parser.DefaultChapter).WithPages(1).Build())
                .Build())
            .Build();

        context.Series.Add(series);

        var user = new AppUser()
        {
            UserName = "majora2007",
            Libraries = [library]
        };
        context.AppUser.Add(user);

        await context.SaveChangesAsync();

        // Mark everything but chapter 101 as read
        await readerService.MarkSeriesAsRead(user, 1);
        await unitOfWork.CommitAsync();

        // Unmark last chapter as read
        var vol = await unitOfWork.VolumeRepository.GetVolumeByIdAsync(1);
        foreach (var chapt in vol.Chapters)
        {
            await readerService.SaveReadingProgress(new ProgressDto()
            {
                PageNum = 0,
                ChapterId = chapt.Id,
                SeriesId = 1,
                VolumeId = 1,
                LibraryId = 1,
            }, 1);
        }
        await context.SaveChangesAsync();

        var nextChapter = await readerService.GetContinuePoint(1, 1);

        Assert.Equal("100", nextChapter.Range);
    }

    [Fact]
    public async Task GetContinuePoint_ShouldReturnLooseChapter_WhenAllVolumesAndAFewLooseChaptersRead()
    {
        var (unitOfWork, context, _) = await CreateDatabase();
        var readerService = Setup(unitOfWork);

        var library = new LibraryBuilder("Test Lib", LibraryType.Manga).Build();
        context.Library.Add(library);
        await context.SaveChangesAsync();

        var series = new SeriesBuilder("Test")
            .WithLibraryId(library.Id)
            .WithVolume(new VolumeBuilder(Parser.LooseLeafVolume)
                .WithChapter(new ChapterBuilder("100").WithPages(1).Build())
                .WithChapter(new ChapterBuilder("101").WithPages(1).Build())
                .WithChapter(new ChapterBuilder("102").WithPages(1).Build())
                .Build())

            .WithVolume(new VolumeBuilder("1")
                .WithChapter(new ChapterBuilder("1").WithPages(1).Build())
                .WithChapter(new ChapterBuilder("2").WithPages(1).Build())
                .Build())
            .WithVolume(new VolumeBuilder("2")
                .WithChapter(new ChapterBuilder("21").WithPages(1).Build())
                .Build())
            .Build();


        context.Series.Add(series);

        var user = new AppUser()
        {
            UserName = "majora2007",
            Libraries = [library]
        };
        context.AppUser.Add(user);

        await context.SaveChangesAsync();

        // Mark everything but chapter 101 as read
        await readerService.MarkSeriesAsRead(user, 1);
        await unitOfWork.CommitAsync();

        // Unmark last chapter as read
        var vol = await unitOfWork.VolumeRepository.GetVolumeByIdAsync(1);
        await readerService.SaveReadingProgress(new ProgressDto()
        {
            PageNum = 0,
            ChapterId = vol.Chapters.ElementAt(1).Id,
            SeriesId = 1,
            VolumeId = 1,
            LibraryId = 1,
        }, 1);
        await readerService.SaveReadingProgress(new ProgressDto()
        {
            PageNum = 0,
            ChapterId = vol.Chapters.ElementAt(2).Id,
            SeriesId = 1,
            VolumeId = 1,
            LibraryId = 1,
        }, 1);
        await context.SaveChangesAsync();

        var nextChapter = await readerService.GetContinuePoint(1, 1);

        Assert.Equal("101", nextChapter.Range);
    }

    [Fact]
    public async Task GetContinuePoint_ShouldReturnLastReadChapter_WhenAllRead()
    {
        var (unitOfWork, context, _) = await CreateDatabase();
        var readerService = Setup(unitOfWork);

        var library = new LibraryBuilder("Test Lib", LibraryType.Manga).Build();
        context.Library.Add(library);
        await context.SaveChangesAsync();

        var series = new SeriesBuilder("Test")
            .WithLibraryId(library.Id)
            .WithVolume(new VolumeBuilder("1")
                .WithChapter(new ChapterBuilder("1").WithPages(1).Build())
                .WithChapter(new ChapterBuilder("2").WithPages(1).Build())
                .Build())

            .WithVolume(new VolumeBuilder("2")
                .WithChapter(new ChapterBuilder("21").WithPages(1).Build())
                .Build())
            .Build();


        context.Series.Add(series);

        context.AppUser.Add(new AppUser()
        {
            UserName = "majora2007",
            Libraries = [library]
        });

        await context.SaveChangesAsync();



        // Save progress on first volume chapters and 1st of second volume
        await readerService.SaveReadingProgress(new ProgressDto()
        {
            PageNum = 1,
            ChapterId = 1,
            SeriesId = 1,
            VolumeId = 1,
            LibraryId = 1,
        }, 1);
        await readerService.SaveReadingProgress(new ProgressDto()
        {
            PageNum = 1,
            ChapterId = 2,
            SeriesId = 1,
            VolumeId = 1,
            LibraryId = 1,
        }, 1);
        await readerService.SaveReadingProgress(new ProgressDto()
        {
            PageNum = 1,
            ChapterId = 3,
            SeriesId = 1,
            VolumeId = 2,
            LibraryId = 1,
        }, 1);

        await context.SaveChangesAsync();

        var nextChapter = await readerService.GetContinuePoint(1, 1);

        Assert.Equal("21", nextChapter.Range);
    }

    [Fact]
    public async Task GetContinuePoint_ShouldReturnLastChapter_WhenAllReadAndAllChapters()
    {
        var (unitOfWork, context, _) = await CreateDatabase();
        var readerService = Setup(unitOfWork);

        var library = new LibraryBuilder("Test Lib", LibraryType.Manga).Build();
        context.Library.Add(library);
        await context.SaveChangesAsync();

        var series = new SeriesBuilder("Test")
            .WithLibraryId(library.Id)

            .WithVolume(new VolumeBuilder(Parser.LooseLeafVolume)
                .WithChapter(new ChapterBuilder("1").WithPages(1).Build())
                .WithChapter(new ChapterBuilder("2").WithPages(1).Build())
                .WithChapter(new ChapterBuilder("3").WithPages(1).Build())
                .Build())

            .WithVolume(new VolumeBuilder("1")
                .WithChapter(new ChapterBuilder("11").WithPages(1).Build())
                .WithChapter(new ChapterBuilder("22").WithPages(1).Build())
                .Build())
            .Build();


        context.Series.Add(series);

        context.AppUser.Add(new AppUser()
        {
            UserName = "majora2007"
        });

        await context.SaveChangesAsync();



        // Save progress on first volume chapters and 1st of second volume
        var user = await unitOfWork.UserRepository.GetUserByIdAsync(1);
        await readerService.MarkSeriesAsRead(user, 1);
        await context.SaveChangesAsync();

        var nextChapter = await readerService.GetContinuePoint(1, 1);

        Assert.Equal("3", nextChapter.Range);
    }

    [Fact]
    public async Task GetContinuePoint_ShouldReturnFirstSpecial_WhenAllReadAndAllChapters()
    {
        var (unitOfWork, context, _) = await CreateDatabase();
        var readerService = Setup(unitOfWork);

        var library = new LibraryBuilder("Test Lib", LibraryType.Manga).Build();
        context.Library.Add(library);
        await context.SaveChangesAsync();

        var series = new SeriesBuilder("Test")
            .WithLibraryId(library.Id)

            .WithVolume(new VolumeBuilder(Parser.LooseLeafVolume)
                .WithChapter(new ChapterBuilder("1").WithPages(1).Build())
                .WithChapter(new ChapterBuilder("2").WithPages(1).Build())
                .WithChapter(new ChapterBuilder("3").WithPages(1).Build())
                .Build())
            .WithVolume(new VolumeBuilder(Parser.SpecialVolume)
                .WithChapter(new ChapterBuilder("Some Special Title").WithIsSpecial(true).WithSortOrder(Parser.SpecialVolumeNumber + 1).WithPages(1).Build())
                .Build())
            .Build();


        context.Series.Add(series);

        context.AppUser.Add(new AppUser()
        {
            UserName = "majora2007",
            Libraries = [library]
        });

        await context.SaveChangesAsync();



        // Save progress on first volume chapters and 1st of second volume
        await readerService.SaveReadingProgress(new ProgressDto()
        {
            PageNum = 1,
            ChapterId = 1,
            SeriesId = 1,
            VolumeId = 1,
            LibraryId = 1,
        }, 1);
        await readerService.SaveReadingProgress(new ProgressDto()
        {
            PageNum = 1,
            ChapterId = 2,
            SeriesId = 1,
            VolumeId = 1,
            LibraryId = 1,
        }, 1);
        await readerService.SaveReadingProgress(new ProgressDto()
        {
            PageNum = 1,
            ChapterId = 3,
            SeriesId = 1,
            VolumeId = 1,
            LibraryId = 1,
        }, 1);

        await context.SaveChangesAsync();

        var nextChapter = await readerService.GetContinuePoint(1, 1);

        Assert.Equal("Some Special Title", nextChapter.Range);
    }

    [Fact]
    public async Task GetContinuePoint_ShouldReturnFirstVolumeChapter_WhenPreExistingProgress()
    {
        var (unitOfWork, context, _) = await CreateDatabase();
        var readerService = Setup(unitOfWork);

        var library = new LibraryBuilder("Test Lib", LibraryType.Manga).Build();
        context.Library.Add(library);
        await context.SaveChangesAsync();

        var series = new SeriesBuilder("Test")
            .WithLibraryId(library.Id)

            .WithVolume(new VolumeBuilder(Parser.LooseLeafVolume)
                .WithChapter(new ChapterBuilder("230").WithPages(1).Build())
                //.WithChapter(new ChapterBuilder("231").WithPages(1).Build())  (Added later)
                .Build())

            .WithVolume(new VolumeBuilder("1")
                .WithChapter(new ChapterBuilder("1").WithPages(1).Build())
                .WithChapter(new ChapterBuilder("2").WithPages(1).Build())
                .Build())
            .WithVolume(new VolumeBuilder("2")
                .WithChapter(new ChapterBuilder(Parser.DefaultChapter).WithPages(1).Build())
                //.WithChapter(new ChapterBuilder("14.9").WithPages(1).Build()) (added later)
                .Build())
            .Build();


        context.Series.Add(series);

        context.AppUser.Add(new AppUser()
        {
            UserName = "majora2007"
        });

        await context.SaveChangesAsync();



        var user = await unitOfWork.UserRepository.GetUserByIdAsync(1);
        await readerService.MarkSeriesAsRead(user, 1);
        await context.SaveChangesAsync();

        // Add 2 new unread series to the Series
        series.Volumes[0].Chapters.Add(new ChapterBuilder("231")
            .WithPages(1)
            .Build());
        series.Volumes[2].Chapters.Add(new ChapterBuilder("14.9")
            .WithPages(1)
            .Build());
        context.Series.Attach(series);
        await context.SaveChangesAsync();

        // This tests that if you add a series later to a volume and a loose leaf chapter, we continue from that volume, rather than loose leaf
        var nextChapter = await readerService.GetContinuePoint(1, 1);
        Assert.Equal("14.9", nextChapter.Range);
    }

    [Fact]
    public async Task GetContinuePoint_ShouldReturnUnreadSingleVolume_WhenThereAreSomeSingleVolumesBeforeLooseLeafChapters()
    {
        var (unitOfWork, context, _) = await CreateDatabase();
        var readerService = Setup(unitOfWork);


        var library = new LibraryBuilder("Test Lib", LibraryType.Manga).Build();
        context.Library.Add(library);
        await context.SaveChangesAsync();

        var readChapter1 = new ChapterBuilder(Parser.DefaultChapter).WithPages(1).Build();
        var readChapter2 = new ChapterBuilder(Parser.DefaultChapter).WithPages(1).Build();
        var volume = new VolumeBuilder("3").WithChapter(new ChapterBuilder(Parser.DefaultChapter).WithPages(1).Build()).Build();

        var series = new SeriesBuilder("Test")
            .WithLibraryId(library.Id)
            .WithVolume(new VolumeBuilder(Parser.LooseLeafVolume)
                .WithChapter(new ChapterBuilder("51").WithPages(1).Build())
                .WithChapter(new ChapterBuilder("52").WithPages(1).Build())
                .WithChapter(new ChapterBuilder("53").WithPages(1).Build())
                .Build())

            .WithVolume(new VolumeBuilder("1")
                .WithChapter(readChapter1)
                .Build())
            .WithVolume(new VolumeBuilder("2")
                .WithChapter(readChapter2)
                .Build())
            // 3, 4, and all loose leafs are unread should be unread
            .WithVolume(new VolumeBuilder("3")
                .WithChapter(new ChapterBuilder(Parser.DefaultChapter).WithPages(1).Build())
                .Build())
            .WithVolume(new VolumeBuilder("4")
                .WithChapter(new ChapterBuilder("40").WithPages(1).Build())
                .WithChapter(new ChapterBuilder("41").WithPages(1).Build())
                .Build())
            .Build();


        context.Series.Add(series);


        context.AppUser.Add(new AppUser()
        {
            UserName = "majora2007"
        });

        await context.SaveChangesAsync();



        // Save progress on first volume chapters and 1st of second volume
        var user = await unitOfWork.UserRepository.GetUserByIdAsync(1);
        await readerService.MarkChaptersAsRead(user, 1,
            new List<Chapter>()
            {
                readChapter1, readChapter2
            });
        await context.SaveChangesAsync();

        var nextChapter = await readerService.GetContinuePoint(1, 1);

        Assert.Equal(4, nextChapter.VolumeId);
    }


    /// <summary>
    /// Volume 1-10 are fully read (single volumes),
    /// Special 1 is fully read
    /// Chapters 56-90 are read
    /// Chapter 91 has partial progress on
    /// </summary>
    [Fact]
    public async Task GetContinuePoint_ShouldReturnLastLooseChapter()
    {
        var (unitOfWork, context, _) = await CreateDatabase();
        var readerService = Setup(unitOfWork);

        var library = new LibraryBuilder("Test Lib", LibraryType.Manga).Build();
        context.Library.Add(library);
        await context.SaveChangesAsync();

        var series = new SeriesBuilder("Test")
            .WithLibraryId(library.Id)
            .WithVolume(new VolumeBuilder("1")
                .WithChapter(new ChapterBuilder("1").WithPages(1).Build())
                .Build())
            .WithVolume(new VolumeBuilder("2")
                .WithChapter(new ChapterBuilder("21").WithPages(1).Build())
                .WithChapter(new ChapterBuilder("22").WithPages(1).Build())
                .Build())
            .WithVolume(new VolumeBuilder(Parser.LooseLeafVolume)
                .WithChapter(new ChapterBuilder("51").WithPages(1).Build())
                .WithChapter(new ChapterBuilder("52").WithPages(1).Build())
                .WithChapter(new ChapterBuilder("91").WithPages(2).Build())
                .Build())
            .WithVolume(new VolumeBuilder(Parser.SpecialVolume)
                .WithChapter(new ChapterBuilder("Special").WithIsSpecial(true).WithSortOrder(Parser.SpecialVolumeNumber + 1).WithPages(1).Build())
                .Build())
            .Build();


        context.Series.Add(series);

        context.AppUser.Add(new AppUser()
        {
            UserName = "majora2007",
            Libraries = [library]
        });

        await context.SaveChangesAsync();

        await readerService.SaveReadingProgress(new ProgressDto()
        {
            PageNum = 1,
            ChapterId = 1,
            SeriesId = 1,
            VolumeId = 1,
            LibraryId = 1,
        }, 1);
        await readerService.SaveReadingProgress(new ProgressDto()
        {
            PageNum = 1,
            ChapterId = 2,
            SeriesId = 1,
            VolumeId = 1,
            LibraryId = 1,
        }, 1);
        await readerService.SaveReadingProgress(new ProgressDto()
        {
            PageNum = 1,
            ChapterId = 3,
            SeriesId = 1,
            VolumeId = 2,
            LibraryId = 1,
        }, 1);

        await readerService.SaveReadingProgress(new ProgressDto()
        {
            PageNum = 1,
            ChapterId = 4,
            SeriesId = 1,
            VolumeId = 2,
            LibraryId = 1,
        }, 1);

        await readerService.SaveReadingProgress(new ProgressDto()
        {
            PageNum = 1,
            ChapterId = 5,
            SeriesId = 1,
            VolumeId = 2,
            LibraryId = 1,
        }, 1);

        // Chapter 91 has partial progress, hence it should resume there
        await readerService.SaveReadingProgress(new ProgressDto()
        {
            PageNum = 1,
            ChapterId = 6,
            SeriesId = 1,
            VolumeId = 2,
            LibraryId = 1,
        }, 1);

        // Special is fully read
        await readerService.SaveReadingProgress(new ProgressDto()
        {
            PageNum = 1,
            ChapterId = 7,
            SeriesId = 1,
            VolumeId = 2,
            LibraryId = 1,
        }, 1);

        await context.SaveChangesAsync();

        var nextChapter = await readerService.GetContinuePoint(1, 1);

        Assert.Equal("91", nextChapter.Range);
    }

    [Fact]
    public async Task GetContinuePoint_DuplicateIssueNumberBetweenChapters()
    {
        var (unitOfWork, context, _) = await CreateDatabase();
        var readerService = Setup(unitOfWork);

        var library = new LibraryBuilder("Test Lib", LibraryType.Manga).Build();
        context.Library.Add(library);
        await context.SaveChangesAsync();

        var series = new SeriesBuilder("Test")
            .WithLibraryId(library.Id)
            .WithVolume(new VolumeBuilder("1")
                .WithChapter(new ChapterBuilder("1").WithPages(1).Build())
                .WithChapter(new ChapterBuilder("2").WithPages(1).Build())
                .WithChapter(new ChapterBuilder("21").WithPages(1).Build())
                .WithChapter(new ChapterBuilder("22").WithPages(1).Build())
                .WithChapter(new ChapterBuilder("32").WithPages(1).Build())
                .Build())
            .WithVolume(new VolumeBuilder("2")
                .WithChapter(new ChapterBuilder("1").WithPages(1).Build())
                .WithChapter(new ChapterBuilder("2").WithPages(1).Build())
                .WithChapter(new ChapterBuilder("21").WithPages(1).Build())
                .WithChapter(new ChapterBuilder("22").WithPages(1).Build())
                .WithChapter(new ChapterBuilder("32").WithPages(1).Build())
                .Build())
            .Build();


        context.Series.Add(series);

        context.AppUser.Add(new AppUser()
        {
            UserName = "majora2007",
            Libraries = [library]
        });

        await context.SaveChangesAsync();

        await readerService.SaveReadingProgress(new ProgressDto()
        {
            PageNum = 1,
            ChapterId = 1,
            SeriesId = 1,
            VolumeId = 1,
            LibraryId = 1,
        }, 1);

        await context.SaveChangesAsync();

        var nextChapter = await readerService.GetContinuePoint(1, 1);

        Assert.Equal("2", nextChapter.Range);
        Assert.Equal(1, nextChapter.VolumeId);

        // Mark chapter 2 as read
        await readerService.SaveReadingProgress(new ProgressDto()
        {
            PageNum = 1,
            ChapterId = 2,
            SeriesId = 1,
            VolumeId = 1,
            LibraryId = 1,
        }, 1);
        await context.SaveChangesAsync();

        nextChapter = await readerService.GetContinuePoint(1, 1);

        Assert.Equal("21", nextChapter.Range);
        Assert.Equal(1, nextChapter.VolumeId);

        // Mark chapter 21 as read
        await readerService.SaveReadingProgress(new ProgressDto()
        {
            PageNum = 1,
            ChapterId = 3,
            SeriesId = 1,
            VolumeId = 1,
            LibraryId = 1,
        }, 1);
        await context.SaveChangesAsync();

        nextChapter = await readerService.GetContinuePoint(1, 1);

        Assert.Equal("22", nextChapter.Range);
        Assert.Equal(1, nextChapter.VolumeId);
    }


    #endregion

    #region MarkSeriesAsRead

    [Fact]
    public async Task MarkSeriesAsReadTest()
    {
        var (unitOfWork, context, _) = await CreateDatabase();
        var readerService = Setup(unitOfWork);

        var library = new LibraryBuilder("Test Lib", LibraryType.Manga).Build();
        context.Library.Add(library);
        await context.SaveChangesAsync();

        var series = new SeriesBuilder("Test")
            .WithLibraryId(library.Id)
            .WithVolume(new VolumeBuilder("1")
                .WithChapter(new ChapterBuilder(Parser.DefaultChapter).WithPages(1).Build())
                .WithChapter(new ChapterBuilder("1").WithPages(2).Build())
                .Build())
            .WithVolume(new VolumeBuilder("2")
                .WithChapter(new ChapterBuilder(Parser.DefaultChapter).WithPages(1).Build())
                .WithChapter(new ChapterBuilder("1").WithPages(2).Build())
                .Build())
            .Build();


        context.Series.Add(series);

        context.AppUser.Add(new AppUser()
        {
            UserName = "majora2007"
        });

        await context.SaveChangesAsync();



        await readerService.MarkSeriesAsRead(await unitOfWork.UserRepository.GetUserByIdAsync(1), 1);
        await context.SaveChangesAsync();

        Assert.Equal(4, (await context.AppUserProgresses.Where(x => x.AppUserId == 1).ToListAsync()).Count);
    }


    #endregion

    #region MarkSeriesAsUnread

    [Fact]
    public async Task MarkSeriesAsUnreadTest()
    {
        var (unitOfWork, context, _) = await CreateDatabase();
        var readerService = Setup(unitOfWork);

        var library = new LibraryBuilder("Test Lib", LibraryType.Manga).Build();
        context.Library.Add(library);
        await context.SaveChangesAsync();

        var series = new SeriesBuilder("Test")
            .WithLibraryId(library.Id)

            .WithVolume(new VolumeBuilder(Parser.LooseLeafVolume)
                .WithChapter(new ChapterBuilder(Parser.DefaultChapter).WithPages(1).Build())
                .WithChapter(new ChapterBuilder("1").WithPages(2).Build())
                .Build())
            .Build();


        context.Series.Add(series);

        context.AppUser.Add(new AppUser()
        {
            UserName = "majora2007"
        });

        await context.SaveChangesAsync();



        var volumes = (await unitOfWork.VolumeRepository.GetVolumesForSeriesAsync(1)).ToList();
        await readerService.MarkChaptersAsRead(await unitOfWork.UserRepository.GetUserByIdAsync(1), 1, volumes[0].Chapters);

        await context.SaveChangesAsync();
        Assert.Equal(2, (await context.AppUserProgresses.Where(x => x.AppUserId == 1).ToListAsync()).Count);

        await readerService.MarkSeriesAsUnread(await unitOfWork.UserRepository.GetUserByIdAsync(1), 1);
        await context.SaveChangesAsync();

        var progresses = await context.AppUserProgresses.Where(x => x.AppUserId == 1).ToListAsync();
        Assert.Equal(0, progresses.Max(p => p.PagesRead));
        Assert.Equal(2, progresses.Count);
    }

    #endregion

    #region FormatChapterName

    [Fact]
    public void FormatChapterName_Manga_Chapter()
    {
        var actual = ReaderService.FormatChapterName(LibraryType.Manga, false, false);
        Assert.Equal("Chapter", actual);
    }

    [Fact]
    public void FormatChapterName_Book_Chapter_WithTitle()
    {
        var actual = ReaderService.FormatChapterName(LibraryType.Book, false, false);
        Assert.Equal("Book", actual);
    }

    [Fact]
    public void FormatChapterName_Comic()
    {
        var actual = ReaderService.FormatChapterName(LibraryType.Comic, false, false);
        Assert.Equal("Issue", actual);
    }

    [Fact]
    public void FormatChapterName_Comic_WithHash()
    {
        var actual = ReaderService.FormatChapterName(LibraryType.Comic, true, true);
        Assert.Equal("Issue #", actual);
    }

    #endregion

    #region GetPairs

    [Theory]
    [InlineData("No Wides", new [] {false, false, false}, new [] {"0,0", "1,1", "2,1"})]
    [InlineData("Test_odd_spread_1.zip", new [] {false, false, false, false, false, true},
        new [] {"0,0", "1,1", "2,1", "3,3", "4,3", "5,5"})]
    [InlineData("Test_odd_spread_2.zip", new [] {false, false, false, false, false, true, false, false},
        new [] {"0,0", "1,1", "2,1", "3,3", "4,3", "5,5", "6,6", "7,6"})]
    [InlineData("Test_even_spread_1.zip", new [] {false, false, false, false, false, false, true},
        new [] {"0,0", "1,1", "2,1", "3,3", "4,3", "5,5", "6,6"})]
    [InlineData("Test_even_spread_2.zip", new [] {false, false, false, false, false, false, true, false, false},
        new [] {"0,0", "1,1", "2,1", "3,3", "4,3", "5,5", "6,6", "7,7", "8,7"})]
    [InlineData("Edge_cases_SP01.zip", new [] {true, false, false, false},
        new [] {"0,0", "1,1", "2,1", "3,3"})]
    [InlineData("Edge_cases_SP02.zip", new [] {false, true, false, false, false},
        new [] {"0,0", "1,1", "2,2", "3,2", "4,4"})]
    [InlineData("Edge_cases_SP03.zip", new [] {false, false, false, false, false, true, true, false, false, false},
        new [] {"0,0", "1,1", "2,1", "3,3", "4,3", "5,5", "6,6", "7,7", "8,7", "9,9"})]
    [InlineData("Edge_cases_SP04.zip", new [] {false, false, false, false, false, true, false, true, false, false},
        new [] {"0,0", "1,1", "2,1", "3,3", "4,3", "5,5", "6,6", "7,7", "8,8", "9,8"})]
    [InlineData("Edge_cases_SP05.zip", new [] {false, false, false, false, false, true, false, false, true, false},
        new [] {"0,0", "1,1", "2,1", "3,3", "4,3", "5,5", "6,6", "7,6", "8,8", "9,9"})]
    public async Task GetPairs_ShouldReturnPairsForNoWideImages(string caseName, IList<bool> wides, IList<string> expectedPairs)
    {

        var (unitOfWork, context, _) = await CreateDatabase();
        var readerService = Setup(unitOfWork);

        var files = wides.Select((b, i) => new FileDimensionDto() {PageNumber = i, Height = 1, Width = 1, FileName = string.Empty, IsWide = b}).ToList();
        var pairs = readerService.GetPairs(files);
        var expectedDict = new Dictionary<int, int>();
        foreach (var pair in expectedPairs)
        {
            var token = pair.Split(',');
            expectedDict.Add(int.Parse(token[0]), int.Parse(token[1]));
        }

        _testOutputHelper.WriteLine("Case: {0}", caseName);
        _testOutputHelper.WriteLine("Expected: {0}", string.Join(", ", expectedDict.Select(kvp => $"{kvp.Key}->{kvp.Value}")));
        _testOutputHelper.WriteLine("Actual: {0}", string.Join(", ", pairs.Select(kvp => $"{kvp.Key}->{kvp.Value}")));

        Assert.Equal(expectedDict, pairs);
    }

    #endregion

    #region Kobo

    [Fact]
    public async Task SaveReadingProgress_LastPage_ResetsKoboSpan()
    {
        var (unitOfWork, context, _) = await CreateDatabase();
        var readerService = Setup(unitOfWork);

        var library = new LibraryBuilder("Test Lib", LibraryType.Manga).Build();
        context.Library.Add(library);
        await context.SaveChangesAsync();

        var series = new SeriesBuilder("Test")
            .WithLibraryId(library.Id)
            .WithVolume(new VolumeBuilder(Parser.LooseLeafVolume)
                .WithChapter(new ChapterBuilder(Parser.DefaultChapter)
                    .WithPages(3)
                    .Build())
                .Build())
            .Build();


        context.Series.Add(series);

        context.AppUser.Add(new AppUser()
        {
            UserName = "majora2007",
            Libraries = [library]
        });

        await context.SaveChangesAsync();

        var success = await readerService.SaveReadingProgress(new ProgressDto
        {
            VolumeId = 1,
            ChapterId = 1,
            PageNum = 1,
            SeriesId = 1,
            LibraryId = 1,
            KoboSpan = "ABC"
        }, 1, false);
        Assert.True(success);

        success = await readerService.SaveReadingProgress(new ProgressDto
        {
            VolumeId = 1,
            ChapterId = 1,
            PageNum = 2,
            SeriesId = 1,
            LibraryId = 1,
        }, 1, false);
        Assert.True(success);

        var progress = await context.AppUserProgresses.FirstAsync();
        Assert.True(string.IsNullOrEmpty(progress.KoboSpan));
    }

    #endregion

    #region GetThumbnail

    [Fact]
    public async Task GetThumbnail_UsesServerCoverSize()
    {
        var root = Path.Join(Path.GetTempPath(), "kavita-thumb-" + Guid.NewGuid().ToString("N"));
        try
        {
            var (unitOfWork, context, _) = await CreateDatabase();
            (await context.ServerSetting.SingleAsync(s => s.Key == ServerSettingKey.CoverImageSize)).Value = nameof(CoverImageSize.Medium);
            (await context.ServerSetting.SingleAsync(s => s.Key == ServerSettingKey.EncodeMediaAs)).Value = nameof(EncodeFormat.WEBP);
            await context.SaveChangesAsync();

            var ds = new DirectoryService(Substitute.For<ILogger<DirectoryService>>(), new RootedFileSystem(root));
            var pipeline = new ImagePipeline(Substitute.For<ILogger<ImagePipeline>>());
            var readerService = new ReaderService(unitOfWork, Substitute.For<ILogger<ReaderService>>(),
                Substitute.For<IEventHub>(), pipeline, ds,
                Substitute.For<IScrobblingService>(), Substitute.For<IReadingSessionService>(),
                Substitute.For<IClientInfoAccessor>(), Substitute.For<IEntityNamingService>(),
                Substitute.For<ILocalizationService>(), Substitute.For<IBookService>());

            Directory.CreateDirectory(ds.TempDirectory);
            var page = Path.Join(root, "001.png");
            using (var black = NetVips.Image.Black(1280, 1820, bands: 3))
            {
                black.Pngsave(page);
            }

            var thumbnail = await readerService.GetThumbnail(new ChapterBuilder("1").Build(), 0, [page]);

            using var written = NetVips.Image.NewFromFile(thumbnail);
            Assert.Equal(640, written.Width);
            Assert.Equal(909, written.Height);
        }
        finally
        {
            try
            {
                Directory.Delete(root, true);
            }
            catch (IOException)
            {
                // A file still held open must not fail the test
            }
        }
    }

    #endregion
}
