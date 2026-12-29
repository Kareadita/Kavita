using System.Globalization;
using System.IO.Abstractions;
using System.Net.Http;
using System.Text.Json;
using AutoMapper;
using Kavita.Services.Helpers.Kobo;
using HtmlAgilityPack;
using Kavita.Models.DTOs.Reader;
using Kavita.Models.Entities;
using Kavita.API.Database;
using Kavita.API.Repositories;
using Kavita.API.Services;
using Kavita.API.Services.Kobo;
using Kavita.API.Services.Reading;
using Kavita.API.Store;
using Kavita.Common.Extensions;
using Kavita.Database.Extensions;
using Kavita.Database.Tests;
using Kavita.Models.Builders;
using Kavita.Models.Constants;
using Kavita.Models.DTOs.Kobo;
using Kavita.Models.DTOs.Progress;
using Kavita.Models.Entities.Enums;
using Kavita.Models.Entities.Kobo;
using Kavita.Models.Entities.Progress;
using Kavita.Models.Entities.ReadingLists;
using Kavita.Models.Entities.User;
using Kavita.Models.Images;
using Kavita.Services.Builders;
using Kavita.Services.Images;
using Kavita.Services.Kobo;
using NetVips;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using NSubstitute;
using Xunit.Abstractions;

namespace Kavita.Services.Tests.Kobo;

public class KoboSyncServiceTests(ITestOutputHelper testOutputHelper) : AbstractDbTest(testOutputHelper)
{
    private const int DefaultUserId = 1;
    private const string OnDeckTagId = "col:on-deck";

    private IKoboSyncService SetupSyncService(
        IUnitOfWork unitOfWork,
        IMapper mapper,
        IReaderService? readerService = null,
        IBookService? bookService = null,
        IFileSystem? fileSystem = null,
        IKepubifyConverterService? kepubifyConverterService = null,
        IDirectoryService? directoryService = null,
        IImagePipeline? imagePipeline = null,
        ILocalizationService? localizationService = null
        )
    {
        var userContext = Substitute.For<IUserContext>();
        userContext.AuthKey().Returns("abc");
        userContext.GetUserId().Returns(DefaultUserId);
        userContext.GetUserIdOrThrow().Returns(DefaultUserId);

        var httpContextAccessor = Substitute.For<IHttpContextAccessor>();
        httpContextAccessor.HttpContext.Returns(new DefaultHttpContext
        {
            Request = { Host = new HostString("localhost") },
        });

        return new KoboSyncService(
            Substitute.For<ILogger<KoboSyncService>>(),
            unitOfWork,
            mapper,
            readerService ?? Substitute.For<IReaderService>(),
            bookService ?? Substitute.For<IBookService>(),
            Substitute.For<IReadingSessionService>(),
            userContext,
            httpContextAccessor,
            Substitute.For<IHttpClientFactory>(),
            kepubifyConverterService ?? Substitute.For<IKepubifyConverterService>(),
            fileSystem ?? Substitute.For<IFileSystem>(),
            localizationService ?? SetupLocalizationService(),
            directoryService ?? Substitute.For<IDirectoryService>(),
            imagePipeline ?? Substitute.For<IImagePipeline>(),
            new EntityNamingService()
            );
    }

    private static ILocalizationService SetupLocalizationService()
    {
        var localizationService = Substitute.For<ILocalizationService>();
        localizationService.TranslateAsync(Arg.Any<int>(), "volume-num", Arg.Any<object[]>()).Returns("Volume {0}");
        localizationService.TranslateAsync(Arg.Any<int>(), "chapter-num", Arg.Any<object[]>()).Returns("Chapter {0}");
        localizationService.TranslateAsync(Arg.Any<int>(), "issue-num", Arg.Any<object[]>()).Returns("Issue {0}{1}");
        localizationService.TranslateAsync(Arg.Any<int>(), "book-num", Arg.Any<object[]>()).Returns("Book {0}");
        localizationService.TranslateAsync(Arg.Any<int>(), "volume-num-shorthand", Arg.Any<object[]>()).Returns("Vol {0}");
        localizationService.TranslateAsync(Arg.Any<int>(), "chapter-num-shorthand", Arg.Any<object[]>()).Returns("Ch {0}");
        localizationService.TranslateAsync(Arg.Any<int>(), "issue-num-shorthand", Arg.Any<object[]>()).Returns("#{0}");

        return localizationService;
    }

    private async Task SetupCollection(IDataContext ctx)
    {
        var library = await ctx.Library.FirstAsync();

        var user = new AppUserBuilder("Amelia", "amelia@localhost")
            .WithLibrary(library)
            .WithRole(PolicyConstants.AdminRole)
            .Build();

        var series = new SeriesBuilder("Spice and Wolf")
            .WithLibraryId(1)
            .WithFormat(MangaFormat.Epub)
            .WithVolume(new VolumeBuilder("1")
                .WithChapter(new ChapterBuilder(ParserConstants.LooseLeafVolume)
                    .WithTitle("Spice and Wolf")
                    .Build())
                .Build())
            .Build();

        var collection = new AppUserCollectionBuilder("Kobo Sync")
            .Build();
        user.Collections = [collection];

        ctx.Users.Add(user);
        ctx.Series.Add(series);

        await ctx.SaveChangesAsync();

        collection.Items = [series];

        await ctx.SaveChangesAsync();
    }

    [Fact]
    public async Task UpdateKoboAnnotationsAsync_CreatesThenUpdatesTheSameAnnotation()
    {
        var (unitOfWork, ctx, mapper) = await CreateDatabase();
        await SetupCollection(ctx);

        var chapter = await ctx.Chapter.Include(c => c.Files).FirstAsync();
        chapter.Files.Add(new MangaFileBuilder("/books/a.epub", MangaFormat.Epub).Build());

        var preferences = await ctx.AppUserPreferences.FirstAsync();
        preferences.BookReaderHighlightSlots =
        [
            new HighlightSlot { Id = 1, SlotNumber = 0, Color = new RgbaColor { R = 255, A = 1 } },
            new HighlightSlot { Id = 2, SlotNumber = 1, Color = new RgbaColor { G = 255, A = 1 } },
        ];
        await ctx.SaveChangesAsync();

        const string kepubPath = "/tmp/test.kepub.epub";
        const string chapterFilename = "OEBPS/Text/ch1.xhtml";

        var kepubDoc = new HtmlDocument();
        kepubDoc.LoadHtml("""
                           <html><body><div id="book-columns"><div id="book-inner">
                           <p><span class="koboSpan" id="kobo.1.1">Hello world</span></p>
                           </div></div></body></html>
                           """);
        var readerDoc = new HtmlDocument();
        readerDoc.LoadHtml("<html><body><p>Hello world</p></body></html>");

        var bookService = Substitute.For<IBookService>();
        bookService.GenerateTableOfContents(Arg.Any<Chapter>(), Arg.Any<CancellationToken>())
            .Returns([new BookChapterItem { Page = 0, Title = "Chapter One" }]);
        bookService.GetDocumentAsync(kepubPath, chapterFilename, null).Returns((kepubDoc, 0));
        bookService.GetDocumentAsync("/books/a.epub", chapterFilename, 0).Returns((readerDoc, 0));

        var kepubify = Substitute.For<IKepubifyConverterService>();
        kepubify.BuildKepubifyPath(chapter.Id).Returns(kepubPath);

        var file = Substitute.For<IFile>();
        file.Exists(Arg.Any<string>()).Returns(true);
        var fileSystem = Substitute.For<IFileSystem>();
        fileSystem.File.Returns(file);

        var service = SetupSyncService(unitOfWork, mapper, bookService: bookService,
            fileSystem: fileSystem, kepubifyConverterService: kepubify);

        var dto = new KoboAnnotationDto
        {
            Id = "kobo-1",
            ClientLastModifiedUtc = DateTime.UtcNow,
            HighlightColor = "#00FF00",
            HighlightedText = "Hello world",
            Location = new KoboAnnotationLocationDto
            {
                Span = new KoboAnnotationLocationSpanDto
                {
                    ChapterFilename = chapterFilename,
                    StartPath = @"span#kobo\.1\.1",
                    EndPath = @"span#kobo\.1\.1",
                }
            },
            noteText = "A note",
        };

        await service.UpdateKoboAnnotationsAsync(1, chapter.Id,
            new KoboPatchAnnotationsDto { UpdatedAnnotations = [dto] }, CancellationToken.None);

        var created = await ctx.AppUserAnnotation.SingleAsync();
        Assert.Equal("kobo-1", created.KoboId);
        Assert.Equal("//body/p[1]", created.XPath);
        Assert.Equal("//body/p[1]", created.EndingXPath);
        Assert.Equal("Hello world", created.SelectedText);
        Assert.Equal(11, created.HighlightCount);
        Assert.Equal(0, created.PageNumber);
        Assert.Equal("Chapter One", created.ChapterTitle);
        Assert.Equal("A note", created.CommentPlainText);
        Assert.Contains("A note", created.Comment);
        Assert.Equal(1, created.AppUserId);
        Assert.Equal(chapter.Id, created.ChapterId);

        dto.noteText = "Edited note";
        dto.HighlightColor = "#FF0000";
        await service.UpdateKoboAnnotationsAsync(1, chapter.Id,
            new KoboPatchAnnotationsDto { UpdatedAnnotations = [dto] }, CancellationToken.None);

        var updated = await ctx.AppUserAnnotation.SingleAsync();
        Assert.Equal(created.Id, updated.Id);
        Assert.Equal("Edited note", updated.CommentPlainText);
        Assert.Equal(0, updated.SelectedSlotIndex);

        await service.UpdateKoboAnnotationsAsync(1, chapter.Id,
            new KoboPatchAnnotationsDto { DeletedAnnotationIds = ["kobo-1"] }, CancellationToken.None);

        Assert.Empty(await ctx.AppUserAnnotation.ToListAsync());

        var webByUuid = MakeWebAnnotation(chapter.Id, "Hello world");
        var webByNumber = MakeWebAnnotation(chapter.Id, "Hello again");
        ctx.AppUserAnnotation.AddRange(webByUuid, webByNumber);
        await ctx.SaveChangesAsync();

        await service.UpdateKoboAnnotationsAsync(1, chapter.Id,
            new KoboPatchAnnotationsDto { DeletedAnnotationIds = [webByUuid.KoboId] }, CancellationToken.None);
        await service.UpdateKoboAnnotationsAsync(1, chapter.Id,
            new KoboPatchAnnotationsDto { DeletedAnnotationIds = [webByNumber.Id.ToString()] }, CancellationToken.None);

        Assert.Empty(await ctx.AppUserAnnotation.ToListAsync());

        static AppUserAnnotation MakeWebAnnotation(int chapterId, string text)
        {
            return new AppUserAnnotation
            {
                KoboId = Guid.NewGuid().ToString(),
                XPath = "//body/p[1]",
                EndingXPath = "//body/p[1]",
                SelectedText = text,
                HighlightCount = text.Length,
                LibraryId = 1,
                SeriesId = 1,
                VolumeId = 1,
                ChapterId = chapterId,
                AppUserId = 1,
            };
        }
    }

