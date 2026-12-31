using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Linq;
using System.Net.Http;
using System.Runtime.InteropServices;
using System.Runtime.Intrinsics.X86;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using Flurl.Http;
using Kavita.API.Database;
using Kavita.API.Repositories;
using Kavita.API.Services;
using Kavita.API.Services.Kobo;
using Kavita.API.Services.Plus;
using Kavita.Common;
using Kavita.Common.EnvironmentInfo;
using Kavita.Common.Extensions;
using Kavita.Common.Helpers;
using Kavita.Database;
using Kavita.Database.Extensions;
using Kavita.Models.Constants;
using Kavita.Models.DTOs.KavitaPlus.License;
using Kavita.Models.DTOs.KavitaPlus.Manage;
using Kavita.Models.DTOs.Kobo;
using Kavita.Models.DTOs.Settings;
using Kavita.Models.DTOs.Stats;
using Kavita.Models.DTOs.Stats.V3;
using Kavita.Models.Entities;
using Kavita.Models.Entities.Enums;
using Kavita.Models.Entities.Enums.Audit;
using Kavita.Models.Entities.User;
using Kavita.Services.Scanner;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Kavita.Services;

/// <summary>
/// This is for reporting to the stat server
/// </summary>
public class StatsService : IStatsService
{
    private readonly ILogger<StatsService> _logger;
    private readonly IUnitOfWork _unitOfWork;
    private readonly DataContext _context;
    private readonly ILicenseService _licenseService;
    private readonly UserManager<AppUser> _userManager;
    private readonly IEmailService _emailService;
    private readonly ICacheService _cacheService;
    private readonly IKepubifyConverterService _kepubifyConverterService;
    private readonly IStatisticService _statisticService;

    private readonly string _apiUrl;
    private const string ApiKey = "MsnvA2DfQqxSK5jh"; // It's not important this is public, just a way to keep bots from hitting the API willy-nilly
    private const string RedactedKoboModel = "Redacted";
    private static readonly Regex KoboModelPattern = new(@"^Kobo [A-Za-z0-9 ]{1,32}$", RegexOptions.None, TimeSpan.FromMilliseconds(100));

    public StatsService(ILogger<StatsService> logger, IUnitOfWork unitOfWork, DataContext context,
        ILicenseService licenseService, UserManager<AppUser> userManager, IEmailService emailService,
        ICacheService cacheService, IKepubifyConverterService kepubifyConverterService,
        IStatisticService statisticService, IHostEnvironment environment)
    {
        _logger = logger;
        _unitOfWork = unitOfWork;
        _context = context;
        _licenseService = licenseService;
        _userManager = userManager;
        _emailService = emailService;
        _cacheService = cacheService;
        _kepubifyConverterService = kepubifyConverterService;
        _statisticService = statisticService;

        FlurlConfiguration.ConfigureClientForUrl(Configuration.StatsApiUrl);

        _apiUrl = environment.IsDevelopment() ? "http://localhost:5001" : Configuration.StatsApiUrl;
    }

    /// <summary>
    /// Due to all instances firing this at the same time, we can DDOS our server. This task when fired will schedule the task to be run
    /// randomly over a six-hour spread
    /// </summary>
    /// <param name="ct"></param>
    public async Task Send(CancellationToken ct = default)
    {
        var allowStatCollection = (await _unitOfWork.SettingsRepository.GetSettingsDtoAsync(ct)).AllowStatCollection;
        if (!allowStatCollection)
        {
            return;
        }

        await SendData();
    }

    /// <summary>
    /// This must be public for Hangfire. Do not call this directly.
    /// </summary>
    // ReSharper disable once MemberCanBePrivate.Global
    public async Task SendData(CancellationToken ct = default)
    {
        var sw = Stopwatch.StartNew();
        var data = await GetStatV3Payload();
        _logger.LogDebug("Collecting stats took {Time} ms", sw.ElapsedMilliseconds);
        sw.Stop();
        await SendDataToStatsServer(data, ct);
    }


