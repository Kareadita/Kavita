using AutoMapper;
using Kavita.API.Database;
using Kavita.API.Repositories;
using Kavita.API.Services;
using Kavita.API.Services.Plus;
using Kavita.API.Services.Reading;
using Kavita.API.Services.SignalR;
using Kavita.Common;
using Kavita.Database;
using Kavita.Database.Tests;
using Kavita.Models.Builders;
using Kavita.Models.DTOs.KavitaPlus;
using Kavita.Models.DTOs.KavitaPlus.Scrobble;
using Kavita.Models.DTOs.Scrobbling;
using Kavita.Models.Entities;
using Kavita.Models.Entities.Enums;
using Kavita.Models.Entities.Enums.KavitaPlus;
using Kavita.Models.Entities.Enums.UserPreferences;
using Kavita.Models.Entities.Scrobble;
using Kavita.Models.Entities.User;
using Kavita.Models.Exceptions;
using Kavita.Models.Extensions;
using Kavita.Services.Builders;
using Kavita.Services.Plus;
using Kavita.Services.Plus.ScrobbleService;
using Kavita.Services.Reading;
using Kavita.Services.Scanner;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using NSubstitute;
using Xunit.Abstractions;

namespace Kavita.Services.Tests;
#nullable enable

public record ScrobbleProviderServices
{
    public required IScrobbleProviderService AniList { get; init; }
    public required IScrobbleProviderService Mal { get; init; }
    public required IScrobbleProviderService MangaBaka { get; init; }
    public required IScrobbleProviderService Hardcover { get; init; }
}

public class ScrobblingServiceTests(ITestOutputHelper outputHelper): AbstractDbTest(outputHelper)
{
    private const int ChapterPages = 100;

    /// <summary>
    /// {
    /// "Issuer": "Issuer",
    /// "Issued At": "2025-06-15T21:01:57.615Z",
    /// "Expiration": "2200-06-15T21:01:57.615Z"
    /// }
    /// </summary>
    /// <remarks>Our UnitTests will fail in 2200 :(</remarks>
    private const string ValidJwtToken =
        "eyJhbGciOiJIUzI1NiJ9.eyJJc3N1ZXIiOiJJc3N1ZXIiLCJleHAiOjcyNzI0NTAxMTcsImlhdCI6MTc1MDAyMTMxN30.zADmcGq_BfxbcV8vy4xw5Cbzn4COkmVINxgqpuL17Ng";

    /// <summary>
    ///
    /// </summary>
    /// <param name="unitOfWork"></param>
    /// <param name="context"></param>
    /// <returns>First IReaderService is not hooked up to the scrobbleService, second one is</returns>
    public async Task<(ScrobblingService, ILicenseService, IKavitaPlusApiService, IReaderService, IReaderService, ScrobbleProviderServices)> Setup(IUnitOfWork unitOfWork, DataContext context)
    {
        var licenseService = Substitute.For<ILicenseService>();
        var localizationService = Substitute.For<ILocalizationService>();
        var logger = Substitute.For<ILogger<ScrobblingService>>();
        var emailService = Substitute.For<IEmailService>();
        var kavitaPlusApiService = Substitute.For<IKavitaPlusApiService>();

        var aniList = new AniListScrobbleProviderService(Substitute.For<ILogger<AniListScrobbleProviderService>>(), unitOfWork, Substitute.For<IKavitaPlusAuditService>());
        var mal = new MyAnimeListScrobbleProviderService(Substitute.For<ILogger<MyAnimeListScrobbleProviderService>>(), unitOfWork, Substitute.For<IKavitaPlusAuditService>());
        var mangaBaka = new MangabakaScrobbleProviderService(Substitute.For<ILogger<MangabakaScrobbleProviderService>>(), unitOfWork, Substitute.For<IKavitaPlusAuditService>());
        var hardcover = new HardcoverScrobbleProviderService(Substitute.For<ILogger<HardcoverScrobbleProviderService>>(), unitOfWork, Substitute.For<IKavitaPlusAuditService>());

        var serviceCollection = new ServiceCollection();
        serviceCollection.AddKeyedScoped<IScrobbleProviderService>(ScrobbleProvider.AniList, (_, _) => aniList);
        serviceCollection.AddKeyedScoped<IScrobbleProviderService>(ScrobbleProvider.Mal, (_, _) => mal);
        serviceCollection.AddKeyedScoped<IScrobbleProviderService>(ScrobbleProvider.MangaBaka, (_, _) => mangaBaka);
        serviceCollection.AddKeyedScoped<IScrobbleProviderService>(ScrobbleProvider.Hardcover, (_, _) => hardcover);

        var ruleService = new ScrobbleRuleService(unitOfWork, Substitute.For<ILogger<ScrobbleRuleService>>());

        var service = new ScrobblingService(unitOfWork, Substitute.For<IEventHub>(), logger,  licenseService,
            localizationService, emailService, kavitaPlusApiService, serviceCollection.BuildServiceProvider(),
            Substitute.For<IKavitaPlusAuditService>(), ruleService);

        var readerService = new ReaderService(unitOfWork,
            Substitute.For<ILogger<ReaderService>>(),
            Substitute.For<IEventHub>(),
            Substitute.For<IImagePipeline>(),
            Substitute.For<IDirectoryService>(),
            Substitute.For<IScrobblingService>(), Substitute.For<IReadingSessionService>(),
            Substitute.For<IClientInfoAccessor>(), Substitute.For<IEntityNamingService>(),
            Substitute.For<ILocalizationService>(), Substitute.For<IBookService>()); // Do not use the actual one

        var hookedUpReaderService = new ReaderService(unitOfWork,
            Substitute.For<ILogger<ReaderService>>(),
            Substitute.For<IEventHub>(),
            Substitute.For<IImagePipeline>(),
            Substitute.For<IDirectoryService>(),
            service, Substitute.For<IReadingSessionService>(),
            Substitute.For<IClientInfoAccessor>(), Substitute.For<IEntityNamingService>(),
            Substitute.For<ILocalizationService>(), Substitute.For<IBookService>());

        await SeedData(unitOfWork, context);

        return (service, licenseService, kavitaPlusApiService, readerService, hookedUpReaderService, new ScrobbleProviderServices
        {
            AniList = aniList,
            Hardcover = hardcover,
            Mal = mal,
            MangaBaka = mangaBaka,
        });
    }

    private async Task SeedData(IUnitOfWork unitOfWork, DataContext context)
    {
        var series = new SeriesBuilder("Test Series")
            .WithFormat(MangaFormat.Archive)
            .WithMetadata(new SeriesMetadataBuilder().Build())
            .WithVolume(new VolumeBuilder("Volume 1")
                .WithChapters([
                    new ChapterBuilder("1")
                        .WithPages(ChapterPages)
                        .Build(),
                    new ChapterBuilder("2")
                        .WithPages(ChapterPages)
                        .Build(),
                    new ChapterBuilder("3")
                        .WithPages(ChapterPages)
                        .Build()])
                .Build())
            .WithVolume(new VolumeBuilder("Volume 2")
                .WithChapters([
                    new ChapterBuilder("4")
                        .WithPages(ChapterPages)
                        .Build(),
                    new ChapterBuilder("5")
                        .WithPages(ChapterPages)
                        .Build(),
                    new ChapterBuilder("6")
                        .WithPages(ChapterPages)
                        .Build()])
                .Build())
            .Build();

        series.AniListId = 39115;

        var library = new LibraryBuilder("Test Library", LibraryType.Manga)
            .WithAllowScrobbling(true)
            .WithSeries(series)
            .Build();


        context.Library.Add(library);

        var user = new AppUserBuilder("testuser", "testuser")
            .Build();

        AccountService.AddScrobbleProvidersToUser(user);

        user.ScrobbleProviders[ScrobbleProvider.AniList] = new AppUserScrobbleProvider
        {
            AuthenticationToken = ValidJwtToken,
            Settings = new ScrobbleProviderSettingsDto
            {
                ProgressScrobbling = true,
                RatingScrobbling = true,
                ReviewsScrobbling = true,
                AllLibraries = true,
                WantToReadSync = true,
            }
        };

        unitOfWork.UserRepository.Add(user);

        await unitOfWork.CommitAsync();
    }