    [Fact]
    public async Task GetKoboAnnotationETagsAsync_TracksAddEditAndDelete()
    {
        var (unitOfWork, ctx, mapper) = await CreateDatabase();
        await SetupCollection(ctx);

        var chapter = await ctx.Chapter.FirstAsync();
        var service = SetupSyncService(unitOfWork, mapper);

        var empty = await service.GetKoboAnnotationETagsAsync(1, [chapter.Id], CancellationToken.None);
        Assert.Equal($"W/\"{KoboSyncService.EtagVersion}-0-0\"", empty[chapter.Id]);

        var annotation = new AppUserAnnotation
        {
            XPath = "//body/p[1]",
            EndingXPath = "//body/p[1]",
            SelectedText = "Hello",
            HighlightCount = 5,
            LibraryId = 1,
            SeriesId = 1,
            VolumeId = 1,
            ChapterId = chapter.Id,
            AppUserId = 1,
        };
        ctx.AppUserAnnotation.Add(annotation);
        await ctx.SaveChangesAsync();

        var added = await service.GetKoboAnnotationETagsAsync(1, [chapter.Id], CancellationToken.None);
        Assert.StartsWith($"W/\"{KoboSyncService.EtagVersion}-1-", added[chapter.Id]);

        var stable = await service.GetKoboAnnotationETagsAsync(1, [chapter.Id], CancellationToken.None);
        Assert.Equal(added[chapter.Id], stable[chapter.Id]);

        annotation.SelectedText = "Hello world";
        await ctx.SaveChangesAsync();

        var edited = await service.GetKoboAnnotationETagsAsync(1, [chapter.Id], CancellationToken.None);
        Assert.NotEqual(added[chapter.Id], edited[chapter.Id]);

        ctx.AppUserAnnotation.Remove(annotation);
        await ctx.SaveChangesAsync();

        var deleted = await service.GetKoboAnnotationETagsAsync(1, [chapter.Id], CancellationToken.None);
        Assert.Equal($"W/\"{KoboSyncService.EtagVersion}-0-0\"", deleted[chapter.Id]);
    }

    [Fact]
    public async Task TestGetChangesSinceAsync_SyncCollection()
    {
        var (unitOfWork, ctx, mapper) = await CreateDatabase();
        var koboSyncService = SetupSyncService(unitOfWork, mapper);

        await SetupCollection(ctx);

        var syncPreferences = new AppUserKoboSyncPreferences
        {
            ManagedCollection = 1,
        };

        var syncPoint = new KoboSyncPoint
        {
            UserId = 1,
            ChapterIds = [],
            ChapterIndex = 0,
            ChapterSyncTime = DateTime.MinValue,
            ProgressSyncTime = DateTime.MinValue,
            ProgressSyncedUntilId = 0,
            ProgressSyncedUntilIndex = 0
        };

        var (changes, exhausted) = await koboSyncService.GetChangesSinceAsync(1, syncPreferences, syncPoint, CancellationToken.None);

        Assert.Single(changes);
        Assert.True(exhausted);

        var change = changes[0];
        Assert.NotNull(change.NewEntitlement);
        Assert.Equal("1", change.NewEntitlement.BookEntitlement.Id);

        (changes, _) =  await koboSyncService.GetChangesSinceAsync(1, syncPreferences, syncPoint, CancellationToken.None);
        Assert.Empty(changes);

        var collection = await ctx.AppUserCollection.FirstAsync();
        collection.Items = [];
        await ctx.SaveChangesAsync();

        (changes, exhausted)  = await koboSyncService.GetChangesSinceAsync(1, syncPreferences, syncPoint, CancellationToken.None);

        Assert.Single(changes);
        Assert.True(exhausted);

        var change2 = changes[0];
        Assert.NotNull(change2.ChangedEntitlement);
        Assert.Equal("1", change2.ChangedEntitlement.BookEntitlement.Id);
        Assert.True(change2.ChangedEntitlement.BookEntitlement.IsRemoved);

        var series2 = new SeriesBuilder("The Moon on a Rainy Night")
            .WithLibraryId(1)
            .WithFormat(MangaFormat.Epub)
            .WithVolume(new VolumeBuilder("1")
                .WithChapter(new ChapterBuilder(ParserConstants.LooseLeafVolume)
                    .Build())
                .Build())
            .Build();
        ctx.Series.Add(series2);
        collection.Items = [series2];
        await ctx.SaveChangesAsync();

        await Task.Delay(TimeSpan.FromSeconds(1));

        (changes, exhausted) = await koboSyncService.GetChangesSinceAsync(1, syncPreferences, syncPoint, CancellationToken.None);

        Assert.Single(changes);
        Assert.True(exhausted);
        var change3 = changes[0];
        Assert.NotNull(change3.NewEntitlement);
        Assert.Equal("2", change3.NewEntitlement.BookEntitlement.Id);
    }

