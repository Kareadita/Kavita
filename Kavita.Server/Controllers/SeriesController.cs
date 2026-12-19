using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using EasyCaching.Core;
using Hangfire;
using Kavita.API.Database;
using Kavita.API.Repositories;
using Kavita.API.Services;
using Kavita.API.Services.Plus;
using Kavita.Common;
using Kavita.Common.Extensions;
using Kavita.Common.Helpers;
using Kavita.Database.Extensions.Filters.v3;
using Kavita.Models.Constants;
using Kavita.Models.DTOs;
using Kavita.Models.DTOs.Dashboard;
using Kavita.Models.DTOs.Filtering.v2;
using Kavita.Models.DTOs.Filtering.v2.Requests;
using Kavita.Models.DTOs.Filtering.v2.SortFields;
using Kavita.Models.DTOs.Filtering.v3;
using Kavita.Models.DTOs.Metadata.Matching;
using Kavita.Models.DTOs.Recommendation;
using Kavita.Models.DTOs.KavitaPlus.ExternalMetadata;
using Kavita.Models.DTOs.KavitaPlus.Metadata;
using Kavita.Models.DTOs.SeriesDetail;
using Kavita.Models.Entities.Enums;
using Kavita.Models.Entities.Enums.KavitaPlus;
using Kavita.Models.Entities.MetadataMatching;
using Kavita.Models.Extensions;
using Kavita.Server.Attributes;
using Kavita.Server.Extensions;
using Kavita.Server.Helpers;
using Kavita.Services.Helpers;
using Kavita.Services.Helpers.SmartFilter;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using MetadataProvider = Kavita.Models.Entities.Enums.MetadataProvider;

namespace Kavita.Server.Controllers;

