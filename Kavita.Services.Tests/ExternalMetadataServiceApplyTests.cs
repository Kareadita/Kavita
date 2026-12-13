using Hangfire;
using Hangfire.InMemory;
using Kavita.API.Database;
using Kavita.API.Repositories;
using Kavita.Database;
using Kavita.API.Services;
using Kavita.API.Services.Metadata;
using Kavita.API.Services.Plus;
using Kavita.API.Services.SignalR;
using Kavita.Database.Tests;
using Kavita.Models.Builders;
using Kavita.Models.Constants;
using Kavita.Models.DTOs;
using Kavita.Models.DTOs.KavitaPlus;
using Kavita.Models.DTOs.KavitaPlus.ExternalMetadata;
using Kavita.Models.DTOs.KavitaPlus.Metadata;
using Kavita.Models.DTOs.Recommendation;
using Kavita.Models.DTOs.SeriesDetail;
using Kavita.Models.DTOs.SignalR;
using Kavita.Models.Entities.Enums;
using Kavita.Models.Entities.Enums.Audit;
using Kavita.Services.Plus;
using Kavita.Services.SignalR;
using Kavita.Services.Tests.Helpers;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using NSubstitute;
using Xunit.Abstractions;

namespace Kavita.Services.Tests;

[Collection(HangfireStorageCollection.Name)]
public class ExternalMetadataServiceApplyTests : AbstractDbTest
{
    private readonly IEventHub _eventHub = Substitute.For<IEventHub>();
    private readonly IKavitaPlusApiService _kavitaPlusApi = Substitute.For<IKavitaPlusApiService>();
    private IUnitOfWork _unitOfWork = null!;
    private DataContext _context = null!;

    public ExternalMetadataServiceApplyTests(ITestOutputHelper outputHelper) : base(outputHelper)
    {
        JobStorage.Current = new InMemoryStorage();
    }

    [Fact]
    public async Task PageVisit_ReturnsWithoutWritingMetadata_AndQueuesApply()
    {
        var (service, seriesId) = await Setup();

        var result = await service.TryMatchAndLoadMetadataForSeries(seriesId, LibraryType.Manga, MetadataFetchTrigger.OnDemand);

        Assert.NotNull(result?.Series);
        Assert.Empty(await Genres(seriesId));
        Assert.Single(QueuedApplies());
    }

    [Fact]
    public async Task PageVisit_DoesNotSetValidUntil()
    {
        var (service, seriesId) = await Setup();

        await service.TryMatchAndLoadMetadataForSeries(seriesId, LibraryType.Manga, MetadataFetchTrigger.OnDemand);

        Assert.True(await _unitOfWork.ExternalSeriesMetadataRepository.NeedsDataRefresh(seriesId));
    }