    [Fact]
    public async Task UpdateProgress_ConversionFails_UsesFallbackProgress()
    {
        var kepubify = Substitute.For<IKepubifyConverterService>();
        kepubify.ConvertEpubToKepub(Arg.Any<string>(), Arg.Any<string>(), Arg.Any<CancellationToken>()).Returns(false);

        var (unitOfWork, ctx, mapper) = await CreateDatabase();
        await SetupCollection(ctx);

        var chapter = await ctx.Chapter.Include(c => c.Files).FirstAsync();
        chapter.Files.Add(new MangaFileBuilder("/books/a.epub", MangaFormat.Epub).Build());
        await ctx.SaveChangesAsync();

        var reader = Substitute.For<IReaderService>();
        reader.SaveReadingProgress(Arg.Any<ProgressDto>(), Arg.Any<int>(), Arg.Any<bool>(), Arg.Any<CancellationToken>()).Returns(true);
        var book = Substitute.For<IBookService>();
        book.GetPageForFile("/books/a.epub", "OEBPS/chapter.xhtml").Returns(5);

        kepubify.KepubifySupported.Returns(true);
        kepubify.BuildKepubifyPath(Arg.Any<int>()).Returns("/temp/a.kepub.epub");

        var state = new KoboReadingStateDto
        {
            EntitlementId = chapter.Id.ToString(),
            StatusInfo = new KoboStatusInfoDto { Status = KoboReadStatus.Reading },
            CurrentBookmark = new KoboBookmarkDto
            {
                Location = new KoboLocationDto { Source = "OEBPS/chapter.xhtml", Value = "kobo.1.1" },
            },
        };

        var service = SetupSyncService(unitOfWork, mapper, reader, book, kepubifyConverterService: kepubify);

        var result = await service.SaveProgress(1, chapter.Id, state, CancellationToken.None);

        Assert.Equal(KoboRequestResult.Success, result.RequestResult);
        await book.DidNotReceive().GetDocumentAsync(Arg.Any<string>(), Arg.Any<string>(), Arg.Any<int?>());
        await reader.Received(1).SaveReadingProgress(Arg.Is<ProgressDto>(p => p.PageNum == 5 && p.BookScrollId == null && p.KoboSpan == "kobo.1.1"),
            1, false, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task AccumulateProgressChanges_DoesntLoop()
    {
        var (unitOfWork, ctx, mapper) = await CreateDatabase();
        var koboSyncService = SetupSyncService(unitOfWork, mapper);

        await SetupCollection(ctx);

        var syncPreferences = new AppUserKoboSyncPreferences {SyncItemLimit = 1, LibrarySyncEnabled = true};

        var series1 = await ctx.Series.Includes(SeriesIncludes.Chapters).FirstAsync();
        var series2 = new SeriesBuilder("The Moon on a Rainy Night")
            .WithLibraryId(1)
            .WithFormat(MangaFormat.Epub)
            .WithVolume(new VolumeBuilder("1")
                .WithChapter(new ChapterBuilder(ParserConstants.LooseLeafVolume)
                    .Build())
                .Build())
            .Build();
        ctx.Series.Add(series2);
        await ctx.SaveChangesAsync();

        ctx.AppUserProgresses.Add(new AppUserProgress
        {
            PagesRead = 2,
            SeriesId = series1.Id,
            LibraryId = 1,
            ChapterId = series1.Volumes.First().Chapters.First().Id,
            AppUserId = 1
        });
        ctx.AppUserProgresses.Add(new AppUserProgress
        {
            PagesRead = 2,
            SeriesId = series2.Id,
            LibraryId = 1,
            ChapterId = series2.Volumes.First().Chapters.First().Id,
            AppUserId = 1
        });

        await ctx.SaveChangesAsync();

        var syncPoint = new KoboSyncPoint
        {
            // Chapters already synced, so the progress changes get the whole limit
            ChapterIds = await ctx.Chapter.Select(c => c.Id).ToListAsync(),
            ChapterSyncTime = DateTime.UtcNow,
        };

        var (changes, _) = await koboSyncService.GetChangesSinceAsync(1, syncPreferences, syncPoint, CancellationToken.None);
        var readingChanges = changes.Where(c => c.ChangedReadingState != null).ToList();

        Assert.Single(readingChanges);
        Assert.Equal("1", readingChanges.First().ChangedReadingState.ReadingState.EntitlementId);

        (changes, _) = await koboSyncService.GetChangesSinceAsync(1, syncPreferences, syncPoint, CancellationToken.None);
        readingChanges = changes.Where(c => c.ChangedReadingState != null).ToList();

        Assert.Single(readingChanges);
        Assert.Equal("2", readingChanges.First().ChangedReadingState.ReadingState.EntitlementId);

        (changes, _) = await koboSyncService.GetChangesSinceAsync(1, syncPreferences, syncPoint, CancellationToken.None);
        readingChanges = changes.Where(c => c.ChangedReadingState != null).ToList();

        Assert.Empty(readingChanges);
    }

    [Fact]
    public async Task AccumulateChapterChanges_LargeChangeSet()
    {
        var (unitOfWork, ctx, mapper) = await CreateDatabase();
        var koboSyncService = SetupSyncService(unitOfWork, mapper);

        await SetupCollection(ctx);

        var series2 = new SeriesBuilder("The Moon on a Rainy Night")
            .WithLibraryId(1)
            .WithFormat(MangaFormat.Epub)
            .WithVolume(new VolumeBuilder("1")
                .WithChapter(new ChapterBuilder(ParserConstants.LooseLeafVolume)
                    .Build())
                .Build())
            .Build();
        ctx.Series.Add(series2);

        var series3 = new SeriesBuilder("The Executioner and Her Way of Life")
            .WithLibraryId(1)
            .WithFormat(MangaFormat.Epub)
            .WithVolume(new VolumeBuilder("1")
                .WithChapter(new ChapterBuilder(ParserConstants.LooseLeafVolume)
                    .Build())
                .Build())
            .Build();
        var series4 = new SeriesBuilder("There, Beneath the Water")
            .WithLibraryId(1)
            .WithFormat(MangaFormat.Epub)
            .WithVolume(new VolumeBuilder("1")
                .WithChapter(new ChapterBuilder(ParserConstants.LooseLeafVolume)
                    .Build())
                .Build())
            .Build();

        ctx.Series.Add(series3);
        ctx.Series.Add(series4);

        await ctx.SaveChangesAsync();

        var col = await ctx.AppUserCollection.Includes(CollectionIncludes.Series).FirstAsync();
        col.Items.Add(series2);

        await ctx.SaveChangesAsync();

        await Task.Delay(TimeSpan.FromSeconds(1));

        var syncPreferences = new AppUserKoboSyncPreferences {SyncItemLimit = 1, ManagedCollection = 1};

        var syncPoint = new KoboSyncPoint
        {
            UserId = 1,
            ChapterIds = [],
            ChapterIndex = 0,
            ChapterSyncTime = DateTime.MinValue,
            ProgressSyncTime = DateTime.MinValue,
            ProgressSyncedUntilId = 0,
            ProgressSyncedUntilIndex = 0
        };

        var (changes, exhausted) = await koboSyncService.GetChangesSinceAsync(1, syncPreferences, syncPoint, CancellationToken.None);
        Assert.Single(changes, c => c.NewEntitlement != null);
        Assert.Equal("1", changes.First().NewEntitlement.BookEntitlement.Id);
        Assert.False(exhausted);

        (changes, _) = await koboSyncService.GetChangesSinceAsync(1, syncPreferences, syncPoint, CancellationToken.None);
        Assert.Single(changes, c => c.NewEntitlement != null);
        Assert.Equal("2", changes.First().NewEntitlement.BookEntitlement.Id);

        (changes, _) = await koboSyncService.GetChangesSinceAsync(1, syncPreferences, syncPoint, CancellationToken.None);
        Assert.DoesNotContain(changes, c => c.NewEntitlement != null);

        await Task.Delay(TimeSpan.FromSeconds(1));

        col.Items.Add(series3);
        col.Items.Add(series4);
        await ctx.SaveChangesAsync();

        (changes,  _) = await koboSyncService.GetChangesSinceAsync(1, syncPreferences, syncPoint, CancellationToken.None);
        Assert.Single(changes, c => c.NewEntitlement != null);
        Assert.Equal("3", changes.First().NewEntitlement.BookEntitlement.Id);

        (changes, exhausted) = await koboSyncService.GetChangesSinceAsync(1, syncPreferences, syncPoint, CancellationToken.None);
        Assert.Single(changes, c => c.NewEntitlement != null);
        Assert.Equal("4", changes.First().NewEntitlement.BookEntitlement.Id);
        // Chapter changes filled the limit, so progress was not checked this call
        Assert.False(exhausted);

        (changes, exhausted) = await koboSyncService.GetChangesSinceAsync(1, syncPreferences, syncPoint, CancellationToken.None);
        Assert.Empty(changes);
        Assert.True(exhausted);
    }

    [Fact]
    public async Task GetChangesSinceAsync_TotalChangesRespectSyncItemLimit()
    {
        var (unitOfWork, ctx, mapper) = await CreateDatabase();
        var koboSyncService = SetupSyncService(unitOfWork, mapper);

        await SetupCollection(ctx);

        var series2 = new SeriesBuilder("The Moon on a Rainy Night")
            .WithLibraryId(1)
            .WithFormat(MangaFormat.Epub)
            .WithVolume(new VolumeBuilder("1")
                .WithChapter(new ChapterBuilder(ParserConstants.LooseLeafVolume)
                    .Build())
                .Build())
            .Build();
        ctx.Series.Add(series2);
        await ctx.SaveChangesAsync();

        var chapters = await ctx.Chapter.Include(c => c.Volume).OrderBy(c => c.Id).ToListAsync();

        foreach (var chapter in chapters)
        {
            ctx.AppUserProgresses.Add(new AppUserProgress
            {
                PagesRead = 1,
                SeriesId = chapter.Volume.SeriesId,
                LibraryId = 1,
                ChapterId = chapter.Id,
                AppUserId = 1,
            });
        }

        await ctx.SaveChangesAsync();

        var syncPreferences = new AppUserKoboSyncPreferences {SyncItemLimit = 2, LibrarySyncEnabled = true};
        var syncPoint = new KoboSyncPoint();

        var syncItems = new List<KoboSyncItem>();
        var exhausted = false;
        for (var i = 0; i < 10 && !exhausted; i++)
        {
            var (changes, isExhausted) = await koboSyncService.GetChangesSinceAsync(1, syncPreferences, syncPoint, CancellationToken.None);

            Assert.True(changes.Count <= syncPreferences.SyncItemLimit);
            syncItems.AddRange(changes);
            exhausted = isExhausted;
        }

        Assert.True(exhausted);
        Assert.Equal(2, syncItems.Count(c => c.NewEntitlement != null));
        Assert.Equal(2, syncItems.Count(c => c.ChangedReadingState != null));
    }

    [Fact]
    public async Task GetChangesSinceAsync_CollectionChangesAreExhausted()
    {
        var (unitOfWork, ctx, mapper) = await CreateDatabase();
        var koboSyncService = SetupSyncService(unitOfWork, mapper);

        await SetupCollection(ctx);

        var syncPreferences = new AppUserKoboSyncPreferences {CollectionSyncEnabled = true};
        var syncPoint = new KoboSyncPoint();

        var (changes, exhausted) = await koboSyncService.GetChangesSinceAsync(1, syncPreferences, syncPoint, CancellationToken.None);

        Assert.Contains(changes, c => c.NewTag?.Tag.Id == "col:1");
        Assert.True(exhausted);

        (changes, exhausted) = await koboSyncService.GetChangesSinceAsync(1, syncPreferences, syncPoint, CancellationToken.None);

        Assert.Empty(changes);
        Assert.True(exhausted);
    }

    [Fact]
    public async Task GetChangesSinceAsync_OnDeckTag_HoldsContinuePoint()
    {
        var (unitOfWork, ctx, mapper) = await CreateDatabase();
        var koboSyncService = SetupSyncService(unitOfWork, mapper);

        var library = await ctx.Library.FirstAsync();
        var series = new SeriesBuilder("Spice and Wolf")
            .WithLibraryId(1)
            .WithFormat(MangaFormat.Epub)
            .WithVolume(new VolumeBuilder("1")
                .WithChapter(new ChapterBuilder(ParserConstants.LooseLeafVolume)
                    .WithTitle("Spice and Wolf")
                    .WithPages(10)
                    .Build())
                .Build())
            .WithVolume(new VolumeBuilder("2")
                .WithChapter(new ChapterBuilder(ParserConstants.LooseLeafVolume)
                    .WithTitle("Spice and Wolf")
                    .Build())
                .Build())
            .Build();

        var user = new AppUserBuilder("Amelia", "amelia@localhost")
            .WithLibrary(library)
            .WithRole(PolicyConstants.AdminRole)
            .Build();

        ctx.Series.Add(series);
        ctx.AppUser.Add(user);

        await ctx.SaveChangesAsync();

        var syncPreferences = new AppUserKoboSyncPreferences {LibrarySyncEnabled = true, CreateOnDeckCollection = true};

        var syncPoint = new KoboSyncPoint();
        var syncItems = new List<KoboSyncItem>();

        // Process items added
        await koboSyncService.GetChangesSinceAsync(user.Id, syncPreferences, syncPoint, CancellationToken.None);

        ctx.AppUserProgresses.Add(new AppUserProgress
        {
            PagesRead = 1,
            SeriesId = series.Id,
            LibraryId = 1,
            ChapterId = series.Volumes.First().Chapters.First().Id,
            AppUserId = user.Id,
        });

        await ctx.SaveChangesAsync();

        (syncItems, _) = await koboSyncService.GetChangesSinceAsync(user.Id, syncPreferences, syncPoint, CancellationToken.None);
        var onDeckTag = syncItems.Single(c => c.NewTag?.Tag.Id == "col:on-deck").NewTag!.Tag;

        // The continue point is the partially read chapter; the untouched chapter after it is not what the user is on
        var partiallyReadChapter = series.Volumes.First().Chapters.First();
        var unreadChapter = series.Volumes.SelectMany(v => v.Chapters).Single(c => c.Id != partiallyReadChapter.Id);
        Assert.Single(onDeckTag.Items);
        Assert.Equal(partiallyReadChapter.Id.ToString(), onDeckTag.Items.Single().RevisionId);
        Assert.DoesNotContain(onDeckTag.Items, i => i.RevisionId == unreadChapter.Id.ToString());

        await ctx.AppUserProgresses.ExecuteDeleteAsync();

        (syncItems, _) = await koboSyncService.GetChangesSinceAsync(user.Id, syncPreferences, syncPoint, CancellationToken.None);
        Assert.Contains(syncItems, c => c.DeletedTag?.Tag.Id == "col:on-deck");

        (syncItems, _) = await koboSyncService.GetChangesSinceAsync(user.Id, syncPreferences, syncPoint, CancellationToken.None);
        Assert.Empty(syncItems);
    }

    [Fact]
    public async Task GetChangesSinceAsync_OnDeckTag_HoldsFirstUnreadChapterAfterFullyReadOnes()
    {
        var (unitOfWork, ctx, mapper) = await CreateDatabase();
        var koboSyncService = SetupSyncService(unitOfWork, mapper);

        var user = await AddOnDeckUser(ctx);
        var series = await AddVolumeSeries(ctx, "Spice and Wolf", 6);

        var volumes = series.Volumes.ToList();

        var syncPreferences = new AppUserKoboSyncPreferences {LibrarySyncEnabled = true, CreateOnDeckCollection = true};
        var syncPoint = new KoboSyncPoint();

        await koboSyncService.GetChangesSinceAsync(user.Id, syncPreferences, syncPoint, CancellationToken.None);

        // Volumes 1-3 are read to completion, 4-6 are untouched
        foreach (var volume in volumes.Take(3))
        {
            AddProgress(ctx, user, series, volume, volume.Chapters.Single().Pages);
        }
        await ctx.SaveChangesAsync();

        var (changes, _) = await koboSyncService.GetChangesSinceAsync(user.Id, syncPreferences, syncPoint, CancellationToken.None);

        var onDeckTag = GetOnDeckTag(changes);
        var volume4Chapter = volumes[3].Chapters.Single();
        Assert.Equal([volume4Chapter.Id.ToString()], onDeckTag.Items.Select(i => i.RevisionId));
    }

    [Fact]
    public async Task GetChangesSinceAsync_OnDeckTag_HoldsStartedChapterAfterFullyReadOnes()
    {
        var (unitOfWork, ctx, mapper) = await CreateDatabase();
        var koboSyncService = SetupSyncService(unitOfWork, mapper);

        var user = await AddOnDeckUser(ctx);
        var series = await AddVolumeSeries(ctx, "Spice and Wolf", 6);

        var volumes = series.Volumes.ToList();

        var syncPreferences = new AppUserKoboSyncPreferences {LibrarySyncEnabled = true, CreateOnDeckCollection = true};
        var syncPoint = new KoboSyncPoint();

        await koboSyncService.GetChangesSinceAsync(user.Id, syncPreferences, syncPoint, CancellationToken.None);

        AddProgress(ctx, user, series, volumes[0], volumes[0].Chapters.Single().Pages);
        AddProgress(ctx, user, series, volumes[1], volumes[1].Chapters.Single().Pages);
        AddProgress(ctx, user, series, volumes[2], 3);
        await ctx.SaveChangesAsync();

        var (changes, _) = await koboSyncService.GetChangesSinceAsync(user.Id, syncPreferences, syncPoint, CancellationToken.None);

        var onDeckTag = GetOnDeckTag(changes);
        var volume3Chapter = volumes[2].Chapters.Single();
        Assert.Equal([volume3Chapter.Id.ToString()], onDeckTag.Items.Select(i => i.RevisionId));
    }

    [Fact]
    public async Task GetChangesSinceAsync_OnDeckTag_HoldsUnreadChapterBeforePartiallyReadOne()
    {
        var (unitOfWork, ctx, mapper) = await CreateDatabase();
        var koboSyncService = SetupSyncService(unitOfWork, mapper);

        var user = await AddOnDeckUser(ctx);
        var series = await AddVolumeSeries(ctx, "Spice and Wolf", 6);

        var volumes = series.Volumes.ToList();

        var syncPreferences = new AppUserKoboSyncPreferences {LibrarySyncEnabled = true, CreateOnDeckCollection = true};
        var syncPoint = new KoboSyncPoint();

        await koboSyncService.GetChangesSinceAsync(user.Id, syncPreferences, syncPoint, CancellationToken.None);

        // Volume 3 is unread
        AddProgress(ctx, user, series, volumes[0], volumes[0].Chapters.Single().Pages);
        AddProgress(ctx, user, series, volumes[1], volumes[1].Chapters.Single().Pages);
        AddProgress(ctx, user, series, volumes[3], 3);
        await ctx.SaveChangesAsync();

        var (changes, _) = await koboSyncService.GetChangesSinceAsync(user.Id, syncPreferences, syncPoint, CancellationToken.None);

        var onDeckTag = GetOnDeckTag(changes);
        var volume3Chapter = volumes[2].Chapters.Single();
        Assert.Equal([volume3Chapter.Id.ToString()], onDeckTag.Items.Select(i => i.RevisionId));
    }

    [Fact]
    public async Task GetChangesSinceAsync_OnDeckTag_HoldsContinuePointOfEverySeries()
    {
        var (unitOfWork, ctx, mapper) = await CreateDatabase();
        var koboSyncService = SetupSyncService(unitOfWork, mapper);

        var user = await AddOnDeckUser(ctx);
        var spiceAndWolf = await AddVolumeSeries(ctx, "Spice and Wolf", 6);
        var adachiAndShimamura = await AddVolumeSeries(ctx, "Adachi and Shimamura", 6);

        var syncPreferences = new AppUserKoboSyncPreferences {LibrarySyncEnabled = true, CreateOnDeckCollection = true};
        var syncPoint = new KoboSyncPoint();

        await koboSyncService.GetChangesSinceAsync(user.Id, syncPreferences, syncPoint, CancellationToken.None);

        // 1-2 of the first series, 1-4 of the second
        foreach (var volume in spiceAndWolf.Volumes.Take(2))
        {
            AddProgress(ctx, user, spiceAndWolf, volume, volume.Chapters.Single().Pages);
        }
        foreach (var volume in adachiAndShimamura.Volumes.Take(4))
        {
            AddProgress(ctx, user, adachiAndShimamura, volume, volume.Chapters.Single().Pages);
        }
        await ctx.SaveChangesAsync();

        var (changes, _) = await koboSyncService.GetChangesSinceAsync(user.Id, syncPreferences, syncPoint, CancellationToken.None);

        var onDeckTag = GetOnDeckTag(changes);
        var spiceAndWolfChapter3 = spiceAndWolf.Volumes[2].Chapters.Single();
        var adachiAndShimamura3 = adachiAndShimamura.Volumes[4].Chapters.Single();

        Assert.Equal(2, onDeckTag.Items.Count);
        Assert.Contains(onDeckTag.Items, i => i.RevisionId == spiceAndWolfChapter3.Id.ToString());
        Assert.Contains(onDeckTag.Items, i => i.RevisionId == adachiAndShimamura3.Id.ToString());
    }

    private static async Task<Series> AddVolumeSeries(IDataContext ctx, string name, int volumeCount)
    {
        var library = await ctx.Library.FirstAsync();

        var builder = new SeriesBuilder(name)
            .WithLibraryId(library.Id)
            .WithFormat(MangaFormat.Epub);

        for (var volumeNumber = 1; volumeNumber <= volumeCount; volumeNumber++)
        {
            var number = volumeNumber.ToString(CultureInfo.InvariantCulture);
            builder.WithVolume(new VolumeBuilder(number)
                .WithChapter(new ChapterBuilder(number).WithPages(10).Build())
                .Build());
        }

        var series = builder.Build();

        ctx.Series.Add(series);
        await ctx.SaveChangesAsync();

        return series;
    }

    private static async Task<AppUser> AddOnDeckUser(IDataContext ctx)
    {
        var library = await ctx.Library.FirstAsync();

        var user = new AppUserBuilder("Amelia", "amelia@localhost")
            .WithLibrary(library)
            .WithRole(PolicyConstants.AdminRole)
            .Build();

        ctx.AppUser.Add(user);
        await ctx.SaveChangesAsync();

        return user;
    }

    private static void AddProgress(IDataContext ctx, AppUser user, Series series, Volume volume, int pagesRead)
    {
        ctx.AppUserProgresses.Add(new AppUserProgress
        {
            PagesRead = pagesRead,
            SeriesId = series.Id,
            LibraryId = series.LibraryId,
            ChapterId = volume.Chapters.Single().Id,
            AppUserId = user.Id,
        });
    }

    private static KoboTagDto GetOnDeckTag(IEnumerable<KoboSyncItem> changes)
    {
        var item = Assert.Single(changes, c => c.NewTag?.Tag.Id == OnDeckTagId || c.ChangedTag?.Tag.Id == OnDeckTagId);
        return (item.NewTag ?? item.ChangedTag!).Tag;
    }

    [Fact]
    public async Task GetChangesSinceAsync_OnDeckReportsExhaustedWithZeroBudgetWhenNoPendingChange()
    {
        var (unitOfWork, ctx, mapper, user, _, list1, list2) = await SetupReadingListsAndOnDeck();
        var koboSyncService = SetupSyncService(unitOfWork, mapper);

        var syncPreferences = new AppUserKoboSyncPreferences
        {
            LibrarySyncEnabled = true,
            ReadingListSyncEnabled = true,
            CreateOnDeckCollection = false,
            SyncItemLimit = 2,
        };

        var chapter = await ctx.Chapter.FirstAsync();
        var syncPoint = new KoboSyncPoint
        {
            ChapterIds = [chapter.Id],
            ChapterSyncTime = DateTime.UtcNow,
            ProgressSyncTime = DateTime.UtcNow,
        };

        var (changes, exhausted) = await koboSyncService.GetChangesSinceAsync(user.Id, syncPreferences, syncPoint, CancellationToken.None);

        Assert.Equal(2, changes.Count(c => c.NewTag != null));
        Assert.True(exhausted);
        Assert.Equal(0, syncPoint.ReadingListsSyncedUntilIndex);
    }

    [Fact]
    public async Task GetChangesSinceAsync_ReadingListEditDuringOnDeckContinuationIsNotSkipped()
    {
        var (unitOfWork, ctx, mapper, user, _, list1, list2) = await SetupReadingListsAndOnDeck();
        var koboSyncService = SetupSyncService(unitOfWork, mapper);

        var syncPreferences = new AppUserKoboSyncPreferences
        {
            LibrarySyncEnabled = true,
            ReadingListSyncEnabled = true,
            CreateOnDeckCollection = true,
            SyncItemLimit = 2,
        };

        var chapter = await ctx.Chapter.FirstAsync();
        var syncPoint = new KoboSyncPoint
        {
            ChapterIds = [chapter.Id],
            ChapterSyncTime = DateTime.UtcNow,
            ProgressSyncTime = DateTime.UtcNow,
        };

        var (changes, exhausted) = await koboSyncService.GetChangesSinceAsync(user.Id, syncPreferences, syncPoint, CancellationToken.None);

        Assert.Equal(2, changes.Count(c => c.NewTag?.Tag.Id?.StartsWith("rl:") == true));
        Assert.False(exhausted);
        Assert.Equal(0, syncPoint.ReadingListsSyncedUntilIndex);

        list1.Title = "List 1 (edited)";
        await ctx.SaveChangesAsync();

        (changes, _) = await koboSyncService.GetChangesSinceAsync(user.Id, syncPreferences, syncPoint, CancellationToken.None);
        Assert.Contains(changes, c => c.ChangedTag?.Tag.Id == $"rl:{list1.Id}");
    }

    [Fact]
    public async Task GetChangesSinceAsync_ReorderResendsSiblingsWhoseRankChanged()
    {
        var (unitOfWork, ctx, mapper) = await CreateDatabase();
        var koboSyncService = SetupSyncService(unitOfWork, mapper);

        var library = await ctx.Library.FirstAsync();
        var series = new SeriesBuilder("Spice and Wolf")
            .WithLibraryId(1)
            .WithFormat(MangaFormat.Epub)
            .WithVolume(new VolumeBuilder("1")
                .WithChapter(new ChapterBuilder("A").WithSortOrder(1).WithPages(10).Build())
                .WithChapter(new ChapterBuilder("B").WithSortOrder(2).WithPages(10).Build())
                .Build())
            .Build();

        var user = new AppUserBuilder("Amelia", "amelia@localhost")
            .WithLibrary(library)
            .WithRole(PolicyConstants.AdminRole)
            .Build();

        ctx.Series.Add(series);
        ctx.AppUser.Add(user);
        await ctx.SaveChangesAsync();

        var syncPreferences = new AppUserKoboSyncPreferences { LibrarySyncEnabled = true };
        var syncPoint = new KoboSyncPoint();

        var chapterA = series.Volumes.First().Chapters.Single(c => c.Title == "A");
        var chapterB = series.Volumes.First().Chapters.Single(c => c.Title == "B");

        var (changes, _) = await koboSyncService.GetChangesSinceAsync(user.Id, syncPreferences, syncPoint, CancellationToken.None);
        Assert.Equal(2, changes.Count(c => c.NewEntitlement != null));
        Assert.Equal(1, syncPoint.ChapterPositions[chapterA.Id]);
        Assert.Equal(2, syncPoint.ChapterPositions[chapterB.Id]);

        // A & B need an update as their positions will switch
        chapterB.SortOrder = 0;
        await ctx.SaveChangesAsync();

        (changes, _) = await koboSyncService.GetChangesSinceAsync(user.Id, syncPreferences, syncPoint, CancellationToken.None);

        var sent = changes
            .Select(c => c.ChangedEntitlement ?? c.NewEntitlement)
            .Where(e => e != null)
            .ToDictionary(e => int.Parse(e!.BookEntitlement.Id), e => e.BookMetadata.Series!.NumberFloat);
        Assert.Equal(2, sent.Count);
        Assert.Equal(1f, sent[chapterB.Id]);
        Assert.Equal(2f, sent[chapterA.Id]);

        // A will need an update, B doesn't. Position stays the same
        chapterA.TitleName = "A (renamed)";
        await ctx.SaveChangesAsync();

        (changes, _) = await koboSyncService.GetChangesSinceAsync(user.Id, syncPreferences, syncPoint, CancellationToken.None);

        sent = changes
            .Select(c => c.ChangedEntitlement ?? c.NewEntitlement)
            .Where(e => e != null)
            .ToDictionary(e => int.Parse(e!.BookEntitlement.Id), e => e.BookMetadata.Series!.NumberFloat);
        Assert.Single(sent);
        Assert.True(sent.ContainsKey(chapterA.Id));
    }

    [Theory]
    [MemberData(nameof(HostileText.Indexes), MemberType = typeof(HostileText))]
    public async Task GetChangesSinceAsync_HostileText_SyncsAndSerializes(int index)
    {
        var (name, text) = HostileText.Cases[index];
        var (unitOfWork, ctx, mapper) = await CreateDatabase();
        var koboSyncService = SetupSyncService(unitOfWork, mapper);

        var library = await ctx.Library.FirstAsync();
        var chapter = new ChapterBuilder("1").WithPages(10).Build();
        chapter.TitleName = text;
        chapter.Summary = text;
        var series = new SeriesBuilder(text)
            .WithLibraryId(1)
            .WithFormat(MangaFormat.Epub)
            .WithVolume(new VolumeBuilder("1").WithChapter(chapter).WithChapter(new ChapterBuilder("2").WithPages(10).Build()).Build())
            .Build();

        var user = new AppUserBuilder("Amelia", "amelia@localhost")
            .WithLibrary(library)
            .WithRole(PolicyConstants.AdminRole)
            .Build();

        ctx.Series.Add(series);
        ctx.AppUser.Add(user);
        await ctx.SaveChangesAsync();

        var syncPreferences = new AppUserKoboSyncPreferences { LibrarySyncEnabled = true };
        var (changes, _) = await koboSyncService.GetChangesSinceAsync(user.Id, syncPreferences, new KoboSyncPoint(), CancellationToken.None);

        var book = Assert.Single(changes, c => c.NewEntitlement?.BookEntitlement.Id == chapter.Id.ToString()).NewEntitlement!;
        var json = JsonSerializer.Serialize(changes, KoboJsonOptions.JsonSerializerOptions);

        testOutputHelper.WriteLine($"{name}: title '{book.BookMetadata.Title}', series '{book.BookMetadata.Series?.Name}' / '{book.BookMetadata.Series?.Number}', json {json.Length} chars");

        // SQLite stores UTF-8, so a lone surrogate comes back as U+FFFD
        var stored = await ctx.Chapter.AsNoTracking().Where(c => c.Id == chapter.Id).Select(c => c.TitleName).SingleAsync();
        Assert.Equal(stored, book.BookMetadata.Title);
    }

    [Fact]
    public async Task GetChangesSinceAsync_ZeroPageChapterWithProgress_Serializes()
    {
        var (unitOfWork, ctx, mapper) = await CreateDatabase();
        var koboSyncService = SetupSyncService(unitOfWork, mapper);

        var library = await ctx.Library.FirstAsync();
        var series = new SeriesBuilder("Empty")
            .WithLibraryId(1)
            .WithFormat(MangaFormat.Epub)
            .WithVolume(new VolumeBuilder("1").WithChapter(new ChapterBuilder("1").WithPages(0).Build()).Build())
            .Build();

        var user = new AppUserBuilder("Amelia", "amelia@localhost")
            .WithLibrary(library)
            .WithRole(PolicyConstants.AdminRole)
            .Build();

        ctx.Series.Add(series);
        ctx.AppUser.Add(user);
        await ctx.SaveChangesAsync();

        AddProgress(ctx, user, series, series.Volumes.First(), 0);
        await ctx.SaveChangesAsync();

        var syncPreferences = new AppUserKoboSyncPreferences { LibrarySyncEnabled = true };
        var (changes, _) = await koboSyncService.GetChangesSinceAsync(user.Id, syncPreferences, new KoboSyncPoint(), CancellationToken.None);

        Assert.NotEmpty(changes);
        Assert.NotEmpty(JsonSerializer.Serialize(changes, KoboJsonOptions.JsonSerializerOptions));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task GetChangesSinceAsync_ReadingState_UsesUtcDates(bool hasProgress)
    {
        var (unitOfWork, ctx, mapper) = await CreateDatabase();
        var koboSyncService = SetupSyncService(unitOfWork, mapper);

        var library = await ctx.Library.FirstAsync();
        var series = new SeriesBuilder("Spice and Wolf")
            .WithLibraryId(1)
            .WithFormat(MangaFormat.Epub)
            .WithVolume(new VolumeBuilder("1").WithChapter(new ChapterBuilder("1").WithPages(10).Build()).Build())
            .Build();
        var user = new AppUserBuilder("Amelia", "amelia@localhost")
            .WithLibrary(library)
            .WithRole(PolicyConstants.AdminRole)
            .Build();

        ctx.Series.Add(series);
        ctx.AppUser.Add(user);
        await ctx.SaveChangesAsync();

        if (hasProgress)
        {
            AddProgress(ctx, user, series, series.Volumes.First(), 5);
            await ctx.SaveChangesAsync();
        }

        // local is not UTC!
        var local = new DateTime(2025, 1, 1, 9, 0, 0);
        var utc = new DateTime(2025, 1, 1, 0, 0, 0);
        await ctx.Chapter.ExecuteUpdateAsync(s => s.SetProperty(c => c.Created, local).SetProperty(c => c.CreatedUtc, utc));
        await ctx.AppUserProgresses.ExecuteUpdateAsync(s => s
            .SetProperty(p => p.Created, local).SetProperty(p => p.CreatedUtc, utc)
            .SetProperty(p => p.LastModified, local).SetProperty(p => p.LastModifiedUtc, utc));
        ctx.ChangeTracker.Clear();

        var syncPreferences = new AppUserKoboSyncPreferences { LibrarySyncEnabled = true };
        var (changes, _) = await koboSyncService.GetChangesSinceAsync(user.Id, syncPreferences, new KoboSyncPoint(), CancellationToken.None);

        var state = Assert.Single(changes, c => c.NewEntitlement != null).NewEntitlement!.ReadingState!;
        Assert.Equal(utc, state.Created);
        Assert.Equal(utc, state.LastModified);
        Assert.Equal(utc, state.PriorityTimestamp);
        Assert.Equal(utc, state.CurrentBookmark.LastModified);
        Assert.Equal(utc, state.Statistics.LastModified);
        Assert.Equal(utc, state.StatusInfo.LastModified);
    }

    [Fact]
    public async Task GetChangesSinceAsync_ReadingListTag_LeavesOutItemsFromOtherLibraries()
    {
        var (unitOfWork, ctx, mapper) = await CreateDatabase();
        var koboSyncService = SetupSyncService(unitOfWork, mapper);

        var library = await ctx.Library.FirstAsync();
        var otherLibrary = new LibraryBuilder("Other", LibraryType.Comic).Build();
        ctx.Library.Add(otherLibrary);
        await ctx.SaveChangesAsync();

        var visible = new SeriesBuilder("Visible")
            .WithLibraryId(library.Id)
            .WithFormat(MangaFormat.Epub)
            .WithVolume(new VolumeBuilder("1").WithChapter(new ChapterBuilder("1").WithPages(10).Build()).Build())
            .Build();
        var hidden = new SeriesBuilder("Hidden")
            .WithLibraryId(otherLibrary.Id)
            .WithFormat(MangaFormat.Epub)
            .WithVolume(new VolumeBuilder("1").WithChapter(new ChapterBuilder("1").WithPages(10).Build()).Build())
            .Build();

        var user = new AppUserBuilder("Amelia", "amelia@localhost")
            .WithLibrary(library)
            .WithRole(PolicyConstants.AdminRole)
            .Build();

        ctx.Series.AddRange(visible, hidden);
        ctx.AppUser.Add(user);
        await ctx.SaveChangesAsync();

        var visibleChapter = visible.Volumes.First().Chapters.Single();
        var hiddenChapter = hidden.Volumes.First().Chapters.Single();
        ctx.ReadingList.Add(new ReadingListBuilder("Mixed")
            .WithAppUserId(user.Id)
            .WithItem(new ReadingListItemBuilder(0, visible.Id, visible.Volumes.First().Id, visibleChapter.Id).Build())
            .WithItem(new ReadingListItemBuilder(1, hidden.Id, hidden.Volumes.First().Id, hiddenChapter.Id).Build())
            .Build());
        await ctx.SaveChangesAsync();

        var syncPreferences = new AppUserKoboSyncPreferences { ReadingListSyncEnabled = true };
        var (changes, _) = await koboSyncService.GetChangesSinceAsync(user.Id, syncPreferences, new KoboSyncPoint(), CancellationToken.None);

        var tag = Assert.Single(changes, c => c.NewTag?.Tag.Id?.StartsWith("rl:") == true).NewTag!.Tag;
        var item = Assert.Single(tag.Items!);
        Assert.Equal(visibleChapter.Id.ToString(), item.RevisionId);
    }

    [Fact]
    public async Task GetChangesSinceAsync_ReadingListWithPartOfASeries_SyncsOnlyListedChapter()
    {
        var (unitOfWork, ctx, mapper) = await CreateDatabase();
        var koboSyncService = SetupSyncService(unitOfWork, mapper);

        var library = await ctx.Library.FirstAsync();
        var series = new SeriesBuilder("Chew")
            .WithLibraryId(1)
            .WithFormat(MangaFormat.Epub)
            .WithVolume(new VolumeBuilder("1").WithChapter(new ChapterBuilder("A").WithPages(10).Build()).Build())
            .WithVolume(new VolumeBuilder("5").WithChapter(new ChapterBuilder("B").WithPages(10).Build()).Build())
            .Build();

        var user = new AppUserBuilder("Amelia", "amelia@localhost")
            .WithLibrary(library)
            .WithRole(PolicyConstants.AdminRole)
            .Build();

        ctx.Series.Add(series);
        ctx.AppUser.Add(user);
        await ctx.SaveChangesAsync();

        var volume5 = series.Volumes.Single(v => v.Name == "5");
        var listed = volume5.Chapters.Single();
        ctx.ReadingList.Add(new ReadingListBuilder("Comics")
            .WithAppUserId(user.Id)
            .WithItem(new ReadingListItemBuilder(0, series.Id, volume5.Id, listed.Id).Build())
            .Build());
        await ctx.SaveChangesAsync();

        var syncPreferences = new AppUserKoboSyncPreferences { ReadingListSyncEnabled = true };
        var syncPoint = new KoboSyncPoint();

        var (changes, _) = await koboSyncService.GetChangesSinceAsync(user.Id, syncPreferences, syncPoint, CancellationToken.None);

        var book = Assert.Single(changes, c => c.NewEntitlement != null);
        Assert.Equal(listed.Id.ToString(), book.NewEntitlement!.BookEntitlement.Id);
    }

    private async Task<(IUnitOfWork, IDataContext, IMapper, AppUser, Series, ReadingList, ReadingList)> SetupReadingListsAndOnDeck()
    {
        var (unitOfWork, ctx, mapper) = await CreateDatabase();

        var library = await ctx.Library.FirstAsync();
        var series = new SeriesBuilder("Spice and Wolf")
            .WithLibraryId(1)
            .WithFormat(MangaFormat.Epub)
            .WithVolume(new VolumeBuilder("1")
                .WithChapter(new ChapterBuilder(ParserConstants.LooseLeafVolume)
                    .WithTitle("Spice and Wolf")
                    .WithPages(10)
                    .Build())
                .Build())
            .Build();

        var user = new AppUserBuilder("Amelia", "amelia@localhost")
            .WithLibrary(library)
            .WithRole(PolicyConstants.AdminRole)
            .Build();

        ctx.Series.Add(series);
        ctx.AppUser.Add(user);
        await ctx.SaveChangesAsync();

        var chapter = series.Volumes.First().Chapters.First();

        ctx.AppUserProgresses.Add(new AppUserProgress
        {
            PagesRead = 1,
            SeriesId = series.Id,
            LibraryId = 1,
            ChapterId = chapter.Id,
            AppUserId = user.Id,
        });

        var list1 = new ReadingListBuilder("List 1")
            .WithAppUserId(user.Id)
            .WithItem(new ReadingListItemBuilder(0, series.Id, series.Volumes.First().Id, chapter.Id).Build())
            .Build();
        var list2 = new ReadingListBuilder("List 2")
            .WithAppUserId(user.Id)
            .WithItem(new ReadingListItemBuilder(0, series.Id, series.Volumes.First().Id, chapter.Id).Build())
            .Build();
        ctx.ReadingList.Add(list1);
        ctx.ReadingList.Add(list2);
        await ctx.SaveChangesAsync();

        return (unitOfWork, ctx, mapper, user, series, list1, list2);
    }

    [Fact]
    public async Task BuildBookMetadata_OrdersSeriesByDefaultChapterOrdering()
    {
        var (unitOfWork, ctx, mapper) = await CreateDatabase();
        var koboSyncService = SetupSyncService(unitOfWork, mapper);

        var library = await ctx.Library.FirstAsync();
        var user = new AppUserBuilder("Amelia", "amelia@localhost").WithLibrary(library).Build();

        var series = new SeriesBuilder("Spice and Wolf")
            .WithLibraryId(1)
            .WithFormat(MangaFormat.Epub)
            .WithVolume(new VolumeBuilder("2")
                .WithChapter(new ChapterBuilder("7").WithSortOrder(0).Build())
                .WithChapter(new ChapterBuilder("10").WithSortOrder(0).Build())
                .Build())
            .WithVolume(new VolumeBuilder("1")
                .WithChapter(new ChapterBuilder("5").WithSortOrder(0).Build())
                .Build())
            .Build();

        ctx.Series.Add(series);
        ctx.Users.Add(user);
        await ctx.SaveChangesAsync();

        var volume1Chapter = series.Volumes.Single(v => v.MinNumber.Is(1f)).Chapters.Single();
        var volume2Chapters = series.Volumes.Single(v => v.MinNumber.Is(2f)).Chapters.ToList();

        var metadata = await koboSyncService.BuildBookMetadata(
            series.Volumes.SelectMany(v => v.Chapters).Select(c => c.Id), CancellationToken.None);

        Assert.Equal(3, metadata.Count);

        Assert.Equal(1f, metadata[volume1Chapter.Id].Series!.NumberFloat);

        var chapter7 = volume2Chapters.Single(c => c.Title == "7");
        var chapter10 = volume2Chapters.Single(c => c.Title == "10");
        Assert.Equal(2f, metadata[chapter7.Id].Series!.NumberFloat);
        Assert.Equal(3f, metadata[chapter10.Id].Series!.NumberFloat);
    }

    [Fact]
    public async Task BuildBookMetadata_OrdersLooseLeafAndSpecialVolumesLast()
    {
        var (unitOfWork, ctx, mapper) = await CreateDatabase();
        var koboSyncService = SetupSyncService(unitOfWork, mapper);

        var library = await ctx.Library.FirstAsync();
        var user = new AppUserBuilder("Amelia", "amelia@localhost").WithLibrary(library).Build();

        var series = new SeriesBuilder("Spice and Wolf")
            .WithLibraryId(1)
            .WithFormat(MangaFormat.Epub)
            .WithVolume(new VolumeBuilder(ParserConstants.SpecialVolume)
                .WithChapter(new ChapterBuilder("2")
                    .WithTitle("Omake")
                    .WithIsSpecial(true)
                    .WithSortOrder(0)
                    .Build())
                .Build())
            .WithVolume(new VolumeBuilder(ParserConstants.LooseLeafVolume)
                .WithChapter(new ChapterBuilder("3").WithSortOrder(0).Build())
                .Build())
            .WithVolume(new VolumeBuilder("1")
                .WithChapter(new ChapterBuilder("9").WithSortOrder(0).Build())
                .Build())
            .Build();

        ctx.Series.Add(series);
        ctx.Users.Add(user);
        await ctx.SaveChangesAsync();

        var regularChapter = series.Volumes.Single(v => v.MinNumber.Is(1f)).Chapters.Single();
        var looseLeafChapter = series.Volumes
            .Single(v => v.MinNumber.Is(ParserConstants.LooseLeafVolumeNumber)).Chapters.Single();
        var specialChapter = series.Volumes
            .Single(v => v.MinNumber.Is(ParserConstants.SpecialVolumeNumber)).Chapters.Single();

        var metadata = await koboSyncService.BuildBookMetadata(
            series.Volumes.SelectMany(v => v.Chapters).Select(c => c.Id), CancellationToken.None);

        // Real volumes, loose-leaf chapters, specials
        Assert.Equal(1f, metadata[regularChapter.Id].Series!.NumberFloat);
        Assert.Equal(2f, metadata[looseLeafChapter.Id].Series!.NumberFloat);
        Assert.Equal(3f, metadata[specialChapter.Id].Series!.NumberFloat);
    }

    [Fact]
    public async Task BuildBookMetadata_VolumeFile_TitledByVolumeNotPlaceholder()
    {
        var (unitOfWork, ctx, mapper) = await CreateDatabase();
        var koboSyncService = SetupSyncService(unitOfWork, mapper);

        var series = new SeriesBuilder("Triage X")
            .WithLibraryId(1)
            .WithFormat(MangaFormat.Archive)
            .WithVolume(new VolumeBuilder("22")
                .WithChapter(new ChapterBuilder(ParserConstants.DefaultChapter).WithSortOrder(0).Build())
                .Build())
            .Build();

        ctx.Series.Add(series);
        await ctx.SaveChangesAsync();

        var chapter = series.Volumes.Single().Chapters.Single();
        Assert.Equal(ParserConstants.DefaultChapter, chapter.Title);

        var metadata = await koboSyncService.BuildBookMetadata([chapter.Id], CancellationToken.None);

        Assert.Equal("Volume 22", metadata[chapter.Id].Title);
    }

    [Fact]
    public async Task BuildBookMetadata_NoSeriesForSingleBooks()
    {
        var (unitOfWork, ctx, mapper) = await CreateDatabase();
        var koboSyncService = SetupSyncService(unitOfWork, mapper);

        var library = new LibraryBuilder("Books", LibraryType.Book).Build();

        var series = new SeriesBuilder("Bury Our Bones in the Midnight Soil")
            .WithLibraryId(2)
            .WithFormat(MangaFormat.Epub)
            .WithVolume(new VolumeBuilder(ParserConstants.SpecialVolume)
                .WithChapter(new ChapterBuilder("")
                    .WithIsSpecial(true)
                    .WithTitle("Bury Our Bones in the Midnight Soil")
                    .Build())
                .Build())
            .Build();

        ctx.Library.Add(library);
        ctx.Series.Add(series);

        await ctx.SaveChangesAsync();

        var metadata = await koboSyncService.BuildBookMetadata(
            series.Volumes.SelectMany(v => v.Chapters).Select(c => c.Id), CancellationToken.None);

        Assert.Single(metadata.Values);
        Assert.Null(metadata.Values.First().Series);
    }

    [Fact]
    public async Task GetBookCoverAsync_ChapterCover_JpegWithinRequest()
    {
        await WithCoverChapters(async (service, covers) =>
        {
            var bytes = await service.GetBookCoverAsync(covers.ChapterId, "355", "530", null, false);

            using var image = Image.NewFromBuffer(bytes!);
            Assert.Equal("jpegload_buffer", image.Get("vips-loader"));
            Assert.Equal((355, 504), (image.Width, image.Height));
        });
    }

    /// <summary>
    /// A chapter numbered -100000 is the volume itself, so the Kobo shows the volume's cover
    /// </summary>
    [Fact]
    public async Task GetBookCoverAsync_VolumeOnlyChapter_UsesVolumeCover()
    {
        await WithCoverChapters(async (service, covers) =>
        {
            var bytes = await service.GetBookCoverAsync(covers.VolumeOnlyChapterId, "355", "530", null, false);

            using var image = Image.NewFromBuffer(bytes!);
            Assert.Equal((355, 355), (image.Width, image.Height));
        });
    }

    [Fact]
    public async Task GetBookCoverAsync_CoverFileMissing_Null()
    {
        await WithCoverChapters(async (service, covers) =>
        {
            File.Delete(Path.Join(covers.Directory, "chapter.jpg"));

            Assert.Null(await service.GetBookCoverAsync(covers.ChapterId, "355", "530", null, false));
        });
    }

    [Fact]
    public async Task GetBookCoverAsync_UnknownChapter_Null()
    {
        await WithCoverChapters(async (service, _) =>
        {
            Assert.Null(await service.GetBookCoverAsync(int.MaxValue, "355", "530", null, false));
        });
    }

    /// <summary>
    /// Chapter 5 has a 640x909 JPEG cover; the volume-only chapter's volume has a 400x400 PNG, so the rendered size
    /// tells which one was used
    /// </summary>
    private async Task WithCoverChapters(Func<IKoboSyncService, CoverChapters, Task> test)
    {
        var directory = Path.Join(Path.GetTempPath(), "kavita-kobo-covers-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        try
        {
            using (var black = Image.Black(640, 909, bands: 3))
            using (var red = black + new double[] { 200, 30, 30 })
            {
                red.Jpegsave(Path.Join(directory, "chapter.jpg"));
            }
            using (var black = Image.Black(400, 400, bands: 3))
            using (var blue = black + new double[] { 30, 30, 200 })
            {
                blue.Pngsave(Path.Join(directory, "volume.png"));
            }

            var (unitOfWork, ctx, mapper) = await CreateDatabase();
            var library = await ctx.Library.FirstAsync();
            var chapter = new ChapterBuilder("5").Build();
            chapter.CoverImageFile = new ImageFile { Kind = ImageKind.ChapterCover, FileName = "chapter.jpg", Origin = ImageOrigin.Scan };
            var volumeOnlyChapter = new ChapterBuilder(ParserConstants.DefaultChapter).Build();
            var volume = new VolumeBuilder("2").WithChapter(volumeOnlyChapter).Build();
            volume.CoverImageFile = new ImageFile { Kind = ImageKind.VolumeCover, FileName = "volume.png", Origin = ImageOrigin.Scan };

            ctx.Series.Add(new SeriesBuilder("Covers")
                .WithLibraryId(library.Id)
                .WithVolume(new VolumeBuilder("1").WithChapter(chapter).Build())
                .WithVolume(volume)
                .Build());
            await ctx.SaveChangesAsync();

            var directoryService = Substitute.For<IDirectoryService>();
            directoryService.CoverImageDirectory.Returns(directory);
            var service = SetupSyncService(unitOfWork, mapper, fileSystem: new FileSystem(), directoryService: directoryService,
                imagePipeline: new ImagePipeline(Substitute.For<ILogger<ImagePipeline>>()));

            await test(service, new CoverChapters(chapter.Id, volumeOnlyChapter.Id, directory));
        }
        finally
        {
            try { Directory.Delete(directory, recursive: true); } catch (IOException) { }
        }
    }

    private sealed record CoverChapters(int ChapterId, int VolumeOnlyChapterId, string Directory);
}