    private async Task SendDataToStatsServer(ServerInfoV3Dto data, CancellationToken ct = default)
    {
        var responseContent = string.Empty;

        try
        {
            var response = await (_apiUrl + "/api/v3/stats")
                .WithBasicHeaders(ApiKey)
                .PostJsonAsync(data, cancellationToken: ct);

            if (response.StatusCode != StatusCodes.Status200OK)
            {
                _logger.LogError("KavitaStats did not respond successfully. {Content}", response);
            }

            // Increment stats api hits
            await _context.Database.ExecuteSqlAsync(
                $"""
                 UPDATE ServerSetting
                 SET Value = CAST(CAST(Value AS INTEGER) + 1 AS TEXT)
                 WHERE Key = {ServerSettingKey.StatsApiHits}
                 """, cancellationToken: ct);

        }
        catch (HttpRequestException e)
        {
            var info = new
            {
                dataSent = data,
                response = responseContent
            };

            _logger.LogError(e, "KavitaStats did not respond successfully. {Content}", info);
        }
        catch (Exception e)
        {
            _logger.LogError(e, "An error happened during the request to KavitaStats");
        }
    }


    public async Task<ServerInfoSlimDto> GetServerInfoSlim(CancellationToken ct = default)
    {
        var serverSettings = await _unitOfWork.SettingsRepository.GetSettingsDtoAsync(ct);
        return new ServerInfoSlimDto()
        {
            InstallId = serverSettings.InstallId,
            KavitaVersion = serverSettings.InstallVersion,
            IsDocker = OsInfo.IsDocker,
            IsWindows = OperatingSystem.IsWindows(),
            FirstInstallDate = serverSettings.FirstInstallDate,
            FirstInstallVersion = serverSettings.FirstInstallVersion
        };
    }

    public async Task SendCancellation(CancellationToken ct = default)
    {
        _logger.LogInformation("Informing KavitaStats that this instance is no longer sending stats");
        var installId = (await _unitOfWork.SettingsRepository.GetSettingsDtoAsync(ct)).InstallId;

        var responseContent = string.Empty;

        try
        {
            var response = await (_apiUrl + "/api/v2/stats/opt-out?installId=" + installId)
                .WithBasicHeaders(ApiKey)
                .WithTimeout(TimeSpan.FromSeconds(30))
                .PostAsync(cancellationToken: ct);

            if (response.StatusCode != StatusCodes.Status200OK)
            {
                _logger.LogError("KavitaStats did not respond successfully. {Content}", response);
            }
        }
        catch (HttpRequestException e)
        {
            _logger.LogError(e, "KavitaStats did not respond successfully. {Response}", responseContent);
        }
        catch (Exception e)
        {
            _logger.LogError(e, "An error happened during the request to KavitaStats");
        }
    }

    private static async Task<long> PingStatsApi()
    {
        try
        {
            var sw = Stopwatch.StartNew();
            var response = await (Configuration.StatsApiUrl + "/api/health/")
                .WithBasicHeaders(ApiKey)
                .GetAsync();

            if (response.StatusCode == StatusCodes.Status200OK)
            {
                sw.Stop();
                return sw.ElapsedMilliseconds;
            }
        }
        catch (Exception)
        {
            /* Swallow */
        }

        return 0;
    }

    private async Task<int> MaxSeriesInAnyLibrary()
    {
        // If first time flow, return 0
        if (!await _context.Series.AnyAsync()) return 0;
        return await _context.Series
            .Select(s => _context.Library.Where(l => l.Id == s.LibraryId).SelectMany(l => l.Series!).Count())
            .MaxAsync();
    }

    private async Task<int> MaxVolumesInASeries()
    {
        // If first time flow, just return 0
        if (!await _context.Volume.AnyAsync()) return 0;
        return await _context.Volume
            .Select(v => new
            {
                v.SeriesId,
                Count = _context.Series.Where(s => s.Id == v.SeriesId).SelectMany(s => s.Volumes!).Count()
            })
            .AsNoTracking()
            .AsSplitQuery()
            .MaxAsync(d => d.Count);
    }

    private async Task<int> MaxChaptersInASeries()
    {
        // If first time flow, just return 0
        if (!await _context.Chapter.AnyAsync()) return 0;

        return await _context.Series
            .AsNoTracking()
            .AsSplitQuery()
            .MaxAsync(s => s.Volumes!
                .Where(v => v.MinNumber == Parser.LooseLeafVolumeNumber)
                .SelectMany(v => v.Chapters!)
                .Count());
    }