    private static async Task SetSeriesRating(IUnitOfWork unitOfWork, int userId, int seriesId, float rating, string? review = null)
    {
        var userRating = await unitOfWork.UserRepository.GetUserRatingAsync(seriesId, userId);
        if (userRating == null)
        {
            userRating = new AppUserRating { AppUserId = userId, SeriesId = seriesId };
            unitOfWork.DataContext.AppUserRating.Add(userRating);
        }

        userRating.Rating = rating;
        userRating.HasBeenRated = true;
        userRating.Review = review;
        await unitOfWork.CommitAsync();
    }

    private static async Task SetChapterRating(IUnitOfWork unitOfWork, int userId, int seriesId, int chapterId, float rating, string? review = null)
    {
        var userRating = await unitOfWork.UserRepository.GetUserChapterRatingAsync(userId, chapterId);
        if (userRating == null)
        {
            userRating = new AppUserChapterRating { AppUserId = userId, SeriesId = seriesId, ChapterId = chapterId };
            unitOfWork.DataContext.AppUserChapterRating.Add(userRating);
        }

        userRating.Rating = rating;
        userRating.HasBeenRated = true;
        userRating.Review = review;
        await unitOfWork.CommitAsync();
    }

    private async Task<ScrobbleEvent> CreateScrobbleEvent(IUnitOfWork unitOfWork, int? seriesId = null)
    {
        var user = await unitOfWork.DataContext.Users.FirstAsync();

        var evt = new ScrobbleEvent
        {
            ScrobbleEventType = ScrobbleEventType.ChapterRead,
            Format = PlusMediaFormat.Manga,
            SeriesId = seriesId ?? 1,
            LibraryId = 1,
            AppUserId = user.Id,
            AppUser = user,
        };

        if (seriesId != null)
        {
            var series = await unitOfWork.SeriesRepository.GetSeriesByIdAsync(seriesId.Value);
            if (series != null) evt.Series = series;
        }

        return evt;
    }


    #region K+ API Request Tests

    [Fact]
    public async Task PostScrobbleUpdate_AuthErrors()
    {
        var (unitOfWork, context, _) = await CreateDatabase();
        var (service, licenseService, kavitaPlusApiService, _, _, _) = await Setup(unitOfWork, context);

        kavitaPlusApiService.PostScrobbleV3UpdateAsync(null!, "")
            .ReturnsForAnyArgs(new ScrobbleResponseDto()
            {
                Reason = ScrobbleFailureReason.LicenseInvalid,
                ErrorMessage = "Unauthorized"
            });

        var evt = await CreateScrobbleEvent(unitOfWork);
        await Assert.ThrowsAsync<ScrobbleFailureException>(async () =>
        {
            await service.PostScrobbleUpdate(new ScrobbleV3Dto
            {
                AuthenticationToken = null,
                Provider = ScrobbleProvider.AniList,
                SeriesName = null,
                Format = PlusMediaFormat.Manga,
            }, string.Empty, evt);
        });
        Assert.True(evt.IsErrored);
        Assert.Equal("Kavita+ subscription no longer active", evt.ErrorDetails);

        // The license must be re-checked against Kavita+, so a lapsed subscription stops scrobbling entirely
        await licenseService.Received(1).HasActiveLicense(true);
    }

    [Fact]
    public async Task PostScrobbleUpdate_UnknownSeriesLoggedAsError()
    {
        var (unitOfWork, context, _) = await CreateDatabase();
        var (service, _, kavitaPlusApiService, _, _, _) = await Setup(unitOfWork, context);

        kavitaPlusApiService.PostScrobbleV3UpdateAsync(null!, "")
            .ReturnsForAnyArgs(new ScrobbleResponseDto()
            {
                Reason = ScrobbleFailureReason.UnknownSeries,
                ErrorMessage = "Unknown series"
            });

        var evt = await CreateScrobbleEvent(unitOfWork, 1);

        await Assert.ThrowsAsync<ScrobbleFailureException>(() => service.PostScrobbleUpdate(new ScrobbleV3Dto
        {
            AuthenticationToken = null,
            Provider = ScrobbleProvider.AniList,
            SeriesName = null,
            Format = PlusMediaFormat.Manga,
        }, string.Empty, evt));
        await unitOfWork.CommitAsync();
        Assert.True(evt.IsErrored);

        var series = await unitOfWork.SeriesRepository.GetSeriesByIdAsync(1);
        Assert.NotNull(series);
        Assert.True(series.IsBlacklisted);

        var errors = await unitOfWork.ScrobbleRepository.GetAllScrobbleErrorsForSeries(1);
        Assert.Single(errors);
        Assert.Equal("Series cannot be matched for Scrobbling", errors.First().Comment);
        Assert.Equal(series.Id, errors.First().SeriesId);
    }

    [Fact]
    public async Task PostScrobbleUpdate_InvalidAccessToken()
    {
        var (unitOfWork, context, _) = await CreateDatabase();
        var (service, _, kavitaPlusApiService, _, _, _) = await Setup(unitOfWork, context);

        kavitaPlusApiService.PostScrobbleV3UpdateAsync(null!, "")
            .ReturnsForAnyArgs(new ScrobbleResponseDto()
            {
                Reason = ScrobbleFailureReason.InvalidAuthenticationToken,
                ErrorMessage = "Access token is invalid"
            });

        var evt = await CreateScrobbleEvent(unitOfWork);

        await Assert.ThrowsAsync<ScrobbleFailureException>(async () =>
        {
            await service.PostScrobbleUpdate(new ScrobbleV3Dto
            {
                AuthenticationToken = null,
                Provider = ScrobbleProvider.AniList,
                SeriesName = null,
                Format = PlusMediaFormat.Manga,
            }, string.Empty, evt);
        });

        Assert.True(evt.IsErrored);
        Assert.Equal("Access Token needs to be rotated to continue scrobbling", evt.ErrorDetails);
    }

    [Theory]
    [InlineData(ScrobbleFailureReason.RateLimited)]
    [InlineData(ScrobbleFailureReason.ProviderUnavailable)]
    public async Task PostScrobbleUpdate_TransientFailuresAreNotPersisted(ScrobbleFailureReason reason)
    {
        var (unitOfWork, context, _) = await CreateDatabase();
        var (service, _, kavitaPlusApiService, _, _, _) = await Setup(unitOfWork, context);

        kavitaPlusApiService.PostScrobbleV3UpdateAsync(null!, "")
            .ReturnsForAnyArgs(new ScrobbleResponseDto()
            {
                Reason = reason,
                ErrorMessage = "Kavita+ is unavailable"
            });

        var evt = await CreateScrobbleEvent(unitOfWork, 1);

        var ex = await Assert.ThrowsAsync<ScrobbleFailureException>(() => service.PostScrobbleUpdate(new ScrobbleV3Dto
        {
            AuthenticationToken = null,
            Provider = ScrobbleProvider.AniList,
            SeriesName = null,
            Format = PlusMediaFormat.Manga,
        }, string.Empty, evt));
        Assert.Equal(reason, ex.Reason);

        // Nothing may be recorded, otherwise the error row would suppress this series/provider on every later sync
        Assert.False(evt.IsErrored);
        Assert.Null(evt.ErrorDetails);

        await unitOfWork.CommitAsync();
        var errors = await unitOfWork.ScrobbleRepository.GetAllScrobbleErrorsForSeries(1);
        Assert.Empty(errors);

        // The series must not be blacklisted either, as it was a Kavita+ problem, not a matching problem
        var series = await unitOfWork.SeriesRepository.GetSeriesByIdAsync(1);
        Assert.NotNull(series);
        Assert.False(series.IsBlacklisted);
    }

