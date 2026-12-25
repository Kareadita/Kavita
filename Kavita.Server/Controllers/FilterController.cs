using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Kavita.API.Database;
using Kavita.API.Repositories;
using Kavita.API.Services;
using Kavita.API.Services.SignalR;
using Kavita.Common;
using Kavita.Common.Helpers;
using Kavita.Database.Extensions.Filters.v3;
using Kavita.Models;
using Kavita.Models.Constants;
using Kavita.Models.DTOs;
using Kavita.Models.DTOs.Dashboard;
using Kavita.Models.DTOs.Filtering.v2;
using Kavita.Models.DTOs.Filtering.v2.Requests;
using Kavita.Models.DTOs.Filtering.v3;
using Kavita.Models.DTOs.JumpBar;
using Kavita.Models.DTOs.Metadata.Browse;
using Kavita.Models.DTOs.Reader;
using Kavita.Models.DTOs.ReadingLists;
using Kavita.Models.DTOs.SignalR;
using Kavita.Models.Entities.User;
using Kavita.Server.Attributes;
using Kavita.Server.Extensions;
using Kavita.Services.Helpers.SmartFilter;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging;

namespace Kavita.Server.Controllers;

public class FilterController(
    IUnitOfWork unitOfWork,
    ILocalizationService localizationService,
    IStreamService streamService,
    ISmartFilterService smartFilterService,
    IFilterService filterService,
    ISeriesService seriesService,
    ILogger<FilterController> logger,
    IEventHub eventHub)
    : BaseApiController
{
    /// <summary>
    /// Creates or Updates the Series filter
    /// </summary>
    /// <remarks>Deprecated since v1.0.0, use <c>POST api/filter/v3</c></remarks>
    /// <param name="dto"></param>
    /// <returns></returns>
    [Obsolete("Use POST api/filter/v3")]
    [HttpPost("update/series")]
    [SmartFilterErrors]
    [DisallowRole(PolicyConstants.ReadOnlyRole)]
    public async Task<ActionResult> CreateOrUpdateSeriesSmartFilter(SeriesFilterV2Dto dto)
    {
        await smartFilterService.SaveFilter(UserId, dto, HttpContext.RequestAborted);

        return Ok();
    }

    /// <summary>
    /// Creates or Updates the Reading List filter
    /// </summary>
    /// <remarks>Deprecated since v1.0.0, use <c>POST api/filter/v3</c></remarks>
    /// <param name="dto"></param>
    /// <returns></returns>
    [Obsolete("Use POST api/filter/v3")]
    [HttpPost("update/reading-list")]
    [SmartFilterErrors]
    [DisallowRole(PolicyConstants.ReadOnlyRole)]
    public async Task<ActionResult> CreateOrUpdateReadingListSmartFilter(ReadingListFilterDto dto)
    {
        await smartFilterService.SaveFilter(UserId, dto, HttpContext.RequestAborted);

        return Ok();
    }

    /// <summary>
    /// Creates or Updates the Person filter
    /// </summary>
    /// <remarks>Deprecated since v1.0.0, use <c>POST api/filter/v3</c></remarks>
    /// <param name="dto"></param>
    /// <returns></returns>
    [Obsolete("Use POST api/filter/v3")]
    [HttpPost("update/person")]
    [SmartFilterErrors]
    [DisallowRole(PolicyConstants.ReadOnlyRole)]
    public async Task<ActionResult> CreateOrUpdatePersonSmartFilter(PersonFilterDto dto)
    {
        await smartFilterService.SaveFilter(UserId, dto, HttpContext.RequestAborted);

        return Ok();
    }

    /// <summary>
    /// Creates or Updates the Annotation filter
    /// </summary>
    /// <remarks>Deprecated since v1.0.0, use <c>POST api/filter/v3</c></remarks>
    /// <param name="dto"></param>
    /// <returns></returns>
    [Obsolete("Use POST api/filter/v3")]
    [HttpPost("update/annotation")]
    [SmartFilterErrors]
    [DisallowRole(PolicyConstants.ReadOnlyRole)]
    public async Task<ActionResult> CreateOrUpdateAnnotationSmartFilter(AnnotationFilterDto dto)
    {
        await smartFilterService.SaveFilter(UserId, dto, HttpContext.RequestAborted);

        return Ok();
    }

    /// <summary>
    /// All Smart Filters for the authenticated user. Leaves out filters v2 cannot hold, such as ones with nested groups
    /// </summary>
    /// <remarks>Deprecated since v1.0.0, use <c>GET api/filter/v3</c></remarks>
    /// <returns></returns>
    [Obsolete("Use GET api/filter/v3")]
    [HttpGet]
    public async Task<ActionResult<IEnumerable<SmartFilterDto>>> GetFilters()
    {
        return Ok(await smartFilterService.GetFilters(UserId, HttpContext.RequestAborted));
    }

    /// <summary>
    /// All Smart Filters for the authenticated user
    /// </summary>
    /// <returns></returns>
    [HttpGet("v3")]
    public async Task<ActionResult<IEnumerable<SmartFilterV3Dto>>> GetFiltersV3()
    {
        return Ok(await smartFilterService.GetFiltersV3(UserId, HttpContext.RequestAborted));
    }

    /// <summary>
    /// Every filter field, comparison and sort, labelled in the user's locale
    /// </summary>
    /// <remarks>Changes only with the server version and the user's locale, so clients can cache it by those two</remarks>
    [HttpGet("v3/fields")]
    public async Task<ActionResult<FieldCatalogueDto>> GetFieldCatalogue()
    {
        var isAdmin = User.IsInRole(PolicyConstants.AdminRole);
        return Ok(await filterService.GetCatalogue(UserId, isAdmin, HttpContext.RequestAborted));
    }

    /// <summary>
    /// A page of the values a searched field can take, such as writers whose name contains "tom", or the labels for
    /// the ids a saved rule holds. Only values the field can match on series the user can see are returned
    /// </summary>
    /// <remarks>The total is in the <c>Pagination</c> header</remarks>
    [HttpPost("v3/options")]
    [SmartFilterErrors]
    public async Task<ActionResult<PagedList<FilterOptionDto>>> GetFieldOptions(FilterOptionsRequestDto request)
    {
        var options = await filterService.GetOptions(UserId, request, HttpContext.RequestAborted);
        Response.AddPaginationHeader(options);

        return Ok(options);
    }

    /// <summary>
    /// Creates a Smart Filter, or updates the one with the same name
    /// </summary>
    /// <param name="dto"></param>
    /// <returns>The filter as saved, with its id</returns>
    [HttpPost("v3")]
    [DisallowRole(PolicyConstants.ReadOnlyRole)]
    [SmartFilterErrors]
    public async Task<ActionResult<SmartFilterV3Dto>> SaveFilterV3(FilterV3Dto dto)
    {
        return Ok(await smartFilterService.SaveFilter(UserId, dto, HttpContext.RequestAborted));
    }

    /// <summary>
    /// Delete the smart filter for the authenticated user
    /// </summary>
    /// <remarks>User must not be in <see cref="PolicyConstants.ReadOnlyRole"/></remarks>
    /// <param name="filterId"></param>
    /// <returns></returns>
    [HttpDelete]
    [DisallowRole(PolicyConstants.ReadOnlyRole)]
    public async Task<ActionResult> DeleteFilter(int filterId)
    {
        var ct = HttpContext.RequestAborted;
        var filter = await unitOfWork.AppUserSmartFilterRepository.GetById(filterId, ct);
        if (filter == null) return Ok();

        if (filter.AppUserId != UserId)
        {
            return NotFound();
        }

        // This needs to delete any dashboard filters that have it too
        var streams = await unitOfWork.UserRepository.GetDashboardStreamWithFilter(filter.Id, ct);
        unitOfWork.UserRepository.Delete(streams);

        var streams2 = await unitOfWork.UserRepository.GetSideNavStreamWithFilter(filter.Id, ct);
        unitOfWork.UserRepository.Delete(streams2);

        unitOfWork.AppUserSmartFilterRepository.Delete(filter);
        await unitOfWork.CommitAsync(ct);

        await eventHub.SendMessageToAsync(MessageFactory.SideNavUpdate, MessageFactory.SideNavUpdateEvent(UserId),
            UserId, ct);

        return Ok();
    }

    /// <summary>
    /// How many results a v3 filter gives the authenticated user, for any entity. Equals the total in the <c>Pagination</c>
    /// header of the matching results route
    /// </summary>
    /// <param name="request"></param>
    /// <param name="context">Leaves out libraries hidden from this part of the UI. Only Series and Chapter filters use it</param>
    /// <returns></returns>
    [HttpPost("v3/count")]
    [SmartFilterErrors]
    public async Task<ActionResult<int>> GetCountV3(FilterV3RequestDto request, [FromQuery] QueryContext context = QueryContext.None)
    {
        return Ok(await filterService.GetCount(UserId, request, context, HttpContext.RequestAborted));
    }

    /// <summary>
    /// Where the letters, dates or numbers a v3 filter sorts by start in its results, with how many results each has
    /// </summary>
    /// <remarks>Names give letters, with "#" for anything else. Dates give years, or months ("2024-04") when there are few years.
    /// Numbers give the start of each step. "?" is for results without a value. Empty for Annotation filters, for a random or reading list
    /// order, and for Person and ReadingList filters that aren't sorted by name</remarks>
    /// <param name="request">The same body as the matching results route</param>
    /// <param name="context">Leaves out libraries hidden from this part of the UI. Only Series and Chapter filters use it</param>
    /// <returns></returns>
    [HttpPost("v3/jump-keys")]
    [SmartFilterErrors]
    public async Task<ActionResult<List<JumpKeyDto>>> GetJumpKeysV3(FilterV3RequestDto request, [FromQuery] QueryContext context = QueryContext.None)
    {
        return Ok(await filterService.GetJumpKeys(UserId, request, context, HttpContext.RequestAborted));
    }

    /// <summary>
    /// Series matching a v3 filter
    /// </summary>
    /// <param name="request"></param>
    /// <param name="userParams"></param>
    /// <param name="userId">Optional user id to run the filter as someone else. They must have profile sharing enabled</param>
    /// <param name="context">Leaves out libraries hidden from this part of the UI</param>
    /// <returns></returns>
    [HttpPost("v3/series")]
    [ProfilePrivacy(allowMissingUserId: true)]
    [SmartFilterErrors]
    public async Task<ActionResult<PagedList<SeriesDto>>> GetSeriesV3(FilterV3RequestDto request, [FromQuery] UserParams userParams,
        [FromQuery] int? userId = null, [FromQuery] QueryContext context = QueryContext.None)
    {
        var ct = HttpContext.RequestAborted;
        var seriesForUser = userId ?? UserId;

        var series = await unitOfWork.SeriesRepository.GetSeriesDtoForFilterAsync(seriesForUser, userParams,
            await seriesService.ScopeToProfile(seriesForUser, UserId, request, ct), context, ct);

        Response.AddPaginationHeader(series.CurrentPage, series.PageSize, series.TotalCount, series.TotalPages);

        return Ok(series);
    }

    /// <summary>
    /// Chapters matching a v3 filter whose entity is Chapter
    /// </summary>
    /// <param name="request"></param>
    /// <param name="userParams"></param>
    /// <param name="context">Leaves out libraries hidden from this part of the UI</param>
    /// <returns></returns>
    [HttpPost("v3/chapters")]
    [SmartFilterErrors]
    public async Task<ActionResult<PagedList<StandaloneChapterDto>>> GetChaptersV3(FilterV3RequestDto request, [FromQuery] UserParams userParams,
        [FromQuery] QueryContext context = QueryContext.None)
    {
        var chapters = await unitOfWork.ChapterRepository.GetChapterDtoForFilterAsync(UserId, userParams, request, context, HttpContext.RequestAborted);

        Response.AddPaginationHeader(chapters.CurrentPage, chapters.PageSize, chapters.TotalCount, chapters.TotalPages);

        return Ok(chapters);
    }

    /// <summary>
    /// Where the results of a Chapter filter have two or more neighbours of the same volume, for a client that shows them as one card
    /// </summary>
    /// <remarks>Loose chapters and specials are never grouped</remarks>
    /// <param name="request">The same body as <c>v3/chapters</c>, with the same seed when the sort is random</param>
    /// <param name="context">Leaves out libraries hidden from this part of the UI</param>
    /// <returns></returns>
    [HttpPost("v3/chapters/volume-groups")]
    [SmartFilterErrors]
    public async Task<ActionResult<List<VolumeGroupDto>>> GetChapterVolumeGroupsV3(FilterV3RequestDto request, [FromQuery] QueryContext context = QueryContext.None)
    {
        return Ok(await unitOfWork.ChapterRepository.GetFilterVolumeGroupsAsync(UserId, request, context, HttpContext.RequestAborted));
    }

    /// <summary>
    /// Reading lists matching a v3 filter whose entity is Reading List: the user's own and promoted lists, within their age rating
    /// </summary>
    /// <param name="request"></param>
    /// <param name="userParams"></param>
    /// <returns></returns>
    [HttpPost("v3/reading-lists")]
    [SmartFilterErrors]
    public async Task<ActionResult<PagedList<ReadingListDto>>> GetReadingListsV3(FilterV3RequestDto request, [FromQuery] UserParams userParams)
    {
        var lists = await unitOfWork.ReadingListRepository.GetBrowseReadingListDtos(UserId, request, userParams, HttpContext.RequestAborted);

        Response.AddPaginationHeader(lists.CurrentPage, lists.PageSize, lists.TotalCount, lists.TotalPages);

        return Ok(lists);
    }

    /// <summary>
    /// People matching a v3 filter whose entity is Person: those credited on a series the user can see within their age rating.
    /// Rules, sorts and counts use only those credits
    /// </summary>
    /// <param name="request"></param>
    /// <param name="userParams"></param>
    /// <returns></returns>
    [HttpPost("v3/people")]
    [SmartFilterErrors]
    public async Task<ActionResult<PagedList<BrowsePersonDto>>> GetPeopleV3(FilterV3RequestDto request, [FromQuery] UserParams userParams)
    {
        var people = await unitOfWork.PersonRepository.GetBrowsePersonDtos(UserId, request, userParams, HttpContext.RequestAborted);

        Response.AddPaginationHeader(people.CurrentPage, people.PageSize, people.TotalCount, people.TotalPages);

        return Ok(people);
    }

    /// <summary>
    /// Annotations matching a v3 filter whose entity is Annotation: the user's own and those shared with them, in their libraries
    /// and within their age rating. Highlight slot rules match only the user's own annotations
    /// </summary>
    /// <param name="request"></param>
    /// <param name="userParams"></param>
    /// <returns></returns>
    [HttpPost("v3/annotations")]
    [SmartFilterErrors]
    public async Task<ActionResult<PagedList<AnnotationDto>>> GetAnnotationsV3(FilterV3RequestDto request, [FromQuery] UserParams userParams)
    {
        var annotations = await unitOfWork.AnnotationRepository.GetAnnotationDtos(UserId, request, userParams, HttpContext.RequestAborted);

        Response.AddPaginationHeader(annotations.CurrentPage, annotations.PageSize, annotations.TotalCount, annotations.TotalPages);

        return Ok(annotations);
    }

    /// <summary>
    /// Encodes a v3 filter into the string used in URLs and saved filters
    /// </summary>
    /// <param name="dto"></param>
    /// <returns></returns>
    [HttpPost("v3/encode")]
    [SmartFilterErrors]
    public ActionResult<string> EncodeFilterV3(FilterV3Dto dto)
    {
        FilterV3Validator.Validate(dto);

        return Ok(SmartFilterV3Encoder.Encode(dto));
    }

    /// <summary>
    /// Decodes a filter string. Accepts v2 strings and returns them as v3
    /// </summary>
    /// <param name="dto"></param>
    /// <returns></returns>
    [HttpPost("v3/decode")]
    [SmartFilterErrors]
    public ActionResult<FilterV3Dto> DecodeFilterV3(DecodeFilterDto dto)
    {
        return Ok(SmartFilterV3Encoder.Decode(dto.EncodedFilter));
    }

    /// <summary>
    /// Encode a Series filter
    /// </summary>
    /// <remarks>Deprecated since v1.0.0, use <c>POST api/filter/v3/encode</c></remarks>
    /// <param name="dto">This must be entityType Series</param>
    /// <returns></returns>
    [Obsolete("Use POST api/filter/v3/encode")]
    [HttpPost("encode/series")]
    public ActionResult<string> EncodeSeriesFilter(SeriesFilterV2Dto dto)
    {
        return Ok(SmartFilterHelper.Encode(dto));
    }

    /// <summary>
    /// Encode a Reading List filter
    /// </summary>
    /// <remarks>Deprecated since v1.0.0, use <c>POST api/filter/v3/encode</c></remarks>
    /// <param name="dto">This must be entityType ReadingList</param>
    /// <returns></returns>
    [Obsolete("Use POST api/filter/v3/encode")]
    [HttpPost("encode/reading-list")]
    public ActionResult<string> EncodeRlFilter(ReadingListFilterDto dto)
    {
        return Ok(SmartFilterHelper.Encode(dto));
    }

    /// <summary>
    /// Encode a Person Filter
    /// </summary>
    /// <remarks>Deprecated since v1.0.0, use <c>POST api/filter/v3/encode</c></remarks>
    /// <param name="dto">This must be entityType Person</param>
    /// <returns></returns>
    [Obsolete("Use POST api/filter/v3/encode")]
    [HttpPost("encode/person")]
    public ActionResult<string> EncodePersonFilter(PersonFilterDto dto)
    {
        return Ok(SmartFilterHelper.Encode(dto));
    }

    /// <summary>
    /// Encode an Annotation Filter
    /// </summary>
    /// <remarks>Deprecated since v1.0.0, use <c>POST api/filter/v3/encode</c></remarks>
    /// <param name="dto">This must be entityType Annotation</param>
    /// <returns></returns>
    [Obsolete("Use POST api/filter/v3/encode")]
    [HttpPost("encode/annotation")]
    public ActionResult<string> EncodeAnnotationFilter(AnnotationFilterDto dto)
    {
        return Ok(SmartFilterHelper.Encode(dto));
    }

    /// <summary>
    /// Decodes the Filter
    /// </summary>
    /// <remarks>Deprecated since v1.0.0, use <c>POST api/filter/v3/decode</c>.
    /// Decoded filter will always have the same shape of <see cref="IFilterDto{TStatement,TSortOption}"/>.
    /// The concrete class is driven by <c>EntityType</c>.
    /// Classes: <see cref="SeriesFilterV2Dto"/>, <see cref="PersonFilterDto"/>, <see cref="AnnotationFilterDto"/>, <see cref="ReadingListFilterDto"/>
    /// </remarks>
    /// <param name="dto"></param>
    /// <returns></returns>
    [Obsolete("Use POST api/filter/v3/decode")]
    [HttpPost("decode")]
    public ActionResult<IFilterDto> DecodeFilter(DecodeFilterDto dto)
    {
        return Ok(SmartFilterHelper.Decode(dto.EncodedFilter));
    }

    /// <summary>
    /// Rename a Smart Filter given the filterId and new name
    /// </summary>
    /// <param name="filterId"></param>
    /// <param name="name"></param>
    /// <returns></returns>
    [HttpPost("rename")]
    [DisallowRole(PolicyConstants.ReadOnlyRole)]
    public async Task<ActionResult> RenameFilter([FromQuery] int filterId, [FromQuery] [Required] string name)
    {
        var ct = HttpContext.RequestAborted;
        try
        {
            var user = await unitOfWork.UserRepository.GetUserByIdAsync(UserId, AppUserIncludes.SmartFilters, ct);
            if (user == null) return Unauthorized();

            name = name.Trim();

            if (string.IsNullOrWhiteSpace(name))
            {
                return BadRequest(await localizationService.TranslateAsync(user.Id, "smart-filter-name-required"));
            }

            if (Defaults.DefaultStreams.Any(s => s.Name.Equals(name, StringComparison.InvariantCultureIgnoreCase)))
            {
                return BadRequest(await localizationService.TranslateAsync(user.Id, "smart-filter-system-name"));
            }

            var filter = user.SmartFilters.FirstOrDefault(f => f.Id == filterId);
            if (filter == null)
            {
                return BadRequest(await localizationService.TranslateAsync(user.Id, "filter-not-found"));
            }

            filter.Name = name;
            unitOfWork.AppUserSmartFilterRepository.Update(filter);
            await unitOfWork.CommitAsync(ct);

            await streamService.RenameSmartFilterStreams(filter, ct);
            return Ok();
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "There was an exception when renaming smart filter: {FilterId}", filterId);
            return BadRequest(await localizationService.TranslateAsync(UserId, "generic-error"));
        }

    }
}