    private async Task<Dictionary<int, List<KoboDeviceStatV3>>> GetKoboDevicesByUser()
    {
        // Read the rows directly, GetDeviceProfile hides the steps when the admin turned image processing off
        var profiles = await _context.KoboDeviceProfile
            .Select(p => new
            {
                p.AppUserId,
                Device = new KoboDeviceStatV3
                {
                    Model = p.KoboModelId,
                    Preset = p.Preset,
                    IsGreyscale = p.IsGreyscale,
                    Quality = p.ImageSteps.Quality,
                    AutoContrast = p.ImageSteps.AutoContrast,
                    BlackLevel = p.ImageSteps.BlackLevel,
                    CropMargins = p.ImageSteps.CropMargins,
                    Spreads = p.ImageSteps.Spreads,
                    GammaSet = p.ImageSteps.Gamma != null,
                    Upscale = p.ImageSteps.AllowUpscale,
                    ReadingDirectionOverride = p.ReadingDirectionOverride
                }
            })
            .ToListAsync();

        return profiles
            .GroupBy(p => p.AppUserId)
            .ToDictionary(g => g.Key,
                g => g.Select(p => p.Device with { Model = KoboModelForStats(p.Device.Model) }).ToList());
    }

    /// <summary>
    /// The Kobo model to report. The header is client-supplied text, so anything that does not look like a model
    /// name ("Kobo Libra 2") is sent as Redacted and never leaves the server. Null when no model was reported
    /// </summary>
    internal static string? KoboModelForStats(string? model)
    {
        if (string.IsNullOrWhiteSpace(model) || model.Equals("unknown", StringComparison.OrdinalIgnoreCase)) return null;

        return KoboModelPattern.IsMatch(model) ? model : RedactedKoboModel;
    }

    /// <summary>
    /// Null when unconfirmed or when off
    /// </summary>
    /// <param name="isWatched">Mounts are only detected while folder watching is on, so with it off they may be stale</param>
    internal static bool? OnNetworkMountForStats(LibraryFolderWatchState state, bool isWatched)
    {
        if (!isWatched || state.Mounts.Count == 0) return null;

        return state.Mounts.Any(m => m.Result is LibraryFolderWatchState.MountResult.Network);
    }

    private async Task<Dictionary<int, int>> CountMultiFileEpubChaptersByLibrary()
    {
        var sw = Stopwatch.StartNew();
        var libraryIds = await _context.MangaFile
            .Where(f => f.Format == MangaFormat.Epub)
            .GroupBy(f => new { f.ChapterId, f.Chapter.Volume.Series.LibraryId })
            .Where(g => g.Count() > 1)
            .Select(g => g.Key.LibraryId)
            .ToListAsync();
        _logger.LogDebug("[StatsService] Counted {Count} multi-file epub chapters in {ElapsedMs} ms", libraryIds.Count, sw.ElapsedMilliseconds);

        return libraryIds
            .GroupBy(id => id)
            .ToDictionary(g => g.Key, g => g.Count());
    }

    private async Task<Dictionary<int, int>> CountSeriesInMatchStateByLibrary(MatchStateOption state)
    {
        return await _context.Series
            .Where(s => s.Library.AllowMetadataMatching)
            .FilterMatchState(state)
            .GroupBy(s => s.LibraryId)
            .Select(g => new { LibraryId = g.Key, Count = g.Count() })
            .ToDictionaryAsync(x => x.LibraryId, x => x.Count);
    }

    private async Task<Dictionary<int, SeriesShapeCounts>> CountSeriesShapesByLibrary()
    {
        var shapes = await _context.Series
            .Where(s => s.Library.Type == LibraryType.Comic || s.Library.Type == LibraryType.ComicVine)
            .Select(s => new
            {
                s.LibraryId,
                HasVolumes = s.Volumes.Any(v => v.MinNumber != ParserConstants.LooseLeafVolumeNumber
                                                && v.MinNumber != ParserConstants.SpecialVolumeNumber),
                HasIssues = s.Volumes.Any(v => v.MinNumber == ParserConstants.LooseLeafVolumeNumber)
            })
            .ToListAsync();

        return shapes
            .GroupBy(s => s.LibraryId)
            .ToDictionary(g => g.Key, g => new SeriesShapeCounts(
                g.Count(s => s.HasVolumes && !s.HasIssues),
                g.Count(s => !s.HasVolumes && s.HasIssues),
                g.Count(s => s.HasVolumes && s.HasIssues)));
    }