    [Fact]
    public async Task PostScrobbleUpdate_UnclassifiedFailureIsTreatedAsUnknown()
    {
        var (unitOfWork, context, _) = await CreateDatabase();
        var (service, _, kavitaPlusApiService, _, _, _) = await Setup(unitOfWork, context);

        // An older Kavita+ that does not know about Reason still has to produce an error the user can see
        kavitaPlusApiService.PostScrobbleV3UpdateAsync(null!, "")
            .ReturnsForAnyArgs(new ScrobbleResponseDto()
            {
                ErrorMessage = "Something the provider said"
            });

        var evt = await CreateScrobbleEvent(unitOfWork, 1);

        var ex = await Assert.ThrowsAsync<ScrobbleFailureException>(() => service.PostScrobbleUpdate(new ScrobbleV3Dto
        {
            AuthenticationToken = null,
            Provider = ScrobbleProvider.AniList,
            SeriesName = null,
            Format = PlusMediaFormat.Manga,
        }, string.Empty, evt));
        Assert.Equal(ScrobbleFailureReason.Unknown, ex.Reason);

        await unitOfWork.CommitAsync();
        Assert.True(evt.IsErrored);
        Assert.Equal("Something the provider said", evt.ErrorDetails);

        var errors = await unitOfWork.ScrobbleRepository.GetAllScrobbleErrorsForSeries(1);
        Assert.Single(errors);
        Assert.Equal("Something the provider said", errors.First().Comment);
    }

    #endregion

    #region K+ API Request data tests

    [Fact]
    public async Task ProcessReadEvents_CreatesNoEventsWhenNoProgress()
    {
        var (unitOfWork, context, _) = await CreateDatabase();
        var (service, licenseService, kavitaPlusApiService, _, _, _) = await Setup(unitOfWork, context);

        // Set Returns
        licenseService.HasActiveLicense().Returns(Task.FromResult(true));
        kavitaPlusApiService.GetRateLimitAsync(Arg.Any<string>(), Arg.Any<string>())
            .Returns(100);

        var user = await unitOfWork.UserRepository.GetUserByIdAsync(1);
        Assert.NotNull(user);

        var chapter = await unitOfWork.ChapterRepository.GetChapterAsync(4);
        Assert.NotNull(chapter);

        var volume = await unitOfWork.VolumeRepository.GetVolumeByIdAsync(1, VolumeIncludes.Chapters);
        Assert.NotNull(volume);

        // Call Scrobble without having any progress
        await service.ScrobbleReadingUpdate(1, 1, chapter.Id);
        var events = await unitOfWork.ScrobbleRepository.GetAllEventsForSeries(1);
        Assert.Empty(events);
    }

    [Fact]
    public async Task ProcessReadEvents_UpdateVolumeAndChapterData()
    {
        var (unitOfWork, context, _) = await CreateDatabase();
        var (service, licenseService, kavitaPlusApiService, readerService, _, _) = await Setup(unitOfWork, context);

        // Set Returns
        licenseService.HasActiveLicense().Returns(Task.FromResult(true));
        kavitaPlusApiService.GetRateLimitForProviderAsync(ScrobbleProvider.AniList, Arg.Any<string>(), Arg.Any<string>())
            .Returns(KPlusResult<int>.Success(100));

        var user = await unitOfWork.UserRepository.GetUserByIdAsync(1);
        Assert.NotNull(user);

        var chapter = await unitOfWork.ChapterRepository.GetChapterAsync(4);
        Assert.NotNull(chapter);

        var volume = await unitOfWork.VolumeRepository.GetVolumeByIdAsync(1, VolumeIncludes.Chapters);
        Assert.NotNull(volume);

        // Mark something as read to trigger event creation
        await readerService.MarkChaptersAsRead(user, 1, new List<Chapter>() {volume.Chapters[0]});
        await unitOfWork.CommitAsync();

        // Call Scrobble while having some progress
        await service.ScrobbleReadingUpdate(user.Id, 1, chapter.Id);
        var events = await unitOfWork.ScrobbleRepository.GetAllEventsForSeries(1);
        Assert.Single(events);

        // Give it some (more) read progress
        await readerService.MarkChaptersAsRead(user, 1, volume.Chapters);
        await readerService.MarkChaptersAsRead(user, 1, [chapter]);
        await unitOfWork.CommitAsync();

        await service.ScrobbleReadingUpdate(user.Id, 1, chapter.Id);

        await service.ProcessUpdatesSinceLastSync();

        await kavitaPlusApiService.Received(1).PostScrobbleV3UpdateAsync(
            Arg.Is<ScrobbleV3Dto>(data =>
                data.ChapterNumber == (int)chapter.MaxNumber &&
                data.VolumeNumber == (int)volume.MaxNumber
            ),
            Arg.Any<string>());
    }

    #endregion

    #region Scrobble Reading Update Tests

    [Fact]
    public async Task ScrobbleReadingUpdate_IgnoreNoLicense()
    {
        var (unitOfWork, context, _) = await CreateDatabase();
        var (service, licenseService, _, _, _, _) = await Setup(unitOfWork, context);

        licenseService.HasActiveLicense().Returns(false);

        await service.ScrobbleReadingUpdate(1, 1, 1);
        var events = await unitOfWork.ScrobbleRepository.GetAllEventsForSeries(1);
        Assert.Empty(events);
    }

    [Fact]
    public async Task ScrobbleReadingUpdate_RemoveWhenNoProgress()
    {
        var (unitOfWork, context, _) = await CreateDatabase();
        var (service, licenseService, _, readerService, hookedUpReaderService, _) = await Setup(unitOfWork, context);

        licenseService.HasActiveLicense().Returns(true);

        var user = await unitOfWork.UserRepository.GetUserByIdAsync(1);
        Assert.NotNull(user);

        var volume = await unitOfWork.VolumeRepository.GetVolumeByIdAsync(1, VolumeIncludes.Chapters);
        Assert.NotNull(volume);

        await readerService.MarkChaptersAsRead(user, 1, new List<Chapter>() {volume.Chapters[0]});
        await unitOfWork.CommitAsync();

        await service.ScrobbleReadingUpdate(1, 1, volume.Chapters[0].Id);
        var events = await unitOfWork.ScrobbleRepository.GetAllEventsForSeries(1);
        Assert.Single(events);

        var readEvent = events.First();
        Assert.False(readEvent.IsProcessed);

        await hookedUpReaderService.MarkSeriesAsUnread(user, 1);
        await unitOfWork.CommitAsync();

        // Existing event is deleted
        await service.ScrobbleReadingUpdate(1, 1, volume.Chapters[0].Id);
        events = await unitOfWork.ScrobbleRepository.GetAllEventsForSeries(1);
        Assert.Empty(events);

        await hookedUpReaderService.MarkSeriesAsUnread(user, 1);
        await unitOfWork.CommitAsync();

        // No new events are added
        events = await unitOfWork.ScrobbleRepository.GetAllEventsForSeries(1);
        Assert.Empty(events);
    }

