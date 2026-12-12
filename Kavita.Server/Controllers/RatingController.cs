using System;
using System.Threading.Tasks;
using Kavita.API.Database;
using Kavita.API.Repositories;
using Kavita.API.Services;
using Kavita.Common;
using Kavita.Models.DTOs;
using Kavita.Models.Entities.Enums;
using Kavita.Server.Attributes;
using Microsoft.AspNetCore.Mvc;

namespace Kavita.Server.Controllers;

/// <summary>
/// Responsible for providing external ratings for Series
/// </summary>
public class RatingController(
    IUnitOfWork unitOfWork,
    IRatingService ratingService,
    ILocalizationService localizationService)
    : BaseApiController
{
    /// <summary>
    /// Update the users' rating of the given series
    /// </summary>
    /// <param name="updateRating"></param>
    /// <returns></returns>
    /// <exception cref="KavitaUnauthenticatedUserException"></exception>
    [HttpPost("series")]
    public async Task<ActionResult> UpdateSeriesRating(UpdateRatingDto updateRating)
    {
        var ct = HttpContext.RequestAborted;
        var user = await unitOfWork.UserRepository.GetUserByIdAsync(UserId, AppUserIncludes.Ratings | AppUserIncludes.ChapterRatings, ct);
        if (user == null) throw new KavitaUnauthenticatedUserException();

        if (!await unitOfWork.UserRepository.HasAccessToSeries(UserId, updateRating.SeriesId, ct))
            return NotFound();

        if (await ratingService.UpdateSeriesRating(user, updateRating, ct))
        {
            return Ok();
        }

        return BadRequest(await localizationService.TranslateAsync(UserId, "generic-error"));
    }

    /// <summary>
    /// Update the users' rating of the given chapter
    /// </summary>
    /// <param name="updateRating">chapterId must be set</param>
    /// <returns></returns>
    /// <exception cref="KavitaUnauthenticatedUserException"></exception>
    [HttpPost("chapter")]
    public async Task<ActionResult> UpdateChapterRating(UpdateRatingDto updateRating)
    {
        var ct = HttpContext.RequestAborted;
        var user = await unitOfWork.UserRepository.GetUserByIdAsync(UserId, AppUserIncludes.Ratings | AppUserIncludes.ChapterRatings, ct);
        if (user == null) throw new KavitaUnauthenticatedUserException();

        if (!await unitOfWork.UserRepository.HasAccessToSeries(UserId, updateRating.SeriesId, ct))
            return NotFound();

        if (updateRating.ChapterId == null ||
            await unitOfWork.ChapterRepository.GetSeriesIdForChapter(updateRating.ChapterId.Value, ct) != updateRating.SeriesId)
            return NotFound();

        if (await ratingService.UpdateChapterRating(user, updateRating, ct))
        {
            return Ok();
        }

        return BadRequest(await localizationService.TranslateAsync(UserId, "generic-error"));
    }

    /// <summary>
    /// Overall rating from all Kavita users for a given Series
    /// </summary>
    /// <param name="seriesId"></param>
    /// <remarks>If the authenticated user is the only user to have rated the series, returns 0</remarks>
    /// <returns></returns>
    [SeriesAccess]
    [HttpGet("overall-series")]
    public async Task<ActionResult<RatingDto>> GetOverallSeriesRating(int seriesId)
    {
        var ct = HttpContext.RequestAborted;
        return Ok(new RatingDto()
        {
            Provider = ScrobbleProvider.Kavita,
            AverageScore = await unitOfWork.SeriesRepository.GetAverageUserRatingAsync(seriesId, UserId, ct)
        });
    }

    /// <summary>
    /// Overall rating from all Kavita users for a given Chapter
    /// </summary>
    /// <param name="chapterId"></param>
    /// <remarks>If the authenticated user is the only user to have rated the chapter, returns 0</remarks>
    /// <returns></returns>
    [ChapterAccess]
    [HttpGet("overall-chapter")]
    public async Task<ActionResult<RatingDto>> GetOverallChapterRating(int chapterId)
    {
        var ct = HttpContext.RequestAborted;
        return Ok(new RatingDto()
        {
            Provider = ScrobbleProvider.Kavita,
            AverageScore = await unitOfWork.ChapterRepository.GetAverageUserRating(chapterId, UserId, ct)
        });
    }
}