    private async Task<List<MatchProviderStatV3>> GetMatchProviderStats()
    {
        var series = _context.Series;
        return
        [
            new() { Provider = ScrobbleProvider.AniList, Count = await series.CountAsync(s => s.AniListId > 0) },
            new() { Provider = ScrobbleProvider.Mal, Count = await series.CountAsync(s => s.MalId > 0) },
            new() { Provider = ScrobbleProvider.MangaBaka, Count = await series.CountAsync(s => s.MangaBakaId > 0) },
            new() { Provider = ScrobbleProvider.Hardcover, Count = await series.CountAsync(s => s.HardcoverId > 0) },
            new() { Provider = ScrobbleProvider.Cbr, Count = await series.CountAsync(s => s.CbrId > 0) },
        ];
    }

    private static int CountMissingSeries(string? missingSeriesFromSource)
    {
        if (string.IsNullOrEmpty(missingSeriesFromSource)) return 0;

        return missingSeriesFromSource.Split("<br/>", StringSplitOptions.RemoveEmptyEntries).Length;
    }

    private async Task SetKavitaPlusState(ServerInfoV3Dto dto)
    {
        var licenseKey = (await _unitOfWork.SettingsRepository.GetSettingAsync(ServerSettingKey.LicenseKey)).Value;
        if (string.IsNullOrEmpty(licenseKey))
        {
            dto.KavitaPlusState = KavitaPlusState.None;
            return;
        }

        LicenseInfoDto? info;
        try
        {
            info = await _licenseService.GetLicenseInfo();
        }
        catch (Exception)
        {
            info = null;
        }

        if (info == null)
        {
            dto.KavitaPlusState = KavitaPlusState.Unreachable;
            return;
        }

        dto.KavitaPlusState = ToStatsKavitaPlusState(info.State);
        dto.KavitaPlusIsFree = info.PriceAmount == null ? null : info.PriceAmount == 0;
    }

    internal static KavitaPlusState ToStatsKavitaPlusState(KavitaPlusSubscriptionState state)
    {
        return state switch
        {
            KavitaPlusSubscriptionState.Active => KavitaPlusState.Active,
            KavitaPlusSubscriptionState.Cancelling => KavitaPlusState.Cancelling,
            KavitaPlusSubscriptionState.Paused => KavitaPlusState.Paused,
            KavitaPlusSubscriptionState.Expired => KavitaPlusState.Expired,
            KavitaPlusSubscriptionState.Cancelled => KavitaPlusState.Expired,
            _ => throw new ArgumentOutOfRangeException(nameof(state), state, null)
        };
    }

    private static CpuArchitecture GetCpuArchitecture()
    {
        return RuntimeInformation.ProcessArchitecture switch
        {
            Architecture.X64 => CpuArchitecture.X64,
            Architecture.X86 => CpuArchitecture.X86,
            Architecture.Arm64 => CpuArchitecture.Arm64,
            Architecture.Arm => CpuArchitecture.Arm,
            _ => CpuArchitecture.Other
        };
    }

    private static X64InstructionLevel? GetX64InstructionLevel()
    {
        if (RuntimeInformation.ProcessArchitecture is not (Architecture.X64 or Architecture.X86)) return null;

        // .NET exposes no CMPXCHG16B check; every CPU with SSE4.2 has it
        var isV2 = Sse3.IsSupported && Ssse3.IsSupported && Sse41.IsSupported && Sse42.IsSupported && Popcnt.IsSupported;
        if (!isV2) return X64InstructionLevel.V1;

        var isV3 = Avx2.IsSupported && Bmi1.IsSupported && Bmi2.IsSupported && Fma.IsSupported && Lzcnt.IsSupported;
        return isV3 ? X64InstructionLevel.V3 : X64InstructionLevel.V2;
    }