    [Fact]
    public async Task ScrobbleReadingUpdate_UpdateExistingNotIsProcessed()
    {
        var (unitOfWork, context, _) = await CreateDatabase();
        var (service, licenseService, _, readerService, _, _) = await Setup(unitOfWork, context);

        var user = await unitOfWork.UserRepository.GetUserByIdAsync(1);
        Assert.NotNull(user);

        var chapter1 = await unitOfWork.ChapterRepository.GetChapterAsync(1);
        var chapter2 = await unitOfWork.ChapterRepository.GetChapterAsync(2);
        var chapter3 = await unitOfWork.ChapterRepository.GetChapterAsync(3);
        Assert.NotNull(chapter1);
        Assert.NotNull(chapter2);
        Assert.NotNull(chapter3);

        licenseService.HasActiveLicense().Returns(true);

        var events = await unitOfWork.ScrobbleRepository.GetAllEventsForSeries(1);
        Assert.Empty(events);


        await readerService.MarkChaptersAsRead(user, 1, [chapter1]);
        await unitOfWork.CommitAsync();

        // Scrobble update
        await service.ScrobbleReadingUpdate(1, 1, chapter1.Id);
        events = await unitOfWork.ScrobbleRepository.GetAllEventsForSeries(1);
        Assert.Single(events);

        var readEvent = events[0];
        Assert.False(readEvent.IsProcessed);
        Assert.Equal(1, readEvent.ChapterNumber);

        // Mark as processed
        readEvent.IsProcessed = true;
        await unitOfWork.CommitAsync();

        await readerService.MarkChaptersAsRead(user, 1, [chapter2]);
        await unitOfWork.CommitAsync();

        // Scrobble update
        await service.ScrobbleReadingUpdate(1, 1, chapter1.Id);
        events = await unitOfWork.ScrobbleRepository.GetAllEventsForSeries(1);
        Assert.Equal(2, events.Count);
        Assert.Single(events.Where(e => e.IsProcessed).ToList());
        Assert.Single(events.Where(e => !e.IsProcessed).ToList());

        // Should update the existing non processed event
        await readerService.MarkChaptersAsRead(user, 1, [chapter3]);
        await unitOfWork.CommitAsync();

        // Scrobble update
        await service.ScrobbleReadingUpdate(1, 1, chapter1.Id);
        events = await unitOfWork.ScrobbleRepository.GetAllEventsForSeries(1);
        Assert.Equal(2, events.Count);
        Assert.Single(events.Where(e => e.IsProcessed).ToList());
        Assert.Single(events.Where(e => !e.IsProcessed).ToList());
    }

    [Fact]
    public async Task ScrobbleReadingUpdate_CreatesEvent_WhenSpecialIsRead()
    {
        var (unitOfWork, context, _) = await CreateDatabase();
        var (service, licenseService, _, readerService, _, _) = await Setup(unitOfWork, context);
        licenseService.HasActiveLicense().Returns(true);

        var special = new ChapterBuilder(Parser.DefaultChapter).WithIsSpecial(true).Build();
        context.Volume.Add(new VolumeBuilder(Parser.SpecialVolume).WithSeriesId(1).WithChapter(special).Build());
        await unitOfWork.CommitAsync();

        var user = await unitOfWork.UserRepository.GetUserByIdAsync(1);
        var chapter = await unitOfWork.ChapterRepository.GetChapterAsync(1);
        await readerService.MarkChaptersAsRead(user!, 1, [special, chapter!]);
        await unitOfWork.CommitAsync();

        await service.ScrobbleReadingUpdate(1, 1, chapter!.Id);

        var evt = Assert.Single(await unitOfWork.ScrobbleRepository.GetAllEventsForSeries(1));
        Assert.Equal(1, evt.ChapterNumber);
        Assert.NotEqual(Parser.SpecialVolumeNumber, evt.VolumeNumber);
    }

    #endregion

    #region ScrobbleWantToReadUpdate Tests

    [Fact]
    public async Task ScrobbleWantToReadUpdate_NoExistingEvents_WantToRead_ShouldCreateNewEvent()
    {
        var (unitOfWork, context, _) = await CreateDatabase();
        var (service, licenseService, _, _, _, _) = await Setup(unitOfWork, context);

        licenseService.HasActiveLicense().Returns(Task.FromResult(true));

        const int userId = 1;
        const int seriesId = 1;

        // Act
        await service.ScrobbleWantToReadUpdate(userId, seriesId, true);

        // Assert
        var events = await unitOfWork.ScrobbleRepository.GetAllEventsForSeries(seriesId);
        Assert.Single(events);
        Assert.Equal(ScrobbleEventType.AddWantToRead, events[0].ScrobbleEventType);
        Assert.Equal(userId, events[0].AppUserId);
    }

    [Fact]
    public async Task ScrobbleWantToReadUpdate_NoExistingEvents_RemoveWantToRead_ShouldCreateNewEvent()
    {
        var (unitOfWork, context, _) = await CreateDatabase();
        var (service, licenseService, _, _, _, _) = await Setup(unitOfWork, context);

        licenseService.HasActiveLicense().Returns(Task.FromResult(true));

        const int userId = 1;
        const int seriesId = 1;

        // Act
        await service.ScrobbleWantToReadUpdate(userId, seriesId, false);

        // Assert
        var events = await unitOfWork.ScrobbleRepository.GetAllEventsForSeries(seriesId);
        Assert.Single(events);
        Assert.Equal(ScrobbleEventType.RemoveWantToRead, events[0].ScrobbleEventType);
        Assert.Equal(userId, events[0].AppUserId);
    }

    [Fact]
    public async Task ScrobbleWantToReadUpdate_ExistingWantToReadEvent_WantToRead_ShouldNotCreateNewEvent()
    {
        var (unitOfWork, context, _) = await CreateDatabase();
        var (service, licenseService, _, _, _, _) = await Setup(unitOfWork, context);

        licenseService.HasActiveLicense().Returns(Task.FromResult(true));

        const int userId = 1;
        const int seriesId = 1;

        // First, let's create an event through the service
        await service.ScrobbleWantToReadUpdate(userId, seriesId, true);

        // Act - Try to create the same event again
        await service.ScrobbleWantToReadUpdate(userId, seriesId, true);

        // Assert
        var events = await unitOfWork.ScrobbleRepository.GetAllEventsForSeries(seriesId);

        Assert.Single(events);
        Assert.All(events, e => Assert.Equal(ScrobbleEventType.AddWantToRead, e.ScrobbleEventType));
    }

    [Fact]
    public async Task ScrobbleWantToReadUpdate_ExistingWantToReadEvent_RemoveWantToRead_ShouldAddRemoveEvent()
    {
        var (unitOfWork, context, _) = await CreateDatabase();
        var (service, licenseService, _, _, _, _) = await Setup(unitOfWork, context);

        licenseService.HasActiveLicense().Returns(Task.FromResult(true));

        const int userId = 1;
        const int seriesId = 1;

        // First, let's create a want-to-read event through the service
        await service.ScrobbleWantToReadUpdate(userId, seriesId, true);

        // Act - Now remove from want-to-read
        await service.ScrobbleWantToReadUpdate(userId, seriesId, false);

        // Assert
        var events = await unitOfWork.ScrobbleRepository.GetAllEventsForSeries(seriesId);

        Assert.Single(events);
        Assert.Contains(events, e => e.ScrobbleEventType == ScrobbleEventType.RemoveWantToRead);
    }

    [Fact]
    public async Task ScrobbleWantToReadUpdate_ExistingRemoveWantToReadEvent_RemoveWantToRead_ShouldNotCreateNewEvent()
    {
        var (unitOfWork, context, _) = await CreateDatabase();
        var (service, licenseService, _, _, _, _) = await Setup(unitOfWork, context);

        licenseService.HasActiveLicense().Returns(Task.FromResult(true));

        const int userId = 1;
        const int seriesId = 1;

        // First, let's create a remove-from-want-to-read event through the service
        await service.ScrobbleWantToReadUpdate(userId, seriesId, false);

        // Act - Try to create the same event again
        await service.ScrobbleWantToReadUpdate(userId, seriesId, false);

        // Assert
        var events = await unitOfWork.ScrobbleRepository.GetAllEventsForSeries(seriesId);

        Assert.Single(events);
        Assert.All(events, e => Assert.Equal(ScrobbleEventType.RemoveWantToRead, e.ScrobbleEventType));
    }

    [Fact]
    public async Task ScrobbleWantToReadUpdate_ExistingRemoveWantToReadEvent_WantToRead_ShouldAddWantToReadEvent()
    {
        var (unitOfWork, context, _) = await CreateDatabase();
        var (service, licenseService, _, _, _, _) = await Setup(unitOfWork, context);

        licenseService.HasActiveLicense().Returns(Task.FromResult(true));

        const int userId = 1;
        const int seriesId = 1;

        // First, let's create a remove-from-want-to-read event through the service
        await service.ScrobbleWantToReadUpdate(userId, seriesId, false);

        // Act - Now add to want-to-read
        await service.ScrobbleWantToReadUpdate(userId, seriesId, true);

        // Assert
        var events = await unitOfWork.ScrobbleRepository.GetAllEventsForSeries(seriesId);

        Assert.Single(events);
        Assert.Contains(events, e => e.ScrobbleEventType == ScrobbleEventType.AddWantToRead);
    }