public class SeriesController(
    ILogger<SeriesController> logger,
    ITaskScheduler taskScheduler,
    IUnitOfWork unitOfWork,
    ISeriesService seriesService,
    IEasyCachingProviderFactory cachingProviderFactory,
    ILocalizationService localizationService,
    IExternalMetadataService externalMetadataService,
    IHostEnvironment environment,
    IImageFileService imageFileService)
    : BaseApiController
{
    private readonly IEasyCachingProvider _externalSeriesCacheProvider = cachingProviderFactory.GetCachingProvider(EasyCacheProfiles.KavitaPlusExternalSeries);
    private readonly IEasyCachingProvider _matchSeriesCacheProvider = cachingProviderFactory.GetCachingProvider(EasyCacheProfiles.KavitaPlusMatchSeries);
    private const string CacheKey = "externalSeriesData_";
    private const string MatchSeriesCacheKey = "matchSeries_";

    /// <summary>
    /// Gets series with the applied Filter
    /// </summary>
    /// <remarks>Deprecated since v1.0.0, use <c>POST api/filter/v3/series</c></remarks>
    /// <param name="userParams"></param>
    /// <param name="seriesFilterDto"></param>
    /// <returns></returns>
    [Obsolete("Use POST api/filter/v3/series")]
    [HttpPost("v2")]
    [SmartFilterErrors]
    public async Task<ActionResult<PagedList<SeriesDto>>> GetSeriesForLibraryV2([FromQuery] UserParams userParams, [FromBody] SeriesFilterV2Dto seriesFilterDto)
    {
        var userId = UserId;
        var ct = HttpContext.RequestAborted;
        var request = new FilterV3RequestDto { Filter = FilterV2ToV3Converter.Convert(seriesFilterDto) };
        var series = await unitOfWork.SeriesRepository.GetSeriesDtoForFilterAsync(userId, userParams, request, ct: ct);

        Response.AddPaginationHeader(series.CurrentPage, series.PageSize, series.TotalCount, series.TotalPages);

        return Ok(series);
    }

    /// <summary>
    /// Fetches a Series for a given Id
    /// </summary>
    /// <param name="seriesId">Series Id to fetch details for</param>
    /// <returns></returns>
    /// <exception cref="NoContent">Throws an exception if the series Id does exist</exception>
    [SeriesAccess]
    [HttpGet("{seriesId:int}")]
    public async Task<ActionResult<SeriesDto>> GetSeries(int seriesId)
    {
        var ct = HttpContext.RequestAborted;
        var series = await unitOfWork.SeriesRepository.GetSeriesDtoByIdAsync(seriesId, UserId, ct);
        if (series == null) return NotFound();
        return Ok(series);
    }

    /// <summary>
    /// Deletes a series from Kavita
    /// </summary>
    /// <param name="seriesId"></param>
    /// <returns>If the series was deleted or not</returns>
    [HttpDelete("{seriesId}")]
    [Authorize(Policy = PolicyGroups.AdminPolicy)]
    public async Task<ActionResult<bool>> DeleteSeries(int seriesId)
    {
        var username = Username!;
        var ct = HttpContext.RequestAborted;
        logger.LogInformation("Series {SeriesId} is being deleted by {UserName}", seriesId, username.Sanitize());

        return Ok(await seriesService.DeleteMultipleSeries([seriesId], ct));
    }

    /// <summary>
    /// Deletes multiple series from Kavita at once
    /// </summary>
    /// <param name="dto"></param>
    /// <returns></returns>
    [HttpPost("delete-multiple")]
    [Authorize(Policy = PolicyGroups.AdminPolicy)]
    public async Task<ActionResult> DeleteMultipleSeries(DeleteSeriesDto dto)
    {
        var username = Username!;
        var ct = HttpContext.RequestAborted;
        logger.LogInformation("Series {@SeriesId} is being deleted by {UserName}", dto.SeriesIds, username.Sanitize());

        if (await seriesService.DeleteMultipleSeries(dto.SeriesIds, ct)) return Ok(true);

        return BadRequest(await localizationService.TranslateAsync(UserId, "generic-series-delete"));
    }

    /// <summary>
    /// Returns All volumes for a series with progress information and Chapters
    /// </summary>
    /// <param name="seriesId"></param>
    /// <returns></returns>
    [SeriesAccess]
    [HttpGet("volumes")]
    public async Task<ActionResult<IEnumerable<VolumeDto>>> GetVolumes(int seriesId)
    {
        var ct = HttpContext.RequestAborted;
        return Ok(await unitOfWork.VolumeRepository.GetVolumesDtoAsync(seriesId, UserId, ct: ct));
    }

    /// <summary>
    /// Returns a single Volume with progress information and Chapters
    /// </summary>
    /// <param name="volumeId"></param>
    /// <returns></returns>
    [VolumeAccess]
    [HttpGet("volume")]
    public async Task<ActionResult<VolumeDto?>> GetVolume(int volumeId)
    {
        var ct = HttpContext.RequestAborted;
        var vol = await unitOfWork.VolumeRepository.GetVolumeDtoAsync(volumeId, UserId, ct);
        if (vol == null) return NotFound();
        return Ok(vol);
    }

    /// <summary>
    /// Returns a single Chapter with progress information
    /// </summary>
    /// <param name="chapterId"></param>
    /// <returns></returns>
    [ChapterAccess]
    [HttpGet("chapter")]
    public async Task<ActionResult<ChapterDto>> GetChapter(int chapterId)
    {
        var ct = HttpContext.RequestAborted;
        var chapter = await unitOfWork.ChapterRepository.GetChapterDtoAsync(chapterId, UserId, ct);
        if (chapter == null) return NotFound();

        return Ok(chapter);
    }

    /// <summary>
    /// Updates the Series
    /// </summary>
    /// <param name="updateSeries"></param>
    /// <returns>Updated Series</returns>
    [HttpPost("update")]
    [Authorize(Policy = PolicyGroups.AdminPolicy)]
    public async Task<ActionResult<SeriesDto>> UpdateSeries(UpdateSeriesDto updateSeries)
    {
        var ct = HttpContext.RequestAborted;
        var series = await unitOfWork.SeriesRepository.GetSeriesByIdAsync(updateSeries.Id,
            SeriesIncludes.Metadata | SeriesIncludes.Library | SeriesIncludes.CoverImageFile, ct);
        if (series == null)
            return BadRequest(await localizationService.TranslateAsync(UserId, "series-doesnt-exist"));

        var renamed = false;
        var newName = updateSeries.Name?.Trim();
        if (!string.IsNullOrEmpty(newName) && newName != series.Name)
        {
            var normalizedNewName = newName.ToNormalized();
            if (!await unitOfWork.SeriesRepository.IsSeriesNameUniqueInLibraryAsync(
                    series.LibraryId, series.Format, normalizedNewName, series.Id, ct))
            {
                return BadRequest(await localizationService.TranslateAsync(UserId, "series-name-exists"));
            }

            // The current name may anchor merged folders on disk. Changing it would orphan those files and the scanner
            // would split them into a new series, so reject the edit.
            if (await externalMetadataService.WouldNameChangeOrphanMergedFiles(series, newName, ct))
            {
                return BadRequest(await localizationService.TranslateAsync(UserId, "series-name-orphans-files"));
            }

            series.Name = newName;
            // A user rename is an override; drop any prior K+ name override so K+ respects it
            series.Metadata.KPlusOverrides.Remove(MetadataSettingField.Name);
            renamed = true;
        }

        series.NormalizedName = series.Name.ToNormalized();

        if (renamed && !updateSeries.SortNameLocked)
        {
            // An unlocked sort name is derived from Name - reseed it (mirrors the scanner logic)
            series.SortName = series.Library is {RemovePrefixForSortName: true}
                ? BookSortTitlePrefixHelper.GetSortTitle(series.Name, series.Metadata.Language)
                : series.Name;
            series.Metadata.KPlusOverrides.Remove(MetadataSettingField.SortName);
        }
        else if (!string.IsNullOrEmpty(updateSeries.SortName?.Trim()))
        {
            series.SortName = updateSeries.SortName.Trim();
            series.Metadata.KPlusOverrides.Remove(MetadataSettingField.SortName);
        }

        var newLocalizedName = updateSeries.LocalizedName?.Trim();
        var newNormalizedLocalizedName = newLocalizedName.ToNormalized();
        if (series.LocalizedName != newLocalizedName)
        {
            series.LocalizedName = newLocalizedName;
            series.Metadata.KPlusOverrides.Remove(MetadataSettingField.LocalizedName);
        }

        // Only run expensive check if the name has changed after normalisation
        if (series.NormalizedLocalizedName != newNormalizedLocalizedName)
        {
            // A localized name that collides (normalized) with another series' name in the library+format breaks the scanner
            if (!string.IsNullOrEmpty(newNormalizedLocalizedName) && !await unitOfWork.SeriesRepository.IsSeriesNameUniqueInLibraryAsync(
                    series.LibraryId, series.Format, newNormalizedLocalizedName, series.Id, ct))
            {
                return BadRequest(await localizationService.TranslateAsync(UserId, "series-localized-name-exists"));
            }

            // The current localized name may anchor merged folders on disk. Changing/clearing it would orphan those
            // files and the scanner would split them into a new series, so reject the edit.
            if (await externalMetadataService.WouldLocalizedNameChangeOrphanMergedFiles(series, newLocalizedName, ct))
            {
                return BadRequest(await localizationService.TranslateAsync(UserId, "series-localized-name-orphans-files"));
            }


            series.NormalizedLocalizedName = newNormalizedLocalizedName;
        }

        series.NameLocked = updateSeries.NameLocked;
        series.SortNameLocked = updateSeries.SortNameLocked;
        series.LocalizedNameLocked = updateSeries.LocalizedNameLocked;

        ExternalMetadataIdHelper.SetExternalMetadataIds(series, updateSeries);

        // This is when you hit Reset
        var resetCover = series.CoverImageLocked && !updateSeries.CoverImageLocked;

        unitOfWork.SeriesRepository.Update(series);

        if (!await unitOfWork.CommitAsync(ct))
        {
            return BadRequest(await localizationService.TranslateAsync(UserId, "generic-series-update"));
        }

        if (resetCover)
        {
            await imageFileService.ClearCoverAsync(series, ct: ct);
        }

        // Pulls a fresh Series, must be after commit
        await externalMetadataService.UpdateSeriesMetadataProviderOverride(series.Id, updateSeries.MetadataProviderOverride, ct);

        if (resetCover)
        {
            await taskScheduler.RefreshSeriesMetadata(series.LibraryId, series.Id);
        }

        return Ok(await unitOfWork.SeriesRepository.GetSeriesDtoByIdAsync(series.Id, UserId, ct));
    }

    /// <summary>
    /// Gets all recently added series
    /// </summary>
    /// <remarks>Deprecated since v1.0.0, use <c>POST api/filter/v3/series</c> with <c>context=Dashboard</c>, sorted by <c>series.createdDate</c></remarks>
    /// <param name="seriesFilterDto"></param>
    /// <param name="userParams"></param>
    /// <returns></returns>
    [Obsolete("Use POST api/filter/v3/series")]
    [HttpPost("recently-added-v2")]
    [SmartFilterErrors]
    public async Task<ActionResult<IEnumerable<SeriesDto>>> GetRecentlyAddedV2(SeriesFilterV2Dto seriesFilterDto, [FromQuery] UserParams userParams)
    {
        var userId = UserId;
        var ct = HttpContext.RequestAborted;
        var filter = FilterV2ToV3Converter.Convert(seriesFilterDto);
        filter.Sort = SeriesFieldKeys.Sort(SeriesSortField.CreatedDate, isAscending: false);

        var series = await unitOfWork.SeriesRepository.GetSeriesDtoForFilterAsync(userId, userParams,
            new FilterV3RequestDto { Filter = filter }, QueryContext.Dashboard, ct);

        Response.AddPaginationHeader(series.CurrentPage, series.PageSize, series.TotalCount, series.TotalPages);

        return Ok(series);
    }

    /// <summary>
    /// Returns series that were recently updated, like adding or removing a chapter
    /// </summary>
    /// <param name="userParams">Page size and offset</param>
    /// <returns></returns>
    [HttpPost("recently-updated-series")]
    public async Task<ActionResult<IList<GroupedSeriesDto>>> GetRecentlyAddedChapters([FromQuery] UserParams? userParams)
    {
        userParams ??= UserParams.Default;
        var ct = HttpContext.RequestAborted;
        return Ok(await unitOfWork.SeriesRepository.GetRecentlyUpdatedSeriesAsync(UserId, userParams, ct));
    }

    /// <summary>
    /// Returns all series for the library
    /// </summary>
    /// <remarks>Deprecated since v1.0.0, use <c>POST api/filter/v3/series</c></remarks>
    /// <param name="seriesFilterDto"></param>
    /// <param name="userParams"></param>
    /// <param name="userId">Optional user id to request the OnDeck for someone else. They must have profile sharing enabled when doing so</param>
    /// <param name="context"></param>
    /// <returns></returns>
    [Obsolete("Use POST api/filter/v3/series")]
    [HttpPost("all-v2")]
    [SmartFilterErrors]
    [ProfilePrivacy(allowMissingUserId: true)]
    public async Task<ActionResult<PagedList<SeriesDto>>> GetAllSeriesV2(SeriesFilterV2Dto seriesFilterDto, [FromQuery] UserParams userParams,
        [FromQuery] int? userId = null, [FromQuery] QueryContext context = QueryContext.None)
    {
        var ct = HttpContext.RequestAborted;
        var seriesForUser = userId ?? UserId;

        var request = await seriesService.ScopeToProfile(seriesForUser, UserId,
            new FilterV3RequestDto { Filter = FilterV2ToV3Converter.Convert(seriesFilterDto) }, ct);

        var series = await unitOfWork.SeriesRepository.GetSeriesDtoForFilterAsync(seriesForUser, userParams, request, context, ct);

        Response.AddPaginationHeader(series.CurrentPage, series.PageSize, series.TotalCount, series.TotalPages);

        return Ok(series);
    }


    /// <summary>
    /// Fetches series that are on deck aka have progress on them.
    /// </summary>
    /// <param name="userParams"></param>
    /// <param name="libraryId">Default of 0 meaning all libraries</param>
    /// <returns></returns>
    [HttpPost("on-deck")]
    public async Task<ActionResult<PagedList<SeriesDto>>> GetOnDeck([FromQuery] UserParams userParams, [FromQuery] int libraryId = 0)
    {
        var ct = HttpContext.RequestAborted;
        var pagedList = await unitOfWork.SeriesRepository.GetOnDeckAsync(UserId, libraryId, userParams, ct);

        Response.AddPaginationHeader(pagedList.CurrentPage, pagedList.PageSize, pagedList.TotalCount, pagedList.TotalPages);

        return Ok(pagedList);
    }


    /// <summary>
    /// Removes a series from displaying on deck until the next read event on that series
    /// </summary>
    /// <param name="seriesId"></param>
    /// <returns></returns>
    [HttpPost("remove-from-on-deck")]
    public async Task<ActionResult> RemoveFromOnDeck([FromQuery] int seriesId)
    {
        var ct = HttpContext.RequestAborted;
        await unitOfWork.SeriesRepository.RemoveFromOnDeckAsync(seriesId, UserId, ct);
        return Ok();
    }

    /// <summary>
    /// Get series a user is currently reading, requires the user to share their profile
    /// </summary>
    /// <param name="userParams"></param>
    /// <param name="userId"></param>
    /// <returns></returns>
    [ProfilePrivacy]
    [HttpGet("currently-reading")]
    public async Task<ActionResult<PagedList<SeriesDto>>> GetCurrentlyReadingForUser([FromQuery] UserParams userParams, [FromQuery] int userId)
    {
        var ct = HttpContext.RequestAborted;
        var pagedList = await seriesService.GetCurrentlyReading(userId, UserId, userParams, ct);

        Response.AddPaginationHeader(pagedList.CurrentPage, pagedList.PageSize, pagedList.TotalCount, pagedList.TotalPages);

        return Ok(pagedList);
    }


    /// <summary>
    /// Runs a Cover Image Generation task
    /// </summary>
    /// <param name="refreshSeriesDto"></param>
    /// <returns></returns>
    [HttpPost("refresh-metadata")]
    [Authorize(Policy = PolicyGroups.AdminPolicy)]
    public async Task<ActionResult> RefreshSeriesMetadata(RefreshSeriesDto refreshSeriesDto)
    {
        await taskScheduler.RefreshSeriesMetadata(refreshSeriesDto.LibraryId, refreshSeriesDto.SeriesId, refreshSeriesDto.ForceUpdate, refreshSeriesDto.ForceColorscape);
        return Ok();
    }

    /// <summary>
    /// Scan a series and force each file to be updated. This should be invoked via the User, hence why we force.
    /// </summary>
    /// <param name="refreshSeriesDto"></param>
    /// <returns></returns>
    [HttpPost("scan")]
    [Authorize(Policy = PolicyGroups.AdminPolicy)]
    public async Task<ActionResult> ScanSeries(RefreshSeriesDto refreshSeriesDto)
    {
        await taskScheduler.EnqueueScanSeries(refreshSeriesDto.LibraryId, refreshSeriesDto.SeriesId, true);
        return Ok();
    }

    /// <summary>
    /// Run a file analysis on the series.
    /// </summary>
    /// <param name="refreshSeriesDto"></param>
    /// <returns></returns>
    [HttpPost("analyze")]
    [Authorize(Policy = PolicyGroups.AdminPolicy)]
    public ActionResult AnalyzeSeries(RefreshSeriesDto refreshSeriesDto)
    {
        taskScheduler.AnalyzeFilesForSeries(refreshSeriesDto.LibraryId, refreshSeriesDto.SeriesId, refreshSeriesDto.ForceUpdate);
        return Ok();
    }

    /// <summary>
    /// Returns metadata for a given series
    /// </summary>
    /// <param name="seriesId"></param>
    /// <returns></returns>
    [SeriesAccess]
    [HttpGet("metadata")]
    public async Task<ActionResult<SeriesMetadataDto>> GetSeriesMetadata(int seriesId)
    {
        var ct = HttpContext.RequestAborted;
        return Ok(await unitOfWork.SeriesRepository.GetSeriesMetadataAsync(seriesId, ct));
    }

    /// <summary>
    /// Update series metadata
    /// </summary>
    /// <param name="updateSeriesMetadataDto"></param>
    /// <returns></returns>
    [HttpPost("metadata")]
    [Authorize(PolicyGroups.AdminPolicy)]
    public async Task<ActionResult> UpdateSeriesMetadata(UpdateSeriesMetadataDto updateSeriesMetadataDto)
    {
        var ct = HttpContext.RequestAborted;
        try
        {
            if (!await seriesService.UpdateSeriesMetadata(UserId, updateSeriesMetadataDto, ct))
            {
                return BadRequest(await localizationService.TranslateAsync(UserId, "update-metadata-fail"));
            }
        }
        catch (KavitaException ex)
        {
            return BadRequest(await localizationService.TranslateAsync(UserId, ex.Message, ex.Args));
        }

        return Ok(await localizationService.TranslateAsync(UserId, "series-updated"));

    }

    /// <summary>
    /// Returns all Series grouped by the passed Collection Id with Pagination.
    /// </summary>
    /// <param name="collectionId">Collection Id to pull series from</param>
    /// <param name="userParams">Pagination information</param>
    /// <returns></returns>
    [CollectionTagAccess]
    [HttpGet("series-by-collection")]
    public async Task<ActionResult<IEnumerable<SeriesDto>>> GetSeriesByCollectionTag(int collectionId, [FromQuery] UserParams userParams)
    {
        var ct = HttpContext.RequestAborted;
        var userId = UserId;
        var series =
            await unitOfWork.SeriesRepository.GetSeriesDtoForCollectionAsync(collectionId, userId, userParams, ct);

        Response.AddPaginationHeader(series.CurrentPage, series.PageSize, series.TotalCount, series.TotalPages);

        return Ok(series);
    }

    /// <summary>
    /// Fetches Series for a set of Ids. This will check User for permission access and filter out any Ids that don't exist or
    /// the user does not have access to.
    /// </summary>
    /// <returns></returns>
    [HttpPost("series-by-ids")]
    public async Task<ActionResult<IEnumerable<SeriesDto>>> GetAllSeriesById(SeriesByIdsDto dto)
    {
        var ct = HttpContext.RequestAborted;
        if (dto.SeriesIds == null) return BadRequest(await localizationService.TranslateAsync(UserId, "invalid-payload"));
        return Ok(await unitOfWork.SeriesRepository.GetSeriesDtoForIdsAsync(dto.SeriesIds, UserId, ct));
    }

    /// <summary>
    /// Get the age rating for the <see cref="AgeRating"/> enum value
    /// </summary>
    /// <param name="ageRating"></param>
    /// <returns></returns>
    [HttpGet("age-rating")]
    [ResponseCache(CacheProfileName = ResponseCacheProfiles.Month, VaryByQueryKeys = ["ageRating"])]
    public async Task<ActionResult<string>> GetAgeRating(int ageRating)
    {
        var ct = HttpContext.RequestAborted;
        var val = (AgeRating) ageRating;
        // NOTE: Why not rename NotApplicable to NoRestriction and avoid this extra if?
        if (val == AgeRating.NotApplicable)
            return await localizationService.TranslateAsync(UserId, "age-restriction-not-applicable");

        return Ok(val.ToDescription());
    }

    /// <summary>
    /// Get a special DTO for Series Detail page.
    /// </summary>
    /// <param name="seriesId"></param>
    /// <returns></returns>
    /// <remarks>Do not rely on this API externally. May change without hesitation. </remarks>
    [SeriesAccess]
    [HttpGet("series-detail")]
    public async Task<ActionResult<SeriesDetailDto>> GetSeriesDetailBreakdown(int seriesId)
    {
        var ct = HttpContext.RequestAborted;
        try
        {
            return await seriesService.GetSeriesDetail(seriesId, UserId, ct);
        }
        catch (KavitaException ex)
        {
            return BadRequest(await localizationService.TranslateAsync(UserId, ex.Message));
        }
    }



    /// <summary>
    /// Fetches the related series for a given series
    /// </summary>
    /// <param name="seriesId"></param>
    /// <param name="relation">Type of Relationship to pull back</param>
    /// <returns></returns>
    [SeriesAccess]
    [HttpGet("related")]
    public async Task<ActionResult<IEnumerable<SeriesDto>>> GetRelatedSeries(int seriesId, RelationKind relation)
    {
        var ct = HttpContext.RequestAborted;
        return Ok(await unitOfWork.SeriesRepository.GetSeriesForRelationKindAsync(UserId, seriesId, relation, ct));
    }

    /// <summary>
    /// Returns all related series against the passed series Id
    /// </summary>
    /// <param name="seriesId"></param>
    /// <returns></returns>
    [SeriesAccess]
    [HttpGet("all-related")]
    public async Task<ActionResult<RelatedSeriesDto>> GetAllRelatedSeries(int seriesId)
    {
        var ct = HttpContext.RequestAborted;
        return Ok(await seriesService.GetRelatedSeries(UserId, seriesId, ct));
    }


    /// <summary>
    /// Update the relations attached to the Series. Does not generate associated Sequel/Prequel pairs on target series.
    /// </summary>
    /// <param name="dto"></param>
    /// <returns></returns>
    [HttpPost("update-related")]
    [Authorize(Policy = PolicyGroups.AdminPolicy)]
    public async Task<ActionResult> UpdateRelatedSeries(UpdateRelatedSeriesDto dto)
    {
        var ct = HttpContext.RequestAborted;
        if (await seriesService.UpdateRelatedSeries(dto, ct))
        {
            return Ok();
        }

        return BadRequest(await localizationService.TranslateAsync(UserId, "generic-relationship"));
    }

    /// <summary>
    /// Returns external series metadata around a Given External Series
    /// </summary>
    /// <param name="seriesId"></param>
    /// <param name="aniListId"></param>
    /// <param name="malId"></param>
    /// <param name="mangaBakaId"></param>
    /// <param name="hardcoverId"></param>
    /// /// <param name="recommendedSeriesId"></param>
    /// <returns></returns>
    [KPlus]
    [SeriesAccess]
    [HttpGet("external-series-detail")]
    public async Task<ActionResult<ExternalSeriesDetailDto>> GetExternalSeriesInfo(int seriesId, int? aniListId, long? malId, int? mangaBakaId, int? hardcoverId, int? recommendedSeriesId)
    {
        var ct = HttpContext.RequestAborted;
        if (recommendedSeriesId is > 0 && !await unitOfWork.UserRepository.HasAccessToSeries(UserId, recommendedSeriesId.Value, ct))
            return NotFound();

        var cacheKey = $"{CacheKey}-{aniListId ?? 0}-{malId ?? 0}-{mangaBakaId ?? 0}-{recommendedSeriesId ?? 0}-{hardcoverId ?? 0}";

        ExternalSeriesDetailDto? ret;
        var results = await _externalSeriesCacheProvider.GetAsync<ExternalSeriesDetailDto>(cacheKey, ct);
        if (results.HasValue)
        {
            ret = results.Value;
        }
        else
        {
            var request = new MetadataRequest
            {
                AniListId = aniListId,
                MalId = malId,
                MangabakaId = mangaBakaId,
                HardcoverId = hardcoverId,
                IsStandAlone = hardcoverId != null, // Hardcover recommendations are always books
            };

            try
            {
                ret = await externalMetadataService.GetExternalSeriesDetail(seriesId, request, recommendedSeriesId, ct);
                await _externalSeriesCacheProvider.SetAsync(cacheKey, ret, TimeSpan.FromMinutes(15), ct);
            }
            catch (Exception)
            {
                return BadRequest(await localizationService.TranslateAsync("generic-error"));
            }
        }

        if (ret == null) return BadRequest(await localizationService.TranslateAsync("generic-error"));

        var user = await unitOfWork.UserRepository.GetUserByIdAsync(UserId, ct: ct);
        var restriction = new Models.Entities.AgeRestriction
        {
            AgeRating = user?.AgeRestriction ?? AgeRating.NotApplicable,
            IncludeUnknowns = user?.AgeRestrictionIncludeUnknowns ?? true
        };
        var settings = await unitOfWork.SettingsRepository.GetMetadataSettingDto(ct);
        var effectiveRating = RecommendationHelper.ComputeExternalAgeRating(ret.AgeRating,
            ret.Genres ?? [], (ret.Tags ?? []).Select(t => t.Name), settings);

        if (!RecommendationHelper.IsWithinAgeRestriction(effectiveRating, restriction))
        {
            throw new KavitaNotFoundException(await localizationService.TranslateAsync("series-restricted-age-restriction"));
        }

        return Ok(ret);
    }

    /// <summary>
    /// Based on the delta times between when chapters are added, for series that are not Completed/Cancelled/Hiatus, forecast the next
    /// date when it will be available.
    /// </summary>
    /// <param name="seriesId"></param>
    /// <returns></returns>
    [SeriesAccess]
    [HttpGet("next-expected")]
    public async Task<ActionResult<NextExpectedChapterDto>> GetNextExpectedChapter(int seriesId)
    {
        var userId = UserId;
        var ct = HttpContext.RequestAborted;

        return Ok(await seriesService.GetEstimatedChapterCreationDate(seriesId, userId, ct));
    }

    /// <summary>
    /// Sends a request to Kavita+ API for all potential matches, sorted by relevance
    /// </summary>
    /// <param name="dto"></param>
    /// <returns></returns>
    [KPlus]
    [HttpPost("match")]
    [Authorize(Policy = PolicyGroups.AdminPolicy)]
    public async Task<ActionResult<MatchSeriesResultDto>> MatchSeries(MatchSeriesDto dto)
    {
        var ct = HttpContext.RequestAborted;

        var seriesProvider = await unitOfWork.SeriesRepository.GetEffectiveMetadataProviderAsync(dto.SeriesId, ct);
        if (seriesProvider == null) return NotFound();

        var cacheKey = $"{MatchSeriesCacheKey}-{dto.SeriesId}-{dto.Provider ?? seriesProvider}-{dto.Query}-{dto.IsStandAlone}";
        var results = await _matchSeriesCacheProvider.GetAsync<MatchSeriesResultDto>(cacheKey, ct);
        if (results.HasValue && !environment.IsDevelopment())
        {
            return Ok(results.Value);
        }

        var ret = await externalMetadataService.MatchSeries(dto, ct);
        if (ret == null) return NotFound();

        await _matchSeriesCacheProvider.SetAsync(cacheKey, ret, TimeSpan.FromMinutes(1), ct);

        return Ok(ret);
    }

    /// <summary>
    /// This will perform the fix match
    /// </summary>
    /// <param name="seriesId"></param>
    /// <param name="provider">The provider the match came from.</param>
    /// <param name="ids"></param>
    /// <returns></returns>
    [KPlus]
    [HttpPost("update-match")]
    [Authorize(Policy = PolicyGroups.AdminPolicy)]
    public ActionResult UpdateSeriesMatch([FromQuery] int seriesId, [FromQuery] MetadataProvider? provider, [FromBody] ExternalMetadataIdsDto ids)
    {
        BackgroundJob.Enqueue(() => externalMetadataService.FixSeriesMatch(seriesId, ids, provider, CancellationToken.None));

        return Ok();
    }

    /// <summary>
    /// When true, will not perform a match and will prevent Kavita from attempting to match/scrobble against this series
    /// </summary>
    /// <param name="seriesId"></param>
    /// <param name="dontMatch"></param>
    /// <returns></returns>
    [KPlus]
    [HttpPost("dont-match")]
    [Authorize(Policy = PolicyGroups.AdminPolicy)]
    public async Task<ActionResult> UpdateDontMatch([FromQuery] int seriesId, [FromQuery] bool dontMatch)
    {
        var ct = HttpContext.RequestAborted;
        await externalMetadataService.UpdateSeriesDontMatch(seriesId, dontMatch, ct);
        return Ok();
    }

    /// <summary>
    /// Returns extra information around an existing match (and series) to display on the Match Screen.
    /// </summary>
    /// <param name="seriesId"></param>
    /// <returns></returns>
    [KPlus]
    [HttpGet("match-info")]
    [Authorize(Policy = PolicyGroups.AdminPolicy)]
    public async Task<ActionResult<MatchSeriesInfoDto>> GetExistingMatchInfo(int seriesId)
    {
        var ct = HttpContext.RequestAborted;
        var series = await unitOfWork.SeriesRepository.GetSeriesByIdAsync(seriesId, SeriesIncludes.ExternalMetadata | SeriesIncludes.Library, ct);
        if (series == null) return NotFound();

        var plusFormat = series.Library.Type.ConvertToPlusMediaFormat(series.Format);
        var libraryType = series.Library.Type;
        var externalMetadata = series.ExternalSeriesMetadata;

        return Ok(new MatchSeriesInfoDto
        {
            HasMatch = externalMetadata is {Id: > 0} &&
                       (series.MangaBakaId > 0 || series.HardcoverId > 0 || series.CbrId > 0 || series.AniListId > 0),
            // MangaBaka will always set AniList if set
            IsLegacy = series is {AniListId: > 0, MangaBakaId: 0},
            CbrId = series.CbrId,
            HardcoverId = series.HardcoverId,
            MangaBakaId = series.MangaBakaId,
            MangaBakaEditionId = series.MangaBakaEditionId,
            AniListId = series.AniListId,
            LibraryType = libraryType,
            PlusMediaFormat = plusFormat,
            MetadataProvider = series.GetEffectiveMetadataProvider(),
            SeriesFormat = series.Format,
            IsStandalone = series.IsStandAlone,
        });
    }

    /// <summary>
    /// Returns all Series that a user has access to
    /// </summary>
    /// <returns></returns>
    [HttpGet("series-with-annotations")]
    public async Task<ActionResult<IList<SeriesDto>>> GetSeriesWithAnnotations()
    {
        var ct = HttpContext.RequestAborted;
        return Ok(await unitOfWork.AnnotationRepository.GetSeriesWithAnnotations(UserId, ct));
    }

    /// <summary>
    /// Reset all external ids for the given series (Hardcover, Mangabaka, etc.)
    /// </summary>
    /// <param name="seriesId"></param>
    /// <returns></returns>
    [Authorize(PolicyGroups.AdminPolicy)]
    [HttpPost("clear-external-ids")]
    public async Task<ActionResult> ClearExternalIds([FromQuery] int seriesId)
    {
        var ct = HttpContext.RequestAborted;

        var series = await unitOfWork.SeriesRepository.GetSeriesByIdAsync(seriesId, SeriesIncludes.Metadata | SeriesIncludes.Chapters ,ct);
        if (series is null) return NotFound();

        series.ResetExternalMetadataIds();
        series.MangaBakaEditionId = string.Empty;
        foreach (var chapter in series.Volumes.SelectMany(v => v.Chapters))
        {
            chapter.ResetExternalMetadataIds();
        }

        await unitOfWork.CommitAsync(ct);

        await _matchSeriesCacheProvider.RemoveByPrefixAsync($"{MatchSeriesCacheKey}-{seriesId}-", ct);

        return Ok();
    }


}
