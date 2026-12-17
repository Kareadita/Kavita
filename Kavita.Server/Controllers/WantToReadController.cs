using System;
using System.Linq;
using System.Threading.Tasks;
using Hangfire;
using Kavita.API.Attributes;
using Kavita.API.Database;
using Kavita.API.Repositories;
using Kavita.API.Services;
using Kavita.API.Services.Plus;
using Kavita.Common.Helpers;
using Kavita.Database.Extensions.Filters.v3;
using Kavita.Models.DTOs;
using Kavita.Models.DTOs.Filtering.v2;
using Kavita.Models.DTOs.Filtering.v2.Requests;
using Kavita.Models.DTOs.Filtering.v3;
using Kavita.Models.DTOs.WantToRead;
using Kavita.Models.Entities.User;
using Kavita.Server.Attributes;
using Kavita.Server.Extensions;
using Kavita.Services.Helpers.SmartFilter;
using Microsoft.AspNetCore.Mvc;

namespace Kavita.Server.Controllers;
/// <summary>
/// Responsible for all things Want To Read
/// </summary>
[Route("api/want-to-read")]
public class WantToReadController(
    IUnitOfWork unitOfWork,
    IScrobblingService scrobblingService,
    ILocalizationService localizationService,
    ISeriesService seriesService)
    : BaseApiController
{
    /// <summary>
    /// Return all Series that are in the current logged in user's Want to Read list, filtered
    /// </summary>
    /// <remarks>Deprecated since v1.0.0, use <c>POST api/filter/v3/series</c> with a <c>series.wantToRead</c> rule in <c>scope</c></remarks>
    /// <param name="userParams"></param>
    /// <param name="seriesFilterDto"></param>
    /// <param name="userId">Optional user id to request the OnDeck for someone else. They must have profile sharing enabled when doing so</param>
    /// <returns></returns>
    [Obsolete("Use POST api/filter/v3/series")]
    [HttpPost("v2")]
    [SmartFilterErrors]
    [ProfilePrivacy(allowMissingUserId: true)]
    public async Task<ActionResult<PagedList<SeriesDto>>> GetWantToReadV2([FromQuery] UserParams? userParams, SeriesFilterV2Dto seriesFilterDto, [FromQuery] int? userId = null)
    {
        var ct = HttpContext.RequestAborted;
        var wantToReadForUser = userId ?? UserId;
        userParams ??= new UserParams();

        var request = new FilterV3RequestDto
        {
            Scope =
            [
                SeriesFieldKeys.Rule(SeriesFilterField.WantToRead, FilterComparison.Equal, "true"),
                .. await seriesService.GetProfilePrivacyRules(wantToReadForUser, UserId, ct),
            ],
            Filter = FilterV2ToV3Converter.Convert(seriesFilterDto),
        };

        var pagedList = await unitOfWork.SeriesRepository.GetSeriesDtoForFilterAsync(wantToReadForUser, userParams, request, ct: ct);

        Response.AddPaginationHeader(pagedList.CurrentPage, pagedList.PageSize, pagedList.TotalCount, pagedList.TotalPages);

        return Ok(pagedList);
    }

    [HttpGet]
    [SeriesAccess]
    public async Task<ActionResult<bool>> IsSeriesInWantToRead([FromQuery] int seriesId)
    {
        var ct = HttpContext.RequestAborted;
        return Ok(await unitOfWork.SeriesRepository.IsSeriesInWantToRead(UserId, seriesId, ct));
    }

    /// <summary>
    /// Given a list of Series Ids, add them to the current logged in user's Want To Read list
    /// </summary>
    /// <param name="dto"></param>
    /// <returns></returns>
    [HttpPost("add-series")]
    public async Task<ActionResult> AddSeries(UpdateWantToReadDto dto)
    {
        var ct = HttpContext.RequestAborted;
        var user = await unitOfWork.UserRepository.GetUserByUsernameAsync(Username!,
            AppUserIncludes.WantToRead, ct);
        if (user == null) return Unauthorized();
        if (!await unitOfWork.UserRepository.HasAccessToSeries(user.Id, dto.SeriesIds, ct)) return NotFound();

        var existingIds = user.WantToRead.Select(s => s.SeriesId).ToList();
        var idsToAdd = dto.SeriesIds.Except(existingIds);

        foreach (var id in idsToAdd)
        {
            user.WantToRead.Add(new AppUserWantToRead()
            {
                SeriesId = id
            });
        }

        if (!unitOfWork.HasChanges()) return Ok();
        if (await unitOfWork.CommitAsync(ct))
        {
            foreach (var sId in dto.SeriesIds)
            {
                BackgroundJob.Enqueue(() => scrobblingService.ScrobbleWantToReadUpdate(user.Id, sId, true, ct));
            }
            return Ok();
        }

        return BadRequest(await localizationService.TranslateAsync(UserId, "generic-reading-list-update"));
    }

    /// <summary>
    /// Given a list of Series Ids, remove them from the current logged in user's Want To Read list
    /// </summary>
    /// <param name="dto"></param>
    /// <returns></returns>
    [HttpPost("remove-series")]
    public async Task<ActionResult> RemoveSeries(UpdateWantToReadDto dto)
    {
        var ct = HttpContext.RequestAborted;
        var user = await unitOfWork.UserRepository.GetUserByUsernameAsync(Username!,
            AppUserIncludes.WantToRead, ct);
        if (user == null) return Unauthorized();

        var removedSeriesIds = user.WantToRead
            .Where(s => dto.SeriesIds.Contains(s.SeriesId))
            .Select(s => s.SeriesId)
            .ToList();
        user.WantToRead = user.WantToRead
            .Where(s => !dto.SeriesIds.Contains(s.SeriesId))
            .ToList();

        if (!unitOfWork.HasChanges()) return Ok();
        if (await unitOfWork.CommitAsync(ct))
        {
            foreach (var sId in removedSeriesIds)
            {
                BackgroundJob.Enqueue(() => scrobblingService.ScrobbleWantToReadUpdate(user.Id, sId, false, ct));
            }

            return Ok();
        }

        return BadRequest(await localizationService.TranslateAsync(UserId, "generic-reading-list-update"));
    }
}