    [Fact]
    public async Task ApplyExternalMetadataForSeries_WritesMetadataAndValidUntil_ThenSendsUpdate()
    {
        var (service, seriesId) = await Setup();
        var refreshNeededWhenSent = true;
        _eventHub.When(h => h.SendMessageAsync(MessageFactory.ExternalMetadataUpdate, Arg.Any<SignalRMessageDto>(), Arg.Any<bool>(), Arg.Any<CancellationToken>()))
            .Do(_ => refreshNeededWhenSent = _unitOfWork.ExternalSeriesMetadataRepository.NeedsDataRefresh(seriesId).GetAwaiter().GetResult());

        await service.TryMatchAndLoadMetadataForSeries(seriesId, LibraryType.Manga, MetadataFetchTrigger.OnDemand);
        await service.ApplyExternalMetadataForSeries(seriesId);

        Assert.Equal(["Ecchi"], await Genres(seriesId));
        Assert.False(await _unitOfWork.ExternalSeriesMetadataRepository.NeedsDataRefresh(seriesId));
        Assert.False(refreshNeededWhenSent);
        await _kavitaPlusApi.Received(1).GetSeriesDetailV3Async(Arg.Any<SeriesDetailRequestV3Dto>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task ApplyExternalMetadataForSeries_DontMatchSetWhileQueued_WritesNothing()
    {
        var (service, seriesId) = await Setup();

        await service.TryMatchAndLoadMetadataForSeries(seriesId, LibraryType.Manga, MetadataFetchTrigger.OnDemand);
        _context.ChangeTracker.Clear();
        await service.UpdateSeriesDontMatch(seriesId, true);
        _context.ChangeTracker.Clear();

        await service.ApplyExternalMetadataForSeries(seriesId);

        Assert.Empty(await Genres(seriesId));
        Assert.False(await _context.ExternalSeriesMetadata.AnyAsync(m => m.SeriesId == seriesId));
    }

    [Fact]
    public async Task PageVisit_ApplyAlreadyQueued_DoesNotQueueAgain()
    {
        var (service, seriesId) = await Setup();

        await service.TryMatchAndLoadMetadataForSeries(seriesId, LibraryType.Manga, MetadataFetchTrigger.OnDemand);
        await service.TryMatchAndLoadMetadataForSeries(seriesId, LibraryType.Manga, MetadataFetchTrigger.OnDemand);

        Assert.Single(QueuedApplies());
    }

    [Fact]
    public async Task ScheduledRefresh_AppliesInline()
    {
        var (service, seriesId) = await Setup();

        await service.TryMatchAndLoadMetadataForSeries(seriesId, LibraryType.Manga, MetadataFetchTrigger.ScheduledRefresh);

        Assert.Equal(["Ecchi"], await Genres(seriesId));
        Assert.Empty(QueuedApplies());
    }

    private async Task<(ExternalMetadataService Service, int SeriesId)> Setup()
    {
        var (unitOfWork, context, mapper) = await CreateDatabase();

        var settings = await unitOfWork.SettingsRepository.GetMetadataSettings();
        settings.Enabled = true;
        settings.EnableGenres = true;
        settings.EnableCoverImage = false;
        settings.EnableVolumeCoverImage = false;
        settings.EnableChapterCoverImage = false;
        context.MetadataSettings.Update(settings);

        var library = await context.Library.SingleAsync(l => l.Id == 1);
        library.MetadataProvider = MetadataProvider.Mangabaka;
        context.AppUser.Add(new AppUserBuilder("Joe", "Joe").WithRole(PolicyConstants.AdminRole).WithLibrary(library).Build());

        var series = new SeriesBuilder("Test").WithLibraryId(1).WithMetadata(new SeriesMetadataBuilder().Build()).Build();
        series.MangaBakaId = 1;
        series.AniListId = 1;
        context.Series.Add(series);
        await context.SaveChangesAsync();

        _kavitaPlusApi.GetSeriesDetailV3Async(Arg.Any<SeriesDetailRequestV3Dto>(), Arg.Any<CancellationToken>())
            .Returns(KPlusResult<SeriesDetailPlusApiDto?>.Success(new SeriesDetailPlusApiDto
            {
                Recommendations = [], Reviews = [], Ratings = [],
                Series = new ExternalSeriesDetailDto { Name = "Test", Genres = ["Ecchi"] },
            }));

        var licenseService = Substitute.For<ILicenseService>();
        licenseService.HasActiveLicense(Arg.Any<bool>(), Arg.Any<CancellationToken>()).Returns(true);

        var service = new ExternalMetadataService(unitOfWork, Substitute.For<ILogger<ExternalMetadataService>>(), mapper,
            licenseService, Substitute.For<IScrobblingService>(), _eventHub, Substitute.For<ICoverDbService>(),
            _kavitaPlusApi, DetailCache(), Substitute.For<IKavitaPlusAuditService>(), Substitute.For<IImageFileService>());

        context.ChangeTracker.Clear();
        _unitOfWork = unitOfWork;
        _context = context;
        return (service, series.Id);
    }

    private async Task<List<string>> Genres(int seriesId)
    {
        _context.ChangeTracker.Clear();
        return await _context.SeriesMetadata.Where(m => m.SeriesId == seriesId).SelectMany(m => m.Genres).Select(g => g.Title).ToListAsync();
    }

    private static List<string> QueuedApplies()
    {
        return JobStorage.Current.GetMonitoringApi().EnqueuedJobs("default", 0, int.MaxValue)
            .Where(j => j.Value.Job.Method.Name == nameof(IExternalMetadataService.ApplyExternalMetadataForSeries))
            .Select(j => j.Key)
            .ToList();
    }

    /// <summary>
    /// A file cache that keeps the series detail in memory, so a second read gets what the first fetch stored
    /// </summary>
    private static IFileCacheService DetailCache()
    {
        var stored = new Dictionary<string, KPlusResult<SeriesDetailPlusApiDto?>?>();
        var fileCache = Substitute.For<IFileCacheService>();
        fileCache.GetOrFetchAsync(Arg.Any<string>(), Arg.Any<string>(), Arg.Any<TimeSpan>(),
                Arg.Any<Func<CancellationToken, Task<KPlusResult<SeriesDetailPlusApiDto?>?>>>(),
                Arg.Any<Func<KPlusResult<SeriesDetailPlusApiDto?>?, bool>?>(), Arg.Any<CancellationToken>())
            .Returns(async ci =>
            {
                var key = ci.ArgAt<string>(0);
                if (stored.TryGetValue(key, out var cached)) return cached;

                var value = await ci.ArgAt<Func<CancellationToken, Task<KPlusResult<SeriesDetailPlusApiDto?>?>>>(3)(CancellationToken.None);
                stored[key] = value;
                return value;
            });
        return fileCache;
    }
}