    private async Task<ServerInfoV3Dto> GetStatV3Payload()
    {
        var serverSettings = await _unitOfWork.SettingsRepository.GetSettingsDtoAsync();
        var mediaSettings = await _unitOfWork.SettingsRepository.GetMetadataSettings();
        var dto = new ServerInfoV3Dto()
        {
            InstallId = serverSettings.InstallId,
            KavitaVersion = serverSettings.InstallVersion,
            InitialKavitaVersion = serverSettings.FirstInstallVersion,
            InitialInstallDate = (DateTime)serverSettings.FirstInstallDate!,
            IsDocker = OsInfo.IsDocker,
            Os = RuntimeInformation.OSDescription,
            NumOfCores = Math.Max(Environment.ProcessorCount, 1),
            CpuArchitecture = GetCpuArchitecture(),
            X64InstructionLevel = GetX64InstructionLevel(),
            DotnetVersion = Environment.Version.ToString(),
            OpdsEnabled = serverSettings.EnableOpds,
            EnableFolderWatching = serverSettings.EnableFolderWatching,
            EncodeMediaAs = serverSettings.EncodeMediaAs,
            MatchedMetadataEnabled = mediaSettings.Enabled,
            OidcEnabled = !string.IsNullOrEmpty(serverSettings.OidcConfig.Authority),
        };

        dto.OsLocale = CultureInfo.CurrentCulture.EnglishName;
        dto.LastReadTime = await _unitOfWork.AppUserProgressRepository.GetLatestProgress();
        dto.MaxSeriesInALibrary = await MaxSeriesInAnyLibrary();
        dto.MaxVolumesInASeries = await MaxVolumesInASeries();
        dto.MaxChaptersInASeries = await MaxChaptersInASeries();
        dto.TotalFiles = await _context.MangaFile.CountAsync();
        dto.TotalGenres = await _context.Genre.CountAsync();
        dto.TotalPeople = await _context.Person.CountAsync();
        dto.TotalSeries = await _context.Series.CountAsync();
        dto.TotalLibraries = await _context.Library.CountAsync();
        dto.NumberOfCollections =  await _context.AppUserCollection.CountAsync();
        dto.NumberOfReadingLists = await _context.ReadingList.CountAsync();

        try
        {
            dto.ActiveKavitaPlusSubscription = await _licenseService.HasActiveLicense();
        }
        catch (Exception)
        {
            dto.ActiveKavitaPlusSubscription = false;
        }

        await SetKavitaPlusState(dto);

        // Find a random cbz/zip file and open it for reading
        await OpenRandomFile(dto);
        dto.TimeToPingKavitaStatsApi = await PingStatsApi();

        #region Relationships

        dto.Relationships = await _context.SeriesRelation
            .GroupBy(sr => sr.RelationKind)
            .Select(g => new RelationshipStatV3
            {
                Relationship = g.Key,
                Count = g.Count()
            })
            .ToListAsync();

        #endregion

        dto.MediaErrors = await _context.MediaError
            .GroupBy(e => e.Reason)
            .Select(g => new MediaErrorStatV3
            {
                Reason = g.Key,
                Count = g.Count(),
                DismissedCount = g.Count(e => e.IsDismissed)
            })
            .ToListAsync();

        dto.ImageOrigins = await _context.ImageFile
            .GroupBy(f => f.Origin)
            .Select(g => new ImageOriginStat { Origin = g.Key, Count = g.Count() })
            .ToListAsync();

        dto.KepubifyEnabled = serverSettings.EnableKepubify;
        var kepubifyStatus = _kepubifyConverterService.Status;
        if (kepubifyStatus.Status != KepubifyCheckStatus.Checking)
        {
            dto.KepubifySource = kepubifyStatus.Source;
            dto.KepubifyOffReason = kepubifyStatus.Reason;
        }

        var koboDefaults = await _unitOfWork.SettingsRepository.GetKoboServerDefaultsAsync();
        dto.KoboImageProcessingDisabled = koboDefaults.DisableImageProcessing;
        dto.KoboDefaultsChanged = koboDefaults.ImageSteps != new KoboImageStepDto();

        var clientTypes = await _statisticService.GetClientTypeBreakdown(DateTime.UtcNow.AddDays(-30));
        dto.ClientDeviceTypes = clientTypes.Records
            .Select(r => new ClientDeviceTypeStatV3 { ClientType = r.Value, ActiveCount = (int) r.Count })
            .ToList();

        var koboDevicesByUser = await GetKoboDevicesByUser();
        dto.KoboDeviceCount = koboDevicesByUser.Values.Sum(d => d.Count);

        var multiFileEpubChapters = await CountMultiFileEpubChaptersByLibrary();

        dto.MatchProviders = await GetMatchProviderStats();
        dto.KavitaPlusFailures = await _context.KavitaPlusAuditLogs
            .Where(a => a.Status == AuditStatus.Failure && a.CreatedUtc >= DateTime.UtcNow.AddDays(-30))
            .GroupBy(a => a.Category)
            .Select(g => new KavitaPlusFailureStatV3 { Category = g.Key, Count = g.Count() })
            .ToListAsync();

        var scrobbleBacklog = _context.ScrobbleEvent.Where(e => !e.IsProcessed && !e.IsErrored);
        dto.ScrobbleBacklogCount = await scrobbleBacklog.CountAsync();
        var oldestBacklogUtc = await scrobbleBacklog.MinAsync(e => (DateTime?) e.CreatedUtc);
        dto.ScrobbleBacklogOldestDays = oldestBacklogUtc == null ? null : (int) (DateTime.UtcNow - oldestBacklogUtc.Value).TotalDays;

        var matchedByLibrary = await CountSeriesInMatchStateByLibrary(MatchStateOption.Matched);
        var notMatchedByLibrary = await CountSeriesInMatchStateByLibrary(MatchStateOption.NotMatched);
        var matchFailedByLibrary = await CountSeriesInMatchStateByLibrary(MatchStateOption.Error);
        var matchOptedOutByLibrary = await CountSeriesInMatchStateByLibrary(MatchStateOption.DontMatch);
        var seriesShapesByLibrary = await CountSeriesShapesByLibrary();

        #region Libraries
        var allLibraries = (await _unitOfWork.LibraryRepository.GetLibrariesAsync(LibraryIncludes.Folders |
            LibraryIncludes.FileTypes | LibraryIncludes.ExcludePatterns | LibraryIncludes.AppUser)).ToList();
        dto.Libraries ??= [];
        foreach (var library in allLibraries)
        {
            var libDto = new LibraryStatV3();
            libDto.IncludeInDashboard = library.IncludeInDashboard;
            libDto.IncludeInSearch = library.IncludeInSearch;
            libDto.LastScanned = library.LastScanned;
            libDto.NumberOfFolders = library.Folders.Count;
            libDto.FileTypes = library.LibraryFileTypes.Select(s => s.FileTypeGroup).Distinct().ToList();
            libDto.UsingExcludePatterns = library.LibraryExcludePatterns.Any(p => !string.IsNullOrEmpty(p.Pattern));
            libDto.UsingFolderWatching = library.FolderWatchMode != FolderWatchMode.Off; // TODO: Remove this once we finish the File Watcher rework
            libDto.FolderWatchMode = library.FolderWatchMode;
            libDto.FolderWatchMethod = serverSettings.EnableFolderWatching
                ? library.FolderWatchState.WatchMethod(library.FolderWatchMode)
                : FolderWatchMethod.Off;
            libDto.CreateCollectionsFromMetadata = library.ManageCollections;
            libDto.CreateReadingListsFromMetadata = library.ManageReadingLists;
            libDto.EnabledMetadata = library.EnableMetadata;
            libDto.LibraryType = library.Type;
            libDto.MetadataProvider = library.MetadataProvider;
            libDto.LastScanDurationMs = library.ScanInfo.Normal?.DurationMs;
            libDto.LastScanFolderCount = library.ScanInfo.Normal?.WalkedFolderCount;
            libDto.LastScanListMs = library.ScanInfo.Normal?.ListMs;
            libDto.LastScanWalkMs = library.ScanInfo.Normal?.WalkMs;
            libDto.LastScanParseMs = library.ScanInfo.Normal?.ParseMs;
            libDto.LastScanOutcome = library.ScanInfo.LastOutcome;
            libDto.OnNetworkMount = OnNetworkMountForStats(library.FolderWatchState,
                serverSettings.EnableFolderWatching && library.FolderWatchMode != FolderWatchMode.Off);
            libDto.MultiFileEpubChapterCount = multiFileEpubChapters.GetValueOrDefault(library.Id);

            if (library.AllowMetadataMatching)
            {
                libDto.SeriesMatched = matchedByLibrary.GetValueOrDefault(library.Id);
                libDto.SeriesNotMatched = notMatchedByLibrary.GetValueOrDefault(library.Id);
                libDto.SeriesMatchFailed = matchFailedByLibrary.GetValueOrDefault(library.Id);
                libDto.SeriesMatchOptedOut = matchOptedOutByLibrary.GetValueOrDefault(library.Id);
            }

            if (library.Type is LibraryType.Comic or LibraryType.ComicVine)
            {
                var seriesShapes = seriesShapesByLibrary.GetValueOrDefault(library.Id, new SeriesShapeCounts(0, 0, 0));
                libDto.ComicSeriesVolumesOnly = seriesShapes.VolumesOnly;
                libDto.ComicSeriesIssuesOnly = seriesShapes.IssuesOnly;
                libDto.ComicSeriesVolumesAndIssues = seriesShapes.VolumesAndIssues;
            }

            dto.Libraries.Add(libDto);
        }
        #endregion

        #region Users

        // Create a dictionary mapping user IDs to the libraries they have access to
        var userLibraryAccess = allLibraries
            .SelectMany(l => l.AppUsers.Select(appUser => new { l, appUser.Id }))
            .GroupBy(x => x.Id)
            .ToDictionary(g => g.Key, g => g.Select(x => x.l).ToList());
        dto.Users ??= [];
        var allUsers = await _unitOfWork.UserRepository.GetAllUsersAsync(AppUserIncludes.UserPreferences
                                                                         | AppUserIncludes.ReadingLists | AppUserIncludes.Bookmarks
                                                                         | AppUserIncludes.Collections | AppUserIncludes.Devices
                                                                         | AppUserIncludes.Ratings
                                                                         | AppUserIncludes.SmartFilters | AppUserIncludes.WantToRead, false);
        var lastReadTimes = await _context.AppUserProgresses
            .GroupBy(p => p.AppUserId)
            .Select(g => new { AppUserId = g.Key, LastReadTime = g.Max(p => p.LastModifiedUtc) })
            .ToDictionaryAsync(x => x.AppUserId, x => x.LastReadTime);
        foreach (var user in allUsers)
        {
            var userDto = new UserStatV3
            {
                HasMALToken = !string.IsNullOrEmpty(user.ScrobbleProviders[ScrobbleProvider.Mal].AuthenticationToken),
                HasAniListToken = !string.IsNullOrEmpty(user.ScrobbleProviders[ScrobbleProvider.AniList].AuthenticationToken),
                AgeRestriction = new AgeRestriction()
                {
                    AgeRating = user.AgeRestriction,
                    IncludeUnknowns = user.AgeRestrictionIncludeUnknowns
                },
                Locale = user.UserPreferences.Locale,
                Roles = [.. _userManager.GetRolesAsync(user).Result],
                LastLogin = user.LastActiveUtc,
                HasValidEmail = user.Email != null && _emailService.IsValidEmail(user.Email),
                IsEmailConfirmed = user.EmailConfirmed,
                ActiveTheme = user.UserPreferences.Theme.Name,
                CollectionsCreatedCount = user.Collections.Count,
                ReadingListsCreatedCount = user.ReadingLists.Count,
                LastReadTime = lastReadTimes.GetValueOrDefault(user.Id),
                DevicePlatforms = user.Devices.Select(d => d.Platform).ToList(),
                SeriesBookmarksCreatedCount = user.Bookmarks.Count,
                SmartFilterCreatedCount = user.SmartFilters.Count,
                IsSharingReviews = user.UserPreferences.SocialPreferences.ShareReviews,
                IsSharingProfile = user.UserPreferences.SocialPreferences.ShareProfile,
                IsSharingAnnotations = user.UserPreferences.SocialPreferences.ShareAnnotations,
                WantToReadSeriesCount = user.WantToRead.Count,
                IdentityProvider = user.IdentityProvider,
                KoboDevices = koboDevicesByUser.GetValueOrDefault(user.Id, []),
                CollectionSources = user.Collections
                    .GroupBy(c => c.Source)
                    .Select(g => new CollectionSourceStatV3
                    {
                        Source = g.Key,
                        Count = g.Count(),
                        MissingSeriesCount = g.Sum(c => CountMissingSeries(c.MissingSeriesFromSource))
                    })
                    .ToList(),
                ReadingListProviders = user.ReadingLists
                    .GroupBy(r => r.Provider)
                    .Select(g => new ReadingListProviderStatV3 { Provider = g.Key, Count = g.Count() })
                    .ToList()
            };

            if (userDto.KoboDevices.Count > 0)
            {
                userDto.KoboCreateOnDeckCollection = user.UserPreferences.KoboSyncPreferences.CreateOnDeckCollection;
                userDto.KoboForwardToStore = user.UserPreferences.KoboSyncPreferences.ForwardToKoboStore;
            }

            // Social Profile
            var activityData = await _context.AppUserReadingSession
                .Where(s => s.AppUserId == user.Id)
                .SelectMany(s => s.ActivityData)
                .Select(ad => new
                {
                    ad.PagesRead,
                    ad.WordsRead,
                    ad.StartTime,
                    ad.EndTime
                })
                .ToListAsync();

            userDto.TotalPagesRead = activityData.Sum(ad => ad.PagesRead);
            userDto.TotalWordsRead = activityData.Sum(ad => ad.WordsRead);
            userDto.TotalSecondsRead = activityData
                .Where(ad => ad.EndTime.HasValue)
                .Sum(ad => (long)(ad.EndTime!.Value - ad.StartTime).TotalSeconds);

            // Since social profiles require some sort of way to identify the user, let's use userId + installId. These can be disassociated, but should be stable enough
            userDto.UserId = $"{serverSettings.InstallId}_{user.Id}";

            if (allLibraries.Count > 0 && userLibraryAccess.TryGetValue(user.Id, out var accessibleLibraries))
            {
                userDto.PercentageOfLibrariesHasAccess = (1f * accessibleLibraries.Count) / allLibraries.Count;
            }
            else
            {
                userDto.PercentageOfLibrariesHasAccess = 0;
            }

            dto.Users.Add(userDto);
        }

        #endregion

        return dto;
    }