    #endregion

    #region Scrobble Rating Update Test

    [Fact]
    public async Task ScrobbleRatingUpdate_IgnoreNoLicense()
    {
        var (unitOfWork, context, _) = await CreateDatabase();
        var (service, licenseService, _, _, _, _) = await Setup(unitOfWork, context);

        licenseService.HasActiveLicense().Returns(false);

        await SetSeriesRating(unitOfWork, 1, 1, 1);
        await service.ScrobbleSeriesRatingUpdate(1, 1);
        var events = await unitOfWork.ScrobbleRepository.GetAllEventsForSeries(1);
        Assert.Empty(events);
    }

    [Fact]
    public async Task ScrobbleRatingUpdate_UpdateExistingNotIsProcessed()
    {
        var (unitOfWork, context, _) = await CreateDatabase();
        var (service, licenseService, _, _, _, _) = await Setup(unitOfWork, context);

        licenseService.HasActiveLicense().Returns(true);

        var user = await unitOfWork.UserRepository.GetUserByIdAsync(1);
        Assert.NotNull(user);

        var series = await unitOfWork.SeriesRepository.GetSeriesByIdAsync(1);
        Assert.NotNull(series);

        await SetSeriesRating(unitOfWork, user.Id, series.Id, 1);
        await service.ScrobbleSeriesRatingUpdate(user.Id, series.Id);
        var events = await unitOfWork.ScrobbleRepository.GetAllEventsForSeries(1);
        Assert.Single(events);
        Assert.Equal(1, events.First().Rating);

        // Mark as processed
        events.First().IsProcessed = true;
        await unitOfWork.CommitAsync();

        await SetSeriesRating(unitOfWork, user.Id, series.Id, 5);
        await service.ScrobbleSeriesRatingUpdate(user.Id, series.Id);
        events = await unitOfWork.ScrobbleRepository.GetAllEventsForSeries(1);
        Assert.Equal(2, events.Count);
        Assert.Single(events, evt => evt.IsProcessed);
        Assert.Single(events, evt => !evt.IsProcessed);

        await service.ScrobbleSeriesRatingUpdate(user.Id, series.Id);
        events = await unitOfWork.ScrobbleRepository.GetAllEventsForSeries(1);
        Assert.Single(events, evt => !evt.IsProcessed);
        Assert.Equal(5, events.First(evt => !evt.IsProcessed).Rating);

    }

    #endregion

    #region GetByEvent Tests

    /// <summary>
    /// Two users each rating the same series+provider must both be returned. The grouping is keyed on
    /// (SeriesId, ScrobbleProvider, AppUserId) so one user's event is never collapsed away by another's.
    /// </summary>
    [Fact]
    public async Task GetByEvent_DoesNotCollapseEventsAcrossUsers()
    {
        var (unitOfWork, context, _) = await CreateDatabase();
        await Setup(unitOfWork, context);

        // Seeded user is Id 1. Add a second user rating the same series on the same provider.
        var user2 = new AppUserBuilder("testuser2", "testuser2").Build();
        AccountService.AddScrobbleProvidersToUser(user2);
        unitOfWork.UserRepository.Add(user2);
        await unitOfWork.CommitAsync();

        unitOfWork.ScrobbleRepository.Attach(new ScrobbleEvent
        {
            ScrobbleEventType = ScrobbleEventType.ScoreUpdated,
            ScrobbleProvider = ScrobbleProvider.AniList,
            Format = PlusMediaFormat.Manga,
            SeriesId = 1,
            LibraryId = 1,
            AppUserId = 1,
            Rating = 5,
        });
        unitOfWork.ScrobbleRepository.Attach(new ScrobbleEvent
        {
            ScrobbleEventType = ScrobbleEventType.ScoreUpdated,
            ScrobbleProvider = ScrobbleProvider.AniList,
            Format = PlusMediaFormat.Manga,
            SeriesId = 1,
            LibraryId = 1,
            AppUserId = user2.Id,
            Rating = 3,
        });
        await unitOfWork.CommitAsync();

        var events = await unitOfWork.ScrobbleRepository.GetByEvent(ScrobbleEventType.ScoreUpdated);

        Assert.Equal(2, events.Count);
        Assert.Contains(events, e => e.AppUserId == 1);
        Assert.Contains(events, e => e.AppUserId == user2.Id);
    }

    #endregion

    #region CreateEventsFromExistingHistory Tests

    private static async Task<int> GetTestLibraryIdAsync(DataContext context)
    {
        return await context.Library
            .Where(l => l.Name == "Test Library")
            .Select(l => l.Id)
            .FirstAsync();
    }

    private static async Task LinkUserToTestLibraryAsync(IUnitOfWork unitOfWork, DataContext context, int userId)
    {
        var libraryId = await GetTestLibraryIdAsync(context);
        var library = await unitOfWork.LibraryRepository.GetLibraryForIdAsync(libraryId, LibraryIncludes.AppUser);
        var user = await unitOfWork.UserRepository.GetUserByIdAsync(userId);
        Assert.NotNull(library);
        Assert.NotNull(user);
        if (library.AppUsers.Any(u => u.Id == userId)) return;
        library.AppUsers.Add(user);
        await unitOfWork.CommitAsync();
    }

    [Fact]
    public async Task CreateEventsFromExistingHistory_NoLicense_DoesNothing()
    {
        var (unitOfWork, context, _) = await CreateDatabase();
        var (service, licenseService, _, readerService, _, _) = await Setup(unitOfWork, context);

        licenseService.HasActiveLicense().Returns(false);

        // Seed something that would produce an event if the method ran
        var user = await unitOfWork.UserRepository.GetUserByIdAsync(1);
        Assert.NotNull(user);
        var chapter1 = await unitOfWork.ChapterRepository.GetChapterAsync(1);
        Assert.NotNull(chapter1);
        await readerService.MarkChaptersAsRead(user, 1, [chapter1]);
        await unitOfWork.CommitAsync();

        await service.CreateEventsFromExistingHistory(ScrobbleProvider.AniList);

        var events = await unitOfWork.ScrobbleRepository.GetAllEventsForSeries(1);
        Assert.Empty(events);

        var reloaded = await unitOfWork.UserRepository.GetUserByIdAsync(1);
        Assert.NotNull(reloaded);
        Assert.Empty(reloaded.ScrobbleProviders.Values
            .Where(p => p.ScrobbleEventGenerationRan >= DateTime.UtcNow.AddDays(-1))
            .ToList());
    }

    [Fact]
    public async Task CreateEventsFromExistingHistory_SpecificUser_NoAniListToken_DoesNothing()
    {
        var (unitOfWork, context, _) = await CreateDatabase();
        var (service, licenseService, _, _, _, _) = await Setup(unitOfWork, context);

        licenseService.HasActiveLicense().Returns(true);

        // Seed a rating that would otherwise create an event
        context.AppUserRating.Add(new AppUserRating
        {
            AppUserId = 1,
            SeriesId = 1,
            Rating = 4f,
            HasBeenRated = true,
        });

        var user = await unitOfWork.UserRepository.GetUserByIdAsync(1);
        Assert.NotNull(user);
        user.ScrobbleProviders[ScrobbleProvider.AniList].AuthenticationToken = "";

        await unitOfWork.CommitAsync();

        // User has no AniListAccessToken, guard at line 1038 should short-circuit
        await service.CreateEventsFromExistingHistory(ScrobbleProvider.AniList, userId: 1);

        var events = await unitOfWork.ScrobbleRepository.GetAllEventsForSeries(1);
        Assert.Empty(events);

        var reloaded = await unitOfWork.UserRepository.GetUserByIdAsync(1);
        Assert.NotNull(reloaded);
        Assert.False(reloaded.ScrobbleProviders[ScrobbleProvider.AniList].ScrobbleEventGenerationRan > DateTime.UtcNow.AddDays(-1));
    }

