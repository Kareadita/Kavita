using System;
using System.IO.Abstractions;
using System.Net;
using System.Net.Http;
using System;
using Kavita.API.OpenTelemetry;
using Kavita.API.Services;
using Kavita.API.Services.Helpers;
using Kavita.API.Services.Kobo;
using Kavita.API.Services.Metadata;
using Kavita.API.Services.Plus;
using Kavita.API.Services.Reading;
using Kavita.API.Services.ReadingLists;
using Kavita.API.Services.Scanner;
using Kavita.API.Services.SignalR;
using Kavita.Models.Entities.Enums;
using Kavita.Services.DebugExport;
using Kavita.Services.Helpers;
using Kavita.Services.HostedServices;
using Kavita.Services.Images;
using Kavita.Services.Kobo;
using Kavita.Services.Metadata;
using Kavita.Services.Plus;
using Kavita.Services.Plus.ScrobbleService;
using Kavita.Services.Reading;
using Kavita.Services.ReadingLists;
using Kavita.Services.Scanner;
using Kavita.Services.SignalR;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Kavita.Services.Extensions;

public static class ApplicationServiceExtensions
{

    public static void AddKavitaServices(this IServiceCollection services)
    {
        services.AddScoped<ITokenService, TokenService>();
        services.AddScoped<IFileService, FileService>();
        services.AddScoped<ICacheHelper, CacheHelper>();

        services.AddScoped<IStatsService, StatsService>();
        services.AddScoped<ITaskScheduler, TaskScheduler>();
        services.AddScoped<ICacheService, CacheService>();
        services.AddScoped<IArchiveService, ArchiveService>();
        services.AddScoped<IBackupService, BackupService>();
        services.AddScoped<IExportDatabaseScrubService, ExportDatabaseScrubService>();
        services.AddScoped<IExportLogService, ExportLogService>();
        services.AddScoped<IExportSystemInfoService, ExportSystemInfoService>();
        services.AddScoped<IDebugExportService, DebugExportService>();
        services.AddScoped<ICleanupService, CleanupService>();
        services.AddScoped<IBookService, BookService>();
        services.AddScoped<IVersionUpdaterService, VersionUpdaterService>();
        services.AddScoped<IGithubApiService, GithubApiService>();
        services.AddScoped<IDownloadService, DownloadService>();
        services.AddScoped<IReaderService, ReaderService>();
        services.AddScoped<ReadingItemService>();
        services.AddScoped<IReadingItemService, ReadingItemServiceMetricsWrapper>();
        services.AddScoped<IAccountService, AccountService>();
        services.AddScoped<IEmailService, EmailService>();
        services.AddScoped<IBookmarkService, BookmarkService>();
        services.AddScoped<IThemeService, ThemeService>();
        services.AddScoped<ISeriesService, SeriesService>();
        services.AddScoped<IReadingListService, ReadingListService>();
        services.AddScoped<IDeviceService, DeviceService>();
        services.AddScoped<IStatisticService, StatisticService>();
        services.AddScoped<IMediaErrorService, MediaErrorService>();
        services.AddScoped<IStreamService, StreamService>();
        services.AddScoped<IRatingService, RatingService>();
        services.AddScoped<IPersonService, PersonService>();
        services.AddScoped<IReadingProfileService, ReadingProfileService>();
        services.AddScoped<IKoreaderService, KoreaderService>();
        services.AddScoped<IFontService, FontService>();
        services.AddScoped<IAnnotationService, AnnotationService>();
        services.AddScoped<IOpdsService, OpdsService>();
        services.AddScoped<IOAuthService, OAuthService>();

        services.AddScoped<IUrlValidationService, UrlValidationService>();

        services.AddScoped<ICblExportService, CblExportService>();
        services.AddScoped<ICblGithubService, CblGithubService>();
        services.AddScoped<ICblImportService, CblImportService>();

        services.AddScoped<IScannerService, ScannerService>();
        services.AddScoped<IFolderValidationService, FolderValidationService>();
        services.AddScoped<ProcessSeries>();
        services.AddScoped<IProcessSeries, ProcessSeriesMetricsWrapper>();
        services.AddScoped<IMetadataService, MetadataService>();
        services.AddScoped<IWordCountAnalyzerService, WordCountAnalyzerService>();
        services.AddScoped<IFolderWatchService, FolderWatchService>();
        services.AddSingleton<IMountDetectorService, MountDetectorService>();
        // IFileSystem is scoped; a singleton must not hold a scoped instance, and FileSystem keeps no state
        services.AddSingleton<INativeFileWatcherService>(sp =>
            new NativeFileWatcherService(new FileSystem(), sp.GetRequiredService<ILogger<NativeFileWatcherService>>(), TimeProvider.System,
                sp.GetRequiredService<IFolderWatcherMetrics>()));
        services.AddSingleton<IFolderPollerService>(sp =>
            new FolderPollerService(new FileSystem(), sp.GetRequiredService<ILogger<FolderPollerService>>(),
                sp.GetRequiredService<IFolderWatcherMetrics>()));
        services.AddScoped<ITachiyomiService, TachiyomiService>();
        services.AddScoped<ICollectionTagService, CollectionTagService>();

        services.AddScoped<IFileSystem, FileSystem>();
        services.AddScoped<IDirectoryService, DirectoryService>();
        services.AddScoped<IEventHub, EventHub>();
        services.AddScoped<IPresenceTracker, PresenceTracker>();

        services.AddSingleton<ImagePipeline>();
        services.AddSingleton<IImagePipeline, ImagePipelineMetricsWrapper>();
        services.AddScoped<ICoverDbService, CoverDbService>();
        services.AddScoped<IImageFileService, ImageFileService>();
        services.AddScoped<ICompositeCoverService, CompositeCoverService>();

        services.AddScoped<ILocalizationService, LocalizationService>();
        services.AddScoped<ISettingsService, SettingsService>();
        services.AddScoped<IAuthKeyService, AuthKeyService>();

        services.AddScoped<IKavitaPlusApiService, KavitaPlusApiService>();
        services.AddKeyedScoped<IScrobbleProviderService, MangabakaScrobbleProviderService>(ScrobbleProvider.MangaBaka);
        services.AddKeyedScoped<IScrobbleProviderService, AniListScrobbleProviderService>(ScrobbleProvider.AniList);
        services.AddKeyedScoped<IScrobbleProviderService, MyAnimeListScrobbleProviderService>(ScrobbleProvider.Mal);
        services.AddKeyedScoped<IScrobbleProviderService, HardcoverScrobbleProviderService>(ScrobbleProvider.Hardcover);
        services.AddScoped<IScrobbleRuleService, ScrobbleRuleService>();
        services.AddScoped<IScrobblingService, ScrobblingService>();
        services.AddScoped<ILicenseService, LicenseService>();
        services.AddScoped<IExternalMetadataService, ExternalMetadataService>();
        services.AddScoped<ISmartCollectionSyncService, SmartCollectionSyncService>();
        services.AddScoped<IWantToReadSyncService, WantToReadSyncService>();
        services.AddScoped<IKavitaPlusAuditService, KavitaPlusAuditService>();
        services.AddScoped<IKavitaPlusProviderHealthService, KavitaPlusProviderHealthService>();

        services.AddScoped<IOidcService, OidcService>();

        services.AddScoped<IReadingHistoryService, ReadingHistoryService>();
        services.AddScoped<IClientDeviceService, ClientDeviceService>();
        services.AddScoped<IDeviceTrackingService, DeviceTrackingService>();

        services.AddScoped<IKoboSyncService, KoboSyncService>();
        services.AddScoped<IKoboOptimizationService, KoboOptimizationService>();
        services.AddScoped<IEpubBuilderService, EpubBuilderService>();
        services.AddHttpClient("Kobo", builder =>
        {
            builder.BaseAddress = new Uri("https://storeapi.kobo.com");
            builder.Timeout = TimeSpan.FromMinutes(1);
        }).ConfigurePrimaryHttpMessageHandler(() => new HttpClientHandler
        {
            AllowAutoRedirect = false,
            AutomaticDecompression = DecompressionMethods.None,
            UseCookies = false
        });
        services.AddHttpClient("KoboReadingServices", builder =>
        {
            builder.BaseAddress = new Uri("https://readingservices.kobo.com");
            builder.Timeout = TimeSpan.FromMinutes(1);
        }).ConfigurePrimaryHttpMessageHandler(() => new HttpClientHandler
        {
            AllowAutoRedirect = false,
            AutomaticDecompression = DecompressionMethods.None,
            UseCookies = false
        });

        services.AddScoped<IProcessRunner, ProcessRunner>();
        services.AddScoped<IFileCacheService, FileCacheService>();
        services.AddSingleton<IKepubifyConverterService, KepubifyConverterService>();
        services.AddSingleton<IKoboBuildService, KoboBuildService>();
        services.AddSingleton<IReadingSessionService, ReadingSessionService>();
        services.AddSingleton<IEntityNamingService, EntityNamingService>();
        services.AddSingleton<IProgressThrottle, ProgressThrottle>();
        services.AddSingleton<IActivityTracker, ActivityTracker>();
        services.AddSingleton<ActiveUserTrackerService>(); // This is required for the below lines. It allows IHostedService.StopAsync() to be called on shutdown
        services.AddSingleton<IActiveUserTrackerService>(sp => sp.GetRequiredService<ActiveUserTrackerService>());
        services.AddHostedService(sp => sp.GetRequiredService<ActiveUserTrackerService>());

        services.AddHostedService<StartupTasksHostedService>();
        services.AddHostedService<KepubifyCheckHostedService>();
    }

}
