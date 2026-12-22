using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Kavita.API.Attributes;
using Kavita.API.Database;
using Kavita.API.Repositories;
using Kavita.API.Services;
using Kavita.API.Services.SignalR;
using Kavita.Common.Extensions;
using Kavita.Models.Constants;
using Kavita.Models.DTOs;
using Kavita.Models.DTOs.SignalR;
using Kavita.Models.Entities;
using Kavita.Models.Entities.Enums;
using Kavita.Models.Entities.Interfaces;
using Kavita.Models.Entities.MetadataMatching;
using Kavita.Server.Attributes;
using Kavita.Server.Helpers;
using Kavita.Services.Helpers;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging;
using Nager.ArticleNumber;

namespace Kavita.Server.Controllers;

public class ChapterController(
    IUnitOfWork unitOfWork,
    ILocalizationService localizationService,
    IEventHub eventHub,
    IEntityNamingService namingService,
    ISeriesService seriesService,
    ILogger<ChapterController> logger)
    : BaseApiController
{

    /// <summary>
    /// Gets a single chapter
    /// </summary>
    /// <param name="chapterId"></param>
    /// <returns></returns>
    [HttpGet]
    [ChapterAccess]
    public async Task<ActionResult<ChapterDto>> GetChapter(int chapterId)
    {
        var ct = HttpContext.RequestAborted;
        return Ok(await unitOfWork.ChapterRepository.GetChapterDtoAsync(chapterId, UserId, ct));
    }

    /// <summary>
    /// Returns information to restore chapters in the Kobo Sync UI
    /// </summary>
    /// <param name="syncPointId"></param>
    /// <returns></returns>
    [HttpGet("restore-info")]
    public async Task<ActionResult<IList<ChapterRestoreInfoDto>>> GetRestoreInfo([FromQuery] int syncPointId)
    {
        var ct = HttpContext.RequestAborted;

        var syncPoint = await unitOfWork.KoboSyncPointRepository.GetSyncPoint(UserId, syncPointId, ct);
        if (syncPoint is null)
        {
            return NotFound();
        }

        var chapterIds = syncPoint.RemovedChapterIds.Select(rc => rc.ChapterId).ToList();

        var chapters = await unitOfWork.ChapterRepository.GetChapterDtosAsync(chapterIds, UserId, ct);

        var loadedChapterIds = chapters.Select(c => c.Id);
        syncPoint.RemovedChapterIds = syncPoint.RemovedChapterIds
            .Where(rc => loadedChapterIds.Contains(rc.ChapterId))
            .ToList();
        if (unitOfWork.HasChanges())
            await unitOfWork.CommitAsync(ct);

        if (chapters.Count == 0) return Ok(new List<ChapterRestoreInfoDto>());

        if (!await unitOfWork.UserRepository.HasAccessToAllChapters(UserId, chapters.Select(c => c.Id), ct))
        {
            return NotFound();
        }

        var volumeIds = chapters.Select(c => c.VolumeId).ToList();
        var volumes = await unitOfWork.VolumeRepository.GetVolumesDtosAsync(volumeIds.Distinct(), ct);
        var volumesById = volumes.ToDictionary(v => v.Id);

        var seriesIds = volumes.Select(v => v.SeriesId).Distinct().ToList();
        var seriesById = (await unitOfWork.SeriesRepository.GetSeriesByIdsAsync(seriesIds, false, ct))
            .ToDictionary(s => s.Id);
        var libraryTypes = await unitOfWork.LibraryRepository.GetLibraryTypesBySeriesIdsAsync(seriesIds, ct);

        var namingContexts = await LocalizedNamingContext
            .CreateAsync(namingService, localizationService, UserId, [.. libraryTypes.Values]);

        var removedAt = syncPoint.RemovedChapterIds.ToDictionary(rc => rc.ChapterId);

        var result = chapters
            .OrderByDescending(c => removedAt[c.Id].RemovedAtUtc)
            .Select(c =>
            {
                var volume = volumesById[c.VolumeId];

                var series = seriesById[volume.SeriesId];
                var namingContext = namingContexts[libraryTypes[series.Id]];
                var chapterDto = new ChapterDto
                {
                    Id = c.Id,
                    Range = c.Range,
                    Title = c.Title,
                    TitleName = c.TitleName,
                    IsSpecial = c.IsSpecial,
                };

                return new ChapterRestoreInfoDto
                {
                    ChapterId = c.Id,
                    SeriesId = series.Id,
                    SeriesTitle = series.Name,
                    Title = namingContext.BuildChapterTitle(volume, chapterDto),
                    RemovedAtUtc = removedAt[c.Id].RemovedAtUtc,
                };
            })
            .ToList();

        return Ok(result);
    }

    /// <summary>
    /// Removes a Chapter
    /// </summary>
    /// <param name="chapterId"></param>
    /// <returns></returns>
    [HttpDelete]
    [Authorize(Policy = PolicyGroups.AdminPolicy)]
    [DisallowRole(PolicyConstants.ReadOnlyRole)]
    public async Task<ActionResult<bool>> DeleteChapter(int chapterId)
    {
        var ct = HttpContext.RequestAborted;
        var chapter = await unitOfWork.ChapterRepository.GetChapterAsync(chapterId,
            ChapterIncludes.Files | ChapterIncludes.ExternalReviews | ChapterIncludes.ExternalRatings, ct);
        if (chapter == null)
            return BadRequest(await localizationService.TranslateAsync(UserId, "chapter-doesnt-exist"));

        var vol = await unitOfWork.VolumeRepository.GetVolumeByIdAsync(chapter.VolumeId, VolumeIncludes.Chapters, ct);
        if (vol == null) return BadRequest(await localizationService.TranslateAsync(UserId, "volume-doesnt-exist"));

        // If there is only 1 chapter within the volume, then we need to remove the volume
        var needToRemoveVolume = vol.Chapters.Count == 1;
        if (needToRemoveVolume)
        {
            unitOfWork.VolumeRepository.Remove(vol);
        }
        else
        {
            unitOfWork.ChapterRepository.Remove(chapter);
        }

        // If we removed the volume, do an additional check if we need to delete the actual series as well or not
        var series = await unitOfWork.SeriesRepository.GetSeriesByIdAsync(vol.SeriesId, SeriesIncludes.ExternalData | SeriesIncludes.Volumes, ct);
        var needToRemoveSeries = needToRemoveVolume && series != null && series.Volumes.Count <= 1;
        if (needToRemoveSeries)
        {
            unitOfWork.SeriesRepository.Remove(series!);
        }



        if (!await unitOfWork.CommitAsync(ct)) return Ok(false);

        await eventHub.SendMessageAsync(MessageFactory.ChapterRemoved, MessageFactory.ChapterRemovedEvent(chapter.Id, vol.SeriesId), false, ct);
        if (needToRemoveVolume)
        {
            await eventHub.SendMessageAsync(MessageFactory.VolumeRemoved, MessageFactory.VolumeRemovedEvent(chapter.VolumeId, vol.SeriesId), false, ct);
        }

        if (needToRemoveSeries)
        {
            await eventHub.SendMessageAsync(MessageFactory.SeriesRemoved,
                MessageFactory.SeriesRemovedEvent(series!.Id, series.LibraryId), false, ct);
        }

        return Ok(true);
    }

    /// <summary>
    /// Deletes multiple chapters and any volumes with no leftover chapters
    /// </summary>
    /// <param name="seriesId">The ID of the series</param>
    /// <param name="dto">The IDs of the chapters to be deleted</param>
    /// <returns></returns>
    [HttpPost("delete-multiple")]
    [Authorize(Policy = PolicyGroups.AdminPolicy)]
    public async Task<ActionResult<bool>> DeleteMultipleChapters([FromQuery] int seriesId, DeleteChaptersDto dto)
    {
        var ct = HttpContext.RequestAborted;
        try
        {
            var chapterIds = dto.ChapterIds;
            if (chapterIds == null || chapterIds.Count == 0)
            {
                return BadRequest("ChapterIds required");
            }

            // Fetch all chapters to be deleted
            var chapters = (await unitOfWork.ChapterRepository.GetChaptersByIdsAsync(chapterIds, ct: ct)).ToList();

            // Group chapters by their volume
            var volumesToUpdate = chapters.GroupBy(c => c.VolumeId).ToList();
            var removedVolumes = new List<int>();

            foreach (var volumeGroup in volumesToUpdate)
            {
                var volumeId = volumeGroup.Key;
                var chaptersToDelete = volumeGroup.ToList();

                // Fetch the volume
                var volume = await unitOfWork.VolumeRepository.GetVolumeByIdAsync(volumeId, VolumeIncludes.Chapters, ct);
                if (volume == null)
                    return BadRequest(await localizationService.TranslateAsync(UserId, "volume-doesnt-exist"));

                // Check if all chapters in the volume are being deleted
                var isVolumeToBeRemoved = volume.Chapters.Count == chaptersToDelete.Count;

                if (isVolumeToBeRemoved)
                {
                    unitOfWork.VolumeRepository.Remove(volume);
                    removedVolumes.Add(volume.Id);
                }
                else
                {
                    // Remove only the specified chapters
                    unitOfWork.ChapterRepository.Remove(chaptersToDelete);
                }
            }

            if (!await unitOfWork.CommitAsync(ct)) return Ok(false);

            // Send events for removed chapters
            foreach (var chapter in chapters)
            {
                await eventHub.SendMessageAsync(MessageFactory.ChapterRemoved,
                    MessageFactory.ChapterRemovedEvent(chapter.Id, seriesId), false, ct);
            }

            // Send events for removed volumes
            foreach (var volumeId in removedVolumes)
            {
                await eventHub.SendMessageAsync(MessageFactory.VolumeRemoved,
                    MessageFactory.VolumeRemovedEvent(volumeId, seriesId), false, ct);
            }

            return Ok(true);
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "An error occured while deleting chapters");
            return BadRequest(await localizationService.TranslateAsync(UserId, "generic-error"));
        }

    }


    /// <summary>
    /// Update chapter metadata
    /// </summary>
    /// <param name="dto"></param>
    /// <returns></returns>
    [HttpPost("update")]
    [Authorize(Policy = PolicyGroups.AdminPolicy)]
    public async Task<ActionResult<ChapterDto>> UpdateChapterMetadata(UpdateChapterDto dto)
    {
        var ct = HttpContext.RequestAborted;
        var chapter = await unitOfWork.ChapterRepository.GetChapterAsync(dto.Id,
            ChapterIncludes.People | ChapterIncludes.Genres | ChapterIncludes.Tags, ct);
        if (chapter == null)
            return BadRequest(await localizationService.TranslateAsync(UserId, "chapter-doesnt-exist"));

        var seriesId = await unitOfWork.ChapterRepository.GetSeriesIdForChapter(chapter.Id, ct);

        if (chapter.AgeRating != dto.AgeRating)
        {
            chapter.AgeRating = dto.AgeRating;
            chapter.KPlusOverrides.Remove(MetadataSettingField.AgeRating);
            if (seriesId.HasValue)
            {
                await seriesService.RaiseAgeRatingForChapter(seriesId.Value, chapter.AgeRating, ct);
            }
        }

        dto.Summary ??= string.Empty;

        if (chapter.Summary != dto.Summary.Trim())
        {
            chapter.Summary = dto.Summary.Trim();
            chapter.KPlusOverrides.Remove(MetadataSettingField.ChapterSummary);
        }

        if (chapter.Language != dto.Language)
        {
            chapter.Language = dto.Language ?? string.Empty;
        }

        if (chapter.SortOrder.IsNot(dto.SortOrder))
        {
            chapter.SortOrder = dto.SortOrder; // TODO: Figure out validation
        }

        if (chapter.TitleName != dto.TitleName)
        {
            chapter.TitleName = dto.TitleName;
            chapter.KPlusOverrides.Remove(MetadataSettingField.ChapterTitle);
        }

        if (chapter.ReleaseDate != dto.ReleaseDate)
        {
            chapter.ReleaseDate = dto.ReleaseDate;
            chapter.KPlusOverrides.Remove(MetadataSettingField.ChapterReleaseDate);
        }

        if (!string.IsNullOrEmpty(dto.ISBN) && ArticleNumberHelper.IsValidIsbn10(dto.ISBN) ||
            ArticleNumberHelper.IsValidIsbn13(dto.ISBN))
        {
            chapter.ISBN = dto.ISBN;
        }

        if (string.IsNullOrEmpty(dto.WebLinks))
        {
            chapter.WebLinks = string.Empty;
        } else
        {
            chapter.WebLinks = string.Join(',', dto.WebLinks
                    .Split(',')
                    .Where(s => !string.IsNullOrEmpty(s))
                    .Select(s => s.Trim())!
            );
        }

        ExternalMetadataIdHelper.SetExternalMetadataIds(chapter, dto);


        #region Genres
        chapter.Genres ??= [];
        await TagHelper.UpdateEntityTags(chapter.Genres, dto.Genres.Select(t => t.Title), unitOfWork.DataContext.Genre, unitOfWork);
        #endregion

        #region Tags
        chapter.Tags ??= [];
        await TagHelper.UpdateEntityTags(chapter.Tags, dto.Tags.Select(t => t.Title), unitOfWork.DataContext.Tag, unitOfWork);
        #endregion

        #region People
        chapter.People ??= [];

        // Update writers
        await PersonHelper.UpdateChapterPeopleAsync(
            chapter,
            dto.Writers.Select(p => p.Name).ToList(),
            PersonRole.Writer,
            unitOfWork
        );

        // Update characters
        await PersonHelper.UpdateChapterPeopleAsync(
            chapter,
            dto.Characters.Select(p => p.Name).ToList(),
            PersonRole.Character,
            unitOfWork
        );

        // Update pencillers
        await PersonHelper.UpdateChapterPeopleAsync(
            chapter,
            dto.Pencillers.Select(p => p.Name).ToList(),
            PersonRole.Penciller,
            unitOfWork
        );

        // Update inkers
        await PersonHelper.UpdateChapterPeopleAsync(
            chapter,
            dto.Inkers.Select(p => p.Name).ToList(),
            PersonRole.Inker,
            unitOfWork
        );

        // Update colorists
        await PersonHelper.UpdateChapterPeopleAsync(
            chapter,
            dto.Colorists.Select(p => p.Name).ToList(),
            PersonRole.Colorist,
            unitOfWork
        );

        // Update letterers
        await PersonHelper.UpdateChapterPeopleAsync(
            chapter,
            dto.Letterers.Select(p => p.Name).ToList(),
            PersonRole.Letterer,
            unitOfWork
        );

        // Update cover artists
        await PersonHelper.UpdateChapterPeopleAsync(
            chapter,
            dto.CoverArtists.Select(p => p.Name).ToList(),
            PersonRole.CoverArtist,
            unitOfWork
        );

        // Update editors
        await PersonHelper.UpdateChapterPeopleAsync(
            chapter,
            dto.Editors.Select(p => p.Name).ToList(),
            PersonRole.Editor,
            unitOfWork
        );

        // Update publishers
        var updatedPublishers = await PersonHelper.UpdateChapterPeopleAsync(
            chapter,
            dto.Publishers.Select(p => p.Name).ToList(),
            PersonRole.Publisher,
            unitOfWork
        );

        if (updatedPublishers)
            chapter.KPlusOverrides.Remove(MetadataSettingField.ChapterPublisher);

        // Update translators
        await PersonHelper.UpdateChapterPeopleAsync(
            chapter,
            dto.Translators.Select(p => p.Name).ToList(),
            PersonRole.Translator,
            unitOfWork
        );

        // Update imprints
        await PersonHelper.UpdateChapterPeopleAsync(
            chapter,
            dto.Imprints.Select(p => p.Name).ToList(),
            PersonRole.Imprint,
            unitOfWork
        );

        // Update teams
        await PersonHelper.UpdateChapterPeopleAsync(
            chapter,
            dto.Teams.Select(p => p.Name).ToList(),
            PersonRole.Team,
            unitOfWork
        );

        // Update locations
        await PersonHelper.UpdateChapterPeopleAsync(
            chapter,
            dto.Locations.Select(p => p.Name).ToList(),
            PersonRole.Location,
            unitOfWork
        );
        #endregion

        #region Locks
        chapter.AgeRatingLocked = dto.AgeRatingLocked;
        chapter.LanguageLocked = dto.LanguageLocked;
        chapter.TitleNameLocked = dto.TitleNameLocked;
        chapter.SortOrderLocked = dto.SortOrderLocked;
        chapter.GenresLocked = dto.GenresLocked;
        chapter.TagsLocked = dto.TagsLocked;
        chapter.CharacterLocked = dto.CharacterLocked;
        chapter.ColoristLocked = dto.ColoristLocked;
        chapter.EditorLocked = dto.EditorLocked;
        chapter.InkerLocked = dto.InkerLocked;
        chapter.ImprintLocked = dto.ImprintLocked;
        chapter.LettererLocked = dto.LettererLocked;
        chapter.PencillerLocked = dto.PencillerLocked;
        chapter.PublisherLocked = dto.PublisherLocked;
        chapter.TranslatorLocked = dto.TranslatorLocked;
        chapter.TeamLocked = dto.TeamLocked;
        chapter.LocationLocked = dto.LocationLocked;
        chapter.CoverArtistLocked = dto.CoverArtistLocked;
        chapter.WriterLocked = dto.WriterLocked;
        chapter.SummaryLocked = dto.SummaryLocked;
        chapter.ISBNLocked = dto.ISBNLocked;
        chapter.ReleaseDateLocked = dto.ReleaseDateLocked;
        #endregion


        unitOfWork.ChapterRepository.Update(chapter);

        if (!unitOfWork.HasChanges())
        {
            return Ok();
        }

        if (seriesId.HasValue)
        {
            await eventHub.SendMessageAsync(MessageFactory.ChapterUpdated,
                MessageFactory.ChapterUpdatedEvent(chapter.Id, seriesId.Value),
                false, HttpContext.RequestAborted);
        }

        await unitOfWork.CommitAsync(ct);

        return Ok(await unitOfWork.ChapterRepository.GetChapterDtoAsync(chapter.Id, UserId, ct));
    }


    /// <summary>
    /// Returns Ratings and Reviews for an individual Chapter
    /// </summary>
    /// <param name="chapterId"></param>
    /// <returns></returns>
    [ChapterAccess]
    [HttpGet("chapter-detail-plus")]
    public async Task<ActionResult<ChapterDetailPlusDto>> ChapterDetailPlus([FromQuery] int chapterId)
    {
        var ct = HttpContext.RequestAborted;
        var ret = new ChapterDetailPlusDto();

        var userReviews = (await unitOfWork.UserRepository.GetUserRatingDtosForChapterAsync(chapterId, UserId, ct))
            .Where(r => !string.IsNullOrEmpty(r.Body))
            .OrderByDescending(review => review.Username.Equals(Username!) ? 1 : 0)
            .ToList();

        var ownRating = await unitOfWork.UserRepository.GetUserChapterRatingAsync(UserId, chapterId, ct);
        if (ownRating != null)
        {
            ret.Rating = ownRating.Rating;
            ret.HasBeenRated = ownRating.HasBeenRated;
        }

        var externalReviews = await unitOfWork.ChapterRepository.GetExternalChapterReviewDtos(chapterId, ct);
        if (externalReviews.Count > 0)
        {
            userReviews.AddRange(ReviewHelper.SelectSpectrumOfReviews(externalReviews));
        }

        ret.Reviews = userReviews;

        ret.Ratings = await unitOfWork.ChapterRepository.GetExternalChapterRatingDtos(chapterId, ct);

        return Ok(ret);
    }

}