    [Fact]
    public async Task CreateEventsFromExistingHistory_WantToRead_CreatesAddWantToReadEvent()
    {
        var (unitOfWork, context, _) = await CreateDatabase();
        var (service, licenseService, _, _, _, _) = await Setup(unitOfWork, context);

        licenseService.HasActiveLicense().Returns(true);

        await LinkUserToTestLibraryAsync(unitOfWork, context, 1);

        var user = await unitOfWork.UserRepository.GetUserByIdAsync(1, AppUserIncludes.WantToRead);
        Assert.NotNull(user);
        user.WantToRead.Add(new AppUserWantToRead { SeriesId = 1 });
        await unitOfWork.CommitAsync();

        var before = DateTime.UtcNow.AddSeconds(-1);

        await service.CreateEventsFromExistingHistory(ScrobbleProvider.AniList, userId: 1);

        var events = await unitOfWork.ScrobbleRepository.GetAllEventsForSeries(1);
        Assert.Single(events);
        Assert.Equal(ScrobbleEventType.AddWantToRead, events[0].ScrobbleEventType);
        Assert.Equal(1, events[0].AppUserId);

        var reloaded = await unitOfWork.UserRepository.GetUserByIdAsync(1);
        Assert.NotNull(reloaded);
        Assert.True(reloaded.ScrobbleProviders[ScrobbleProvider.AniList].ScrobbleEventGenerationRan >= before);
    }

    [Fact]
    public async Task CreateEventsFromExistingHistory_Rating_CreatesScoreUpdatedEvent()
    {
        var (unitOfWork, context, _) = await CreateDatabase();
        var (service, licenseService, _, _, _, _) = await Setup(unitOfWork, context);

        licenseService.HasActiveLicense().Returns(true);

        context.AppUserRating.Add(new AppUserRating
        {
            AppUserId = 1,
            SeriesId = 1,
            Rating = 4.5f,
            HasBeenRated = true,
        });
        await unitOfWork.CommitAsync();

        await service.CreateEventsFromExistingHistory(ScrobbleProvider.AniList, userId: 1);

        var events = await unitOfWork.ScrobbleRepository.GetAllEventsForSeries(1);
        Assert.Single(events);
        Assert.Equal(ScrobbleEventType.ScoreUpdated, events[0].ScrobbleEventType);
        Assert.Equal(4.5f, events[0].Rating);
        Assert.Equal(1, events[0].AppUserId);
    }

    [Fact]
    public async Task CreateEventsFromExistingHistory_Reading_CreatesChapterReadEvents()
    {
        var (unitOfWork, context, _) = await CreateDatabase();
        var (service, licenseService, _, readerService, _, _) = await Setup(unitOfWork, context);

        licenseService.HasActiveLicense().Returns(true);

        await LinkUserToTestLibraryAsync(unitOfWork, context, 1);

        var user = await unitOfWork.UserRepository.GetUserByIdAsync(1);
        Assert.NotNull(user);

        var chapter1 = await unitOfWork.ChapterRepository.GetChapterAsync(1);
        Assert.NotNull(chapter1);
        await readerService.MarkChaptersAsRead(user, 1, [chapter1]);
        await unitOfWork.CommitAsync();


        var progressPagesRead = await context.AppUserProgresses
            .Where(p => p.AppUserId == 1 && p.SeriesId == 1)
            .SumAsync(p => p.PagesRead);
        Assert.Equal(ChapterPages, progressPagesRead);

        await service.CreateEventsFromExistingHistory(ScrobbleProvider.AniList, userId: 1);

        var events = await unitOfWork.ScrobbleRepository.GetAllEventsForSeries(1);
        Assert.NotEmpty(events);
    }

    [Fact]
    public async Task CreateEventsFromExistingHistory_LibraryScrobblingDisabled_SkipsAllWorkButSetsFlag()
    {
        var (unitOfWork, context, _) = await CreateDatabase();
        var (service, licenseService, _, readerService, _, _) = await Setup(unitOfWork, context);

        licenseService.HasActiveLicense().Returns(true);

        await LinkUserToTestLibraryAsync(unitOfWork, context, 1);

        var user = await unitOfWork.UserRepository.GetUserByIdAsync(1, AppUserIncludes.WantToRead);
        Assert.NotNull(user);
        user.WantToRead.Add(new AppUserWantToRead { SeriesId = 1 });
        await unitOfWork.CommitAsync();

        context.AppUserRating.Add(new AppUserRating
        {
            AppUserId = 1,
            SeriesId = 1,
            Rating = 4f,
            HasBeenRated = true,
        });
        await unitOfWork.CommitAsync();

        var chapter1 = await unitOfWork.ChapterRepository.GetChapterAsync(1);
        Assert.NotNull(chapter1);
        await readerService.MarkChaptersAsRead(user, 1, [chapter1]);
        await unitOfWork.CommitAsync();

        // Flip the test library to disallow scrobbling AFTER seeding the data
        var testLibraryId = await GetTestLibraryIdAsync(context);
        var library = await unitOfWork.LibraryRepository.GetLibraryForIdAsync(testLibraryId);
        Assert.NotNull(library);

        user.ScrobbleProviders[ScrobbleProvider.AniList].Settings.AllLibraries = false;

        await unitOfWork.CommitAsync();

        await service.CreateEventsFromExistingHistory(ScrobbleProvider.AniList, userId: 1);

        var events = await unitOfWork.ScrobbleRepository.GetAllEventsForSeries(1);
        Assert.Empty(events);

        var reloaded = await unitOfWork.UserRepository.GetUserByIdAsync(1);
        Assert.NotNull(reloaded);
        Assert.True(reloaded.ScrobbleProviders[ScrobbleProvider.AniList].ScrobbleEventGenerationRan > DateTime.UtcNow.AddDays(-1));
    }

    [Fact]
    public async Task CreateEventsFromExistingHistory_SetsHasRunFlagAndTimestamp()
    {
        var (unitOfWork, context, _) = await CreateDatabase();
        var (service, licenseService, _, _, _, _) = await Setup(unitOfWork, context);

        licenseService.HasActiveLicense().Returns(true);

        var user = await unitOfWork.UserRepository.GetUserByIdAsync(1);
        Assert.NotNull(user);
        await unitOfWork.CommitAsync();

        var before = DateTime.UtcNow.AddSeconds(-1);

        await service.CreateEventsFromExistingHistory(ScrobbleProvider.AniList, userId: 1);

        var reloaded = await unitOfWork.UserRepository.GetUserByIdAsync(1);
        Assert.NotNull(reloaded);
        Assert.True(reloaded.ScrobbleProviders[ScrobbleProvider.AniList].ScrobbleEventGenerationRan >= before);
    }

    [Theory]
    [InlineData(true, 1)]
    [InlineData(false, 0)]
    public async Task CreateEventsFromExistingHistoryForSeries_OnlyUsersWithAccess(bool hasAccess, int expectedEvents)
    {
        var (unitOfWork, context, _) = await CreateDatabase();
        var (service, licenseService, _, _, _, _) = await Setup(unitOfWork, context);

        licenseService.HasActiveLicense().Returns(true);

        if (hasAccess)
        {
            await LinkUserToTestLibraryAsync(unitOfWork, context, 1);
        }

        await SetSeriesRating(unitOfWork, 1, 1, 4.5f);

        await service.CreateEventsFromExistingHistoryForSeries(1);

        var events = await unitOfWork.ScrobbleRepository.GetAllEventsForSeries(1);
        Assert.Equal(expectedEvents, events.Count);
    }

    #endregion

    #region Scrobble settings test