    private async Task OpenRandomFile(ServerInfoV3Dto dto)
    {
        // Skip this if we've sent enough
        var samplesTaken = (await _unitOfWork.SettingsRepository.GetSettingsDtoAsync()).StatsApiHits;
        if (samplesTaken > 2)
        {
            dto.TimeToOpeCbzMs = null;
            dto.TimeToOpenCbzPages = null;
            return;
        }

        var random = new Random();
        List<string> extensions = [".cbz", ".zip"];

        // Count the total number of files that match the criteria
        var count = await _context.MangaFile.AsNoTracking()
            .Where(r => r.Extension != null && extensions.Contains(r.Extension))
            .CountAsync();

        if (count == 0)
        {
            dto.TimeToOpeCbzMs = 0;
            dto.TimeToOpenCbzPages = 0;

            return;
        }

        // Generate a random skip value
        var skip = random.Next(count);

        // Fetch the random file
        var randomFile = await _context.MangaFile.AsNoTracking()
            .Where(r => r.Extension != null && extensions.Contains(r.Extension))
            .Skip(skip)
            .Take(1)
            .FirstAsync();

        var sw = Stopwatch.StartNew();

        await _cacheService.Ensure(randomFile.ChapterId);
        var time = sw.ElapsedMilliseconds;
        sw.Stop();

        dto.TimeToOpeCbzMs = time;
        dto.TimeToOpenCbzPages = randomFile.Pages;
    }

    private sealed record SeriesShapeCounts(int VolumesOnly, int IssuesOnly, int VolumesAndIssues);
}