    [Fact]
    public async Task ScrobbleSettings_ScrobbleEventToggles()
    {
        var (unitOfWork, context, _) = await CreateDatabase();
        var (service, licenseService, _, _, _, _) = await Setup(unitOfWork, context);

        licenseService.HasActiveLicense().Returns(true);

        var user = await unitOfWork.UserRepository.GetUserByIdAsync(1);
        Assert.NotNull(user);

        user.ScrobbleProviders[ScrobbleProvider.AniList].Settings = new ScrobbleProviderSettingsDto
        {
            AllLibraries = true,
            RatingScrobbling = false,
            ProgressScrobbling = false,
            ReviewsScrobbling = false,
            WantToReadSync = true,
        };

        unitOfWork.UserRepository.Update(user);
        await unitOfWork.CommitAsync();

        await service.ScrobbleReadingUpdate(1, 1, 1);

        var events = await unitOfWork.ScrobbleRepository.GetAllEventsForSeries(1);
        Assert.Empty(events);

        await SetSeriesRating(unitOfWork, 1, 1, 5, "test");
        await SetChapterRating(unitOfWork, 1, 1, 1, 5, "test");

        await service.ScrobbleSeriesRatingUpdate(1, 1);

        events = await unitOfWork.ScrobbleRepository.GetAllEventsForSeries(1);
        Assert.Empty(events);

        await service.ScrobbleChapterRatingUpdate(1, 1, 1);

        events = await unitOfWork.ScrobbleRepository.GetAllEventsForSeries(1);
        Assert.Empty(events);

        await service.ScrobbleSeriesReviewUpdate(1, 1);

        events = await unitOfWork.ScrobbleRepository.GetAllEventsForSeries(1);
        Assert.Empty(events);

        await service.ScrobbleChapterReviewUpdate(1, 1, 1);

        events = await unitOfWork.ScrobbleRepository.GetAllEventsForSeries(1);
        Assert.Empty(events);

        await service.ScrobbleWantToReadUpdate(1, 1, false);

        events = await unitOfWork.ScrobbleRepository.GetAllEventsForSeries(1);
        Assert.Single(events);
        Assert.Equal(ScrobbleEventType.RemoveWantToRead, events[0].ScrobbleEventType);
    }

    [Fact]
    public async Task ScrobbleSettings_Libraries()
    {
        var (unitOfWork, context, _) = await CreateDatabase();
        var (service, licenseService, _, _, _, _) = await Setup(unitOfWork, context);

        licenseService.HasActiveLicense().Returns(true);

        var user = await unitOfWork.UserRepository.GetUserByIdAsync(1);
        Assert.NotNull(user);

        user.ScrobbleProviders[ScrobbleProvider.AniList].Settings.AllLibraries = false;
        user.ScrobbleProviders[ScrobbleProvider.AniList].Settings.Libraries = [1]; // Manga library from base class

        unitOfWork.UserRepository.Update(user);
        await unitOfWork.CommitAsync();

        var testLib = await unitOfWork.LibraryRepository.GetLibraryForIdAsync(await GetTestLibraryIdAsync(context));
        Assert.NotNull(testLib);

        var lib = await unitOfWork.LibraryRepository.GetLibraryForIdAsync(1, LibraryIncludes.Series);
        Assert.NotNull(lib);

        var series = new SeriesBuilder("Spice and Wolf")
            .WithFormat(MangaFormat.Archive)
            .WithMetadata(new SeriesMetadataBuilder().Build())
            .WithVolume(new VolumeBuilder("Volume 1")
                .WithChapters([
                    new ChapterBuilder("1")
                        .WithPages(ChapterPages)
                        .Build(),
                    new ChapterBuilder("2")
                        .WithPages(ChapterPages)
                        .Build(),
                    new ChapterBuilder("3")
                        .WithPages(ChapterPages)
                        .Build()])
                .Build())
            .WithVolume(new VolumeBuilder("Volume 2")
                .WithChapters([
                    new ChapterBuilder("4")
                        .WithPages(ChapterPages)
                        .Build(),
                    new ChapterBuilder("5")
                        .WithPages(ChapterPages)
                        .Build(),
                    new ChapterBuilder("6")
                        .WithPages(ChapterPages)
                        .Build()])
                .Build())
            .Build();

        series.AniListId = 39115;

        lib.Series.Add(series);

        await unitOfWork.CommitAsync();

        var testSeries = await unitOfWork.SeriesRepository.GetSeriesByIdAsync(testLib.Series.First().Id, SeriesIncludes.Chapters);
        Assert.NotNull(testSeries);

        await SetSeriesRating(unitOfWork, 1, testSeries.Id, 5);
        await SetSeriesRating(unitOfWork, 1, series.Id, 5);
        await service.ScrobbleSeriesRatingUpdate(1, testSeries.Id);
        await service.ScrobbleSeriesRatingUpdate(1, series.Id);

        var events = await unitOfWork.ScrobbleRepository.GetAllEventsForSeries(series.Id);
        Assert.Single(events);
        Assert.Equal(ScrobbleEventType.ScoreUpdated, events[0].ScrobbleEventType);
        Assert.Equal(series.Id, events[0].SeriesId);
    }

    [Fact]
    public async Task ScrobbleSettings_HighestAgeRating()
    {
        var (unitOfWork, context, _) = await CreateDatabase();
        var (service, licenseService, _, _, _, _) = await Setup(unitOfWork, context);

        licenseService.HasActiveLicense().Returns(true);

        var user = await unitOfWork.UserRepository.GetUserByIdAsync(1);
        Assert.NotNull(user);

        user.ScrobbleProviders[ScrobbleProvider.AniList].Settings.HighestAgeRating = AgeRating.Mature;

        unitOfWork.UserRepository.Update(user);
        await unitOfWork.CommitAsync();

        var lib = await unitOfWork.LibraryRepository.GetLibraryForIdAsync(1, LibraryIncludes.Series);
        Assert.NotNull(lib);

        var series = new SeriesBuilder("Spice and Wolf")
            .WithFormat(MangaFormat.Archive)
            .WithMetadata(new SeriesMetadataBuilder()
                .WithAgeRating(AgeRating.R18Plus)
                .Build())
            .WithVolume(new VolumeBuilder("Volume 1")
                .WithChapters([
                    new ChapterBuilder("1")
                        .WithPages(ChapterPages)
                        .Build(),
                    new ChapterBuilder("2")
                        .WithPages(ChapterPages)
                        .Build(),
                    new ChapterBuilder("3")
                        .WithPages(ChapterPages)
                        .Build()])
                .Build())
            .WithVolume(new VolumeBuilder("Volume 2")
                .WithChapters([
                    new ChapterBuilder("4")
                        .WithPages(ChapterPages)
                        .Build(),
                    new ChapterBuilder("5")
                        .WithPages(ChapterPages)
                        .Build(),
                    new ChapterBuilder("6")
                        .WithPages(ChapterPages)
                        .Build()])
                .Build())
            .Build();

        series.AniListId = 39115;

        lib.Series.Add(series);

        await unitOfWork.CommitAsync();

        await SetSeriesRating(unitOfWork, 1, series.Id, 5);
        await service.ScrobbleSeriesRatingUpdate(1, series.Id);

        var events = await unitOfWork.ScrobbleRepository.GetAllEventsForSeries(series.Id);
        Assert.Empty(events);

        series.Metadata.AgeRating = AgeRating.Everyone;

        await unitOfWork.CommitAsync();

        await service.ScrobbleSeriesRatingUpdate(1, series.Id);

        events = await unitOfWork.ScrobbleRepository.GetAllEventsForSeries(series.Id);
        Assert.Single(events);
        Assert.Equal(ScrobbleEventType.ScoreUpdated, events[0].ScrobbleEventType);
        Assert.Equal(series.Id, events[0].SeriesId);
    }

    #endregion

    #region Read Status Transition Rule Dedup

    [Fact]
    public async Task RunReadStatusTransitionRules_DoesNotResendTransition_AfterDelivery()
    {
        var (unitOfWork, context, _) = await CreateDatabase();
        var (service, licenseService, kavitaPlusApiService, readerService, _, _) = await Setup(unitOfWork, context);

        licenseService.HasActiveLicense().Returns(Task.FromResult(true));
        kavitaPlusApiService.GetRateLimitForProviderAsync(ScrobbleProvider.AniList, Arg.Any<string>(), Arg.Any<string>())
            .Returns(KPlusResult<int>.Success(100));
        kavitaPlusApiService.PostScrobbleV3UpdateAsync(Arg.Any<ScrobbleV3Dto>(), Arg.Any<string>())
            .Returns(new ScrobbleResponseDto { Successful = true, RateLeft = 100 });

        var user = await unitOfWork.UserRepository.GetUserByIdAsync(1);
        Assert.NotNull(user);

        // Enable the inactive-series rule
        user.ScrobbleProviders[ScrobbleProvider.AniList].Settings.InactiveSeriesRule = new ReadStatusTransitionRule
        {
            Enabled = true,
            Days = 30,
            TransitionStatus = ScrobbleReadStatus.OnHold,
            ExcludedPublicationStatus = [],
        };
        unitOfWork.UserRepository.Update(user);
        await unitOfWork.CommitAsync();

        // Give the series some progress, then age it past the rule window so it qualifies as "inactive"
        var chapter1 = await unitOfWork.ChapterRepository.GetChapterAsync(1);
        Assert.NotNull(chapter1);
        await readerService.MarkChaptersAsRead(user, 1, [chapter1]);
        await unitOfWork.CommitAsync();

        var aged = await context.AppUserProgresses
            .Where(p => p.AppUserId == 1 && p.SeriesId == 1)
            .ExecuteUpdateAsync(s => s.SetProperty(p => p.LastModifiedUtc, DateTime.UtcNow.AddDays(-60)));
        Assert.Equal(1, aged);

        // First run: the rule fires and creates a single read-status event stamped with the rule kind + hash
        await service.RunReadStatusTransitionRules();

        // Clearing the tracker forces the assertions below to read the persisted columns, not in-memory copies
        context.ChangeTracker.Clear();
        var afterFirstRun = (await unitOfWork.ScrobbleRepository.GetAllEventsForSeries(1))
            .Where(e => e.ScrobbleEventType == ScrobbleEventType.ReadStatusUpdate)
            .ToList();
        Assert.Single(afterFirstRun);
        Assert.Equal(TransitionRuleKind.Inactive, afterFirstRun[0].TransitionRuleKind);
        Assert.False(string.IsNullOrEmpty(afterFirstRun[0].RuleHashSnapshot));

        // Deliver it through the real pipeline -> writes the durable ledger row
        await service.ProcessUpdatesSinceLastSync();

        await kavitaPlusApiService.Received().PostScrobbleV3UpdateAsync(
            Arg.Is<ScrobbleV3Dto>(d => d.ScrobbleEventType == ScrobbleEventType.ReadStatusUpdate), Arg.Any<string>());
        Assert.Equal(1, await context.ScrobbleRuleHistory.CountAsync());

        // Second run: the series is still inactive, but the ledger must suppress a re-send
        await service.RunReadStatusTransitionRules();

        var afterSecondRun = (await unitOfWork.ScrobbleRepository.GetAllEventsForSeries(1))
            .Where(e => e.ScrobbleEventType == ScrobbleEventType.ReadStatusUpdate)
            .ToList();
        Assert.Single(afterSecondRun);
        Assert.Equal(afterFirstRun[0].Id, afterSecondRun[0].Id);
    }

    #endregion

    #region Provider token checks

    [Fact]
    public void HasUsableToken_RequiresTokenAndResolvedExpiry()
    {
        var userProvider = new AppUserScrobbleProvider {Provider = ScrobbleProvider.AniList};

        Assert.False(userProvider.HasUsableToken());

        userProvider.AuthenticationToken = "token";
        // Never synced, so the expiry is unknown and the token is assumed usable
        Assert.True(userProvider.HasUsableToken());

        // A sync ran but could not resolve the expiry, assumed valid
        userProvider.LastSyncedUtc = DateTime.UtcNow;
        Assert.True(userProvider.HasUsableToken());

        userProvider.ValidUntilUtc = DateTime.UtcNow.AddHours(1);
        Assert.True(userProvider.HasUsableToken());

        userProvider.ValidUntilUtc = DateTime.UtcNow.AddHours(-1);
        Assert.False(userProvider.HasUsableToken());

        // No expiry (I.e. a Hardcover PAT)
        userProvider.ValidUntilUtc = DateTime.MaxValue;
        Assert.True(userProvider.HasUsableToken());
    }

    [Fact]
    public async Task ProcessUpdatesSinceLastSync_SkipsEventWhenProviderHasNoToken()
    {
        var (unitOfWork, context, _) = await CreateDatabase();
        var (service, licenseService, kavitaPlusApiService, _, _, _) = await Setup(unitOfWork, context);

        licenseService.HasActiveLicense().Returns(Task.FromResult(true));

        var user = await unitOfWork.UserRepository.GetUserByIdAsync(1);
        Assert.NotNull(user);

        // The user only has an AniList token, so a MangaBaka event can never be delivered
        unitOfWork.ScrobbleRepository.Attach(new ScrobbleEvent
        {
            ScrobbleEventType = ScrobbleEventType.ChapterRead,
            ScrobbleProvider = ScrobbleProvider.MangaBaka,
            Format = PlusMediaFormat.Manga,
            SeriesId = 1,
            LibraryId = 1,
            AppUserId = user.Id,
            MangabakaId = 1,
            ChapterNumber = 1,
            VolumeNumber = 1,
        });
        await unitOfWork.CommitAsync();

        await service.ProcessUpdatesSinceLastSync();

        await kavitaPlusApiService.DidNotReceive().PostScrobbleV3UpdateAsync(Arg.Any<ScrobbleV3Dto>(), Arg.Any<string>());

        // Nothing to deliver to, so cleanup removes the event rather than recording a series-level error
        Assert.Equal(0, await context.ScrobbleEvent.CountAsync());
        Assert.Empty(await unitOfWork.ScrobbleRepository.GetAllScrobbleErrorsForSeries(1));
    }

    [Fact]
    public async Task ProcessUpdatesSinceLastSync_SkipsEventWhenTokenExpired()
    {
        var (unitOfWork, context, _) = await CreateDatabase();
        var (service, licenseService, kavitaPlusApiService, _, _, _) = await Setup(unitOfWork, context);

        licenseService.HasActiveLicense().Returns(Task.FromResult(true));
        kavitaPlusApiService.GetRateLimitForProviderAsync(ScrobbleProvider.AniList, Arg.Any<string>(), Arg.Any<string>())
            .Returns(KPlusResult<int>.Success(100));

        var user = await unitOfWork.UserRepository.GetUserByIdAsync(1);
        Assert.NotNull(user);

        user.ScrobbleProviders[ScrobbleProvider.AniList].ValidUntilUtc = DateTime.UtcNow.AddDays(-1);
        user.ScrobbleProviders[ScrobbleProvider.AniList].LastSyncedUtc = DateTime.UtcNow.AddDays(-2);
        unitOfWork.UserRepository.Update(user);
        await unitOfWork.CommitAsync();

        unitOfWork.ScrobbleRepository.Attach(new ScrobbleEvent
        {
            ScrobbleEventType = ScrobbleEventType.ChapterRead,
            ScrobbleProvider = ScrobbleProvider.AniList,
            Format = PlusMediaFormat.Manga,
            SeriesId = 1,
            LibraryId = 1,
            AppUserId = user.Id,
            AniListId = 39115,
            ChapterNumber = 1,
            VolumeNumber = 1,
        });
        await unitOfWork.CommitAsync();

        await service.ProcessUpdatesSinceLastSync();

        await kavitaPlusApiService.DidNotReceive().PostScrobbleV3UpdateAsync(Arg.Any<ScrobbleV3Dto>(), Arg.Any<string>());

        var errors = await unitOfWork.ScrobbleRepository.GetAllScrobbleErrorsForSeries(1);
        var error = Assert.Single(errors);
        Assert.Contains("token has expired", error.Comment);
        Assert.Equal(ScrobbleProvider.AniList, error.Provider);
    }

    #endregion
}
