using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Hangfire;
using Kavita.API.Attributes;
using Kavita.API.Database;
using Kavita.API.Repositories;
using Kavita.API.Services;
using Kavita.API.Services.Reading;
using Kavita.API.Services.ReadingLists;
using Kavita.API.Services.SignalR;
using Kavita.Common;
using Kavita.Common.Helpers;
using Kavita.Models.Constants;
using Kavita.Models.DTOs.Filtering.v2.Requests;
using Kavita.Models.DTOs.Filtering.v3;
using Kavita.Models.DTOs.Person;
using Kavita.Models.DTOs.ReadingLists;
using Kavita.Models.DTOs.ReadingLists.Request;
using Kavita.Models.DTOs.SignalR;
using Kavita.Models.Entities.Enums;
using Kavita.Models.Images;
using Kavita.Server.Attributes;
using Kavita.Services.Helpers.SmartFilter;
using Kavita.Server.Extensions;
using Kavita.Services.Reading;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Kavita.Server.Controllers;

[Authorize]
public class ReadingListController(
    IUnitOfWork unitOfWork,
    IReadingListService readingListService,
    ILocalizationService localizationService,
    ICblExportService  cblExportService,
    ICompositeCoverService compositeCoverService,
    IEventHub eventHub)
    : BaseApiController
{
    /// <summary>
    /// Fetches a single Reading List
    /// </summary>
    /// <param name="readingListId"></param>
    /// <returns></returns>
    [HttpGet]
    [ReadingListAccess]
    public async Task<ActionResult<ReadingListDto>> GetList(int readingListId)
    {
        var ct = HttpContext.RequestAborted;
        var readingList = await unitOfWork.ReadingListRepository.GetReadingListDtoByIdAsync(readingListId, UserId, ct);
        if (readingList == null)
        {
            return BadRequest(await localizationService.TranslateAsync(UserId, "reading-list-restricted"));
        }

        return Ok(readingList);
    }

    /// <summary>
    /// Returns reading lists (paginated) for a given user.
    /// </summary>
    /// <param name="includePromoted">Include Promoted Reading Lists along with user's Reading Lists. Defaults to true</param>
    /// <param name="userParams">Pagination parameters</param>
    /// <param name="sortByLastModified">Sort by last modified (most recent first) or by title (alphabetical)</param>
    /// <returns></returns>
    [HttpPost("lists")]
    public async Task<ActionResult<IEnumerable<ReadingListDto>>> GetListsForUser([FromQuery] UserParams userParams,
        bool includePromoted = true, bool sortByLastModified = false)
    {
        var ct = HttpContext.RequestAborted;
        var items = await unitOfWork.ReadingListRepository.GetReadingListDtosForUserAsync(UserId, includePromoted,
            userParams, sortByLastModified, HttpContext.RequestAborted);
        Response.AddPaginationHeader(items.CurrentPage, items.PageSize, items.TotalCount, items.TotalPages);

        return Ok(items);
    }

    /// <summary>
    /// Returns reading lists (paginated) for a given user.
    /// </summary>
    /// <remarks>Deprecated since v1.0.0, use <c>POST api/filter/v3/reading-lists</c></remarks>
    /// <param name="filter"></param>
    /// <param name="userParams"></param>
    /// <returns></returns>
    [Obsolete("Use POST api/filter/v3/reading-lists")]
    [HttpPost("all")]
    [SmartFilterErrors]
    public async Task<ActionResult<PagedList<ReadingListDto>>> GetAllReadingList(ReadingListFilterDto filter, [FromQuery] UserParams userParams)
    {
        var request = new FilterV3RequestDto { Filter = FilterV2ToV3Converter.Convert(filter) };
        var list = await unitOfWork.ReadingListRepository.GetBrowseReadingListDtos(UserId, request, userParams, HttpContext.RequestAborted);
        Response.AddPaginationHeader(list.CurrentPage, list.PageSize, list.TotalCount, list.TotalPages);

        return Ok(list);
    }

    /// <summary>
    /// Returns all Reading Lists the user has access to that the given series within it.
    /// </summary>
    /// <param name="seriesId"></param>
    /// <returns></returns>
    [SeriesAccess]
    [HttpGet("lists-for-series")]
    public async Task<ActionResult<IEnumerable<ReadingListDto>>> GetListsForSeries(int seriesId)
    {
        var ct = HttpContext.RequestAborted;
        return Ok(await unitOfWork.ReadingListRepository.GetReadingListDtosForSeriesAndUserAsync(UserId,
            seriesId, true, ct));
    }

    /// <summary>
    /// Returns all Reading Lists the user has access to that has the given chapter within it.
    /// </summary>
    /// <param name="chapterId"></param>
    /// <returns></returns>
    [ChapterAccess]
    [HttpGet("lists-for-chapter")]
    public async Task<ActionResult<IEnumerable<ReadingListDto>>> GetListsForChapter(int chapterId)
    {
        var ct = HttpContext.RequestAborted;
        return Ok(await unitOfWork.ReadingListRepository.GetReadingListDtosForChapterAndUserAsync(UserId,
            chapterId, true, ct));
    }

    /// <summary>
    /// Fetches all reading list items for a given list including rich metadata around series, volume, chapters, and progress
    /// </summary>
    /// <remarks>This call is expensive</remarks>
    /// <param name="readingListId"></param>
    /// <returns></returns>
    [ReadingListAccess]
    [HttpGet("items")]
    public async Task<ActionResult<IList<ReadingListItemDto>>> GetListForUser(int readingListId)
    {
        var ct = HttpContext.RequestAborted;
        return Ok(await readingListService.GetReadingListItems(readingListId, UserId));
    }


    /// <summary>
    /// Updates an items position
    /// </summary>
    /// <param name="dto"></param>
    /// <returns></returns>
    [HttpPost("update-position")]
    [DisallowRole(PolicyConstants.ReadOnlyRole)]
    public async Task<ActionResult> UpdateListItemPosition(UpdateReadingListPosition dto)
    {
        // Make sure UI buffers events
        var ct = HttpContext.RequestAborted;
        var user = await readingListService.UserHasReadingListAccess(dto.ReadingListId, Username!);
        if (user == null)
        {
            return BadRequest(await localizationService.TranslateAsync(UserId, "reading-list-permission"));
        }

        if (!await readingListService.UpdateReadingListItemPosition(dto))
        {
            return BadRequest(await localizationService.TranslateAsync(UserId, "reading-list-position"));
        }

        await eventHub.SendMessageAsync(MessageFactory.ReadingListUpdated,
            MessageFactory.ReadingListUpdatedEvent(dto.ReadingListId), false, ct);

        return Ok(await localizationService.TranslateAsync(UserId, "reading-list-updated"));

    }

    /// <summary>
    /// Stores a new order for the whole list
    /// </summary>
    /// <param name="dto"></param>
    /// <returns></returns>
    [HttpPost("update-order")]
    [DisallowRole(PolicyConstants.ReadOnlyRole)]
    public async Task<ActionResult> UpdateListOrder(UpdateReadingListOrderDto dto)
    {
        var ct = HttpContext.RequestAborted;
        var user = await readingListService.UserHasReadingListAccess(dto.ReadingListId, Username!);
        if (user == null)
        {
            return BadRequest(await localizationService.TranslateAsync(UserId, "reading-list-permission"));
        }

        await readingListService.UpdateReadingListOrder(dto);

        await eventHub.SendMessageAsync(MessageFactory.ReadingListUpdated,
            MessageFactory.ReadingListUpdatedEvent(dto.ReadingListId), false, ct);

        return Ok();
    }

    /// <summary>
    /// Deletes a list item from the list. Item orders will update as a result.
    /// </summary>
    /// <param name="dto"></param>
    /// <returns></returns>
    [HttpPost("delete-item")]
    [DisallowRole(PolicyConstants.ReadOnlyRole)]
    public async Task<ActionResult> DeleteListItem(UpdateReadingListPosition dto)
    {
        var ct = HttpContext.RequestAborted;
        var user = await readingListService.UserHasReadingListAccess(dto.ReadingListId, Username!);
        if (user == null)
        {
            return BadRequest(await localizationService.TranslateAsync(UserId, "reading-list-permission"));
        }

        if (!await readingListService.DeleteReadingListItem(dto))
        {
            return BadRequest(await localizationService.TranslateAsync(UserId, "reading-list-item-delete"));
        }

        await eventHub.SendMessageAsync(MessageFactory.ReadingListUpdated,
            MessageFactory.ReadingListUpdatedEvent(dto.ReadingListId), false, ct);

        return Ok(await localizationService.TranslateAsync(UserId, "reading-list-updated"));
    }

    /// <summary>
    /// Removes all entries that are fully read from the reading list
    /// </summary>
    /// <param name="readingListId"></param>
    /// <returns></returns>
    [HttpPost("remove-read")]
    [DisallowRole(PolicyConstants.ReadOnlyRole)]
    public async Task<ActionResult> DeleteReadFromList([FromQuery] int readingListId)
    {
        var ct = HttpContext.RequestAborted;
        var user = await readingListService.UserHasReadingListAccess(readingListId, Username!);
        if (user == null)
        {
            return BadRequest(await localizationService.TranslateAsync(UserId, "reading-list-permission"));
        }

        if (!await readingListService.RemoveFullyReadItems(readingListId, user))
        {
            return BadRequest(await localizationService.TranslateAsync(UserId, "reading-list-item-delete"));
        }

        await eventHub.SendMessageAsync(MessageFactory.ReadingListUpdated,
            MessageFactory.ReadingListUpdatedEvent(readingListId), false, ct);
        return Ok(await localizationService.TranslateAsync(UserId, "reading-list-updated"));
    }

    /// <summary>
    /// Deletes a reading list
    /// </summary>
    /// <param name="readingListId"></param>
    /// <returns></returns>
    [HttpDelete]
    [ReadingListAccess]
    [DisallowRole(PolicyConstants.ReadOnlyRole)]
    public async Task<ActionResult> DeleteList([FromQuery] int readingListId)
    {
        var ct = HttpContext.RequestAborted;
        var user = await readingListService.UserHasReadingListAccess(readingListId, Username!);
        if (user == null)
        {
            return BadRequest(await localizationService.TranslateAsync(UserId, "reading-list-permission"));
        }

        if (await readingListService.DeleteReadingList(readingListId, user))
            return Ok(await localizationService.TranslateAsync(UserId, "reading-list-deleted"));

        return BadRequest(await localizationService.TranslateAsync(UserId, "generic-reading-list-delete"));
    }

    /// <summary>
    /// Creates a new List with a unique title. Returns the new ReadingList back
    /// </summary>
    /// <param name="dto"></param>
    /// <returns></returns>
    [HttpPost("create")]
    [DisallowRole(PolicyConstants.ReadOnlyRole)]
    public async Task<ActionResult<ReadingListDto>> CreateList(CreateReadingListDto dto)
    {
        var ct = HttpContext.RequestAborted;
        var user = await unitOfWork.UserRepository.GetUserByUsernameAsync(Username!, AppUserIncludes.ReadingLists, ct);
        if (user == null) return Unauthorized();

        try
        {
            await readingListService.CreateReadingListForUser(user, dto.Title);
        }
        catch (KavitaException ex)
        {
            return BadRequest(await localizationService.TranslateAsync(UserId, ex.Message));
        }

        return Ok(await unitOfWork.ReadingListRepository.GetReadingListDtoByTitleAsync(user.Id, dto.Title, ct));
    }

    /// <summary>
    /// Update the properties (title, summary) of a reading list
    /// </summary>
    /// <param name="dto"></param>
    /// <returns></returns>
    [HttpPost("update")]
    [DisallowRole(PolicyConstants.ReadOnlyRole)]
    public async Task<ActionResult<ReadingListDto>> UpdateList(UpdateReadingListDto dto)
    {
        var ct = HttpContext.RequestAborted;
        var readingList = await unitOfWork.ReadingListRepository.GetReadingListByIdAsync(dto.ReadingListId, ReadingListIncludes.Tags | ReadingListIncludes.CoverImageFile, ct: ct);
        if (readingList == null) return BadRequest(await localizationService.TranslateAsync(UserId, "reading-list-doesnt-exist"));

        var user = await readingListService.UserHasReadingListAccess(readingList.Id, Username!);
        if (user == null)
        {
            return BadRequest(await localizationService.TranslateAsync(UserId, "reading-list-permission"));
        }

        try
        {
            await readingListService.UpdateReadingList(UserId, readingList, dto);
            await eventHub.SendMessageAsync(MessageFactory.ReadingListUpdated,
                MessageFactory.ReadingListUpdatedEvent(readingList.Id), false, ct);
        }
        catch (KavitaException ex)
        {
            return BadRequest(await localizationService.TranslateAsync(UserId, ex.Message));
        }

        return Ok(await unitOfWork.ReadingListRepository.GetReadingListDtoByIdAsync(readingList.Id, UserId, ct));
    }

    /// <summary>
    /// Adds all chapters from a Series to a reading list
    /// </summary>
    /// <param name="dto"></param>
    /// <returns></returns>
    [HttpPost("update-by-series")]
    [DisallowRole(PolicyConstants.ReadOnlyRole)]
    public async Task<ActionResult> UpdateListBySeries(UpdateReadingListBySeriesDto dto)
    {
        var ct = HttpContext.RequestAborted;
        var user = await readingListService.UserHasReadingListAccess(dto.ReadingListId, Username!);
        if (user == null)
        {
            return BadRequest(await localizationService.TranslateAsync(UserId, "reading-list-permission"));
        }

        var readingList = user.ReadingLists.SingleOrDefault(l => l.Id == dto.ReadingListId);
        if (readingList == null) return BadRequest(await localizationService.TranslateAsync(UserId, "reading-list-doesnt-exist"));

        if (!await unitOfWork.UserRepository.HasAccessToSeries(UserId, dto.SeriesId, ct))
            return BadRequest(await localizationService.TranslateAsync(UserId, "series-doesnt-exist"));
        var chapterIdsForSeries =
            await unitOfWork.SeriesRepository.GetChapterIdsForSeriesAsync([dto.SeriesId], ct);

        // If there are adds, tell tracking this has been modified
        if (await readingListService.AddChaptersToReadingList(chapterIdsForSeries, readingList))
        {
            unitOfWork.ReadingListRepository.Update(readingList);
        }

        try
        {
            if (unitOfWork.HasChanges())
            {
                await unitOfWork.CommitAsync(ct);
                await compositeCoverService.CreateIfMissingAsync(ImageKind.ReadingListCover, readingList.Id, ct);
                await eventHub.SendMessageAsync(MessageFactory.ReadingListUpdated,
                    MessageFactory.ReadingListUpdatedEvent(readingList.Id), false, ct);
                return Ok(await localizationService.TranslateAsync(UserId, "reading-list-updated"));
            }
        }
        catch
        {
            await unitOfWork.RollbackAsync(ct);
        }

        return Ok(await localizationService.TranslateAsync(UserId, "nothing-to-do"));
    }


    /// <summary>
    /// Adds all chapters from a list of volumes and chapters to a reading list
    /// </summary>
    /// <param name="dto"></param>
    /// <returns></returns>
    [HttpPost("update-by-multiple")]
    [DisallowRole(PolicyConstants.ReadOnlyRole)]
    public async Task<ActionResult> UpdateListByMultiple(UpdateReadingListByMultipleDto dto)
    {
        var ct = HttpContext.RequestAborted;
        var user = await readingListService.UserHasReadingListAccess(dto.ReadingListId, Username!);
        if (user == null)
        {
            return BadRequest(await localizationService.TranslateAsync(UserId, "reading-list-permission"));
        }
        var readingList = user.ReadingLists.SingleOrDefault(l => l.Id == dto.ReadingListId);
        if (readingList == null) return BadRequest(await localizationService.TranslateAsync(UserId, "reading-list-doesnt-exist"));

        if (!await unitOfWork.UserRepository.HasAccessToAllVolumes(UserId, dto.VolumeIds, ct) ||
            !await unitOfWork.UserRepository.HasAccessToAllChapters(UserId, dto.ChapterIds, ct))
            return BadRequest(await localizationService.TranslateAsync(UserId, "chapter-doesnt-exist"));

        var chapterIds = await unitOfWork.VolumeRepository.GetChapterIdsByVolumeIds(dto.SeriesId, dto.VolumeIds, ct);
        foreach (var chapterId in dto.ChapterIds)
        {
            chapterIds.Add(chapterId);
        }

        // If there are adds, tell tracking this has been modified
        if (await readingListService.AddChaptersToReadingList(chapterIds, readingList))
        {
            unitOfWork.ReadingListRepository.Update(readingList);
        }

        try
        {
            if (unitOfWork.HasChanges())
            {
                await unitOfWork.CommitAsync(ct);
                await compositeCoverService.CreateIfMissingAsync(ImageKind.ReadingListCover, readingList.Id, ct);
                await eventHub.SendMessageAsync(MessageFactory.ReadingListUpdated,
                    MessageFactory.ReadingListUpdatedEvent(readingList.Id), false, ct);
                return Ok(await localizationService.TranslateAsync(UserId, "reading-list-updated"));
            }
        }
        catch
        {
            await unitOfWork.RollbackAsync(ct);
        }

        return Ok(await localizationService.TranslateAsync(UserId, "nothing-to-do"));
    }

    /// <summary>
    /// Adds all chapters from a list of series to a reading list
    /// </summary>
    /// <param name="dto"></param>
    /// <returns></returns>
    [HttpPost("update-by-multiple-series")]
    [DisallowRole(PolicyConstants.ReadOnlyRole)]
    public async Task<ActionResult> UpdateListByMultipleSeries(UpdateReadingListByMultipleSeriesDto dto)
    {
        var ct = HttpContext.RequestAborted;
        var user = await readingListService.UserHasReadingListAccess(dto.ReadingListId, Username!);
        if (user == null)
        {
            return BadRequest(await localizationService.TranslateAsync(UserId, "reading-list-permission"));
        }
        var readingList = user.ReadingLists.SingleOrDefault(l => l.Id == dto.ReadingListId);
        if (readingList == null) return BadRequest(await localizationService.TranslateAsync(UserId, "reading-list-doesnt-exist"));

        if (!await unitOfWork.UserRepository.HasAccessToSeries(UserId, dto.SeriesIds, ct))
            return BadRequest(await localizationService.TranslateAsync(UserId, "series-doesnt-exist"));

        var ids = await unitOfWork.SeriesRepository.GetChapterIdWithSeriesIdForSeriesAsync(dto.SeriesIds.ToArray(), ct);

        foreach (var seriesId in ids.Keys)
        {
            // If there are adds, tell tracking this has been modified
            if (await readingListService.AddChaptersToReadingList(ids[seriesId], readingList))
            {
                unitOfWork.ReadingListRepository.Update(readingList);
            }
        }

        try
        {
            if (unitOfWork.HasChanges())
            {
                await unitOfWork.CommitAsync(ct);
                await compositeCoverService.CreateIfMissingAsync(ImageKind.ReadingListCover, readingList.Id, ct);
                await eventHub.SendMessageAsync(MessageFactory.ReadingListUpdated,
                    MessageFactory.ReadingListUpdatedEvent(readingList.Id), false, ct);
                return Ok(await localizationService.TranslateAsync(UserId, "reading-list-updated"));
            }
        }
        catch
        {
            await unitOfWork.RollbackAsync(ct);
        }

        return Ok(await localizationService.TranslateAsync(UserId, "nothing-to-do"));
    }

    [HttpPost("update-by-volume")]
    [DisallowRole(PolicyConstants.ReadOnlyRole)]
    public async Task<ActionResult> UpdateListByVolume(UpdateReadingListByVolumeDto dto)
    {
        var ct = HttpContext.RequestAborted;
        var user = await readingListService.UserHasReadingListAccess(dto.ReadingListId, Username!);
        if (user == null)
        {
            return BadRequest(await localizationService.TranslateAsync(UserId, "reading-list-permission"));
        }
        var readingList = user.ReadingLists.SingleOrDefault(l => l.Id == dto.ReadingListId);
        if (readingList == null) return BadRequest(await localizationService.TranslateAsync(UserId, "reading-list-doesnt-exist"));

        if (!await unitOfWork.UserRepository.HasAccessToVolume(UserId, dto.VolumeId, ct))
            return BadRequest(await localizationService.TranslateAsync(UserId, "volume-doesnt-exist"));

        var chapterIdsForVolume =
            (await unitOfWork.ChapterRepository.GetChaptersAsync(dto.VolumeId, ct: ct)).Select(c => c.Id).ToList();

        // If there are adds, tell tracking this has been modified
        if (await readingListService.AddChaptersToReadingList(chapterIdsForVolume, readingList))
        {
            unitOfWork.ReadingListRepository.Update(readingList);
        }

        try
        {
            if (unitOfWork.HasChanges())
            {
                await unitOfWork.CommitAsync(ct);
                await compositeCoverService.CreateIfMissingAsync(ImageKind.ReadingListCover, readingList.Id, ct);
                await eventHub.SendMessageAsync(MessageFactory.ReadingListUpdated,
                    MessageFactory.ReadingListUpdatedEvent(readingList.Id), false, ct);
                return Ok(await localizationService.TranslateAsync(UserId, "reading-list-updated"));
            }
        }
        catch
        {
            await unitOfWork.RollbackAsync(ct);
        }

        return Ok(await localizationService.TranslateAsync(UserId, "nothing-to-do"));
    }

    [HttpPost("update-by-chapter")]
    [DisallowRole(PolicyConstants.ReadOnlyRole)]
    public async Task<ActionResult> UpdateListByChapter(UpdateReadingListByChapterDto dto)
    {
        var ct = HttpContext.RequestAborted;
        var user = await readingListService.UserHasReadingListAccess(dto.ReadingListId, Username!);
        if (user == null)
        {
            return BadRequest(await localizationService.TranslateAsync(UserId, "reading-list-permission"));
        }
        var readingList = user.ReadingLists.SingleOrDefault(l => l.Id == dto.ReadingListId);
        if (readingList == null) return BadRequest(await localizationService.TranslateAsync(UserId, "reading-list-doesnt-exist"));

        if (!await unitOfWork.UserRepository.HasAccessToChapter(UserId, dto.ChapterId, ct))
            return BadRequest(await localizationService.TranslateAsync(UserId, "chapter-doesnt-exist"));

        // If there are adds, tell tracking this has been modified
        if (await readingListService.AddChaptersToReadingList(new List<int>() { dto.ChapterId }, readingList))
        {
            unitOfWork.ReadingListRepository.Update(readingList);
        }

        try
        {
            if (unitOfWork.HasChanges())
            {
                await unitOfWork.CommitAsync(ct);
                await compositeCoverService.CreateIfMissingAsync(ImageKind.ReadingListCover, readingList.Id, ct);
                await eventHub.SendMessageAsync(MessageFactory.ReadingListUpdated,
                    MessageFactory.ReadingListUpdatedEvent(readingList.Id), false, ct);
                return Ok(await localizationService.TranslateAsync(UserId, "reading-list-updated"));
            }
        }
        catch
        {
            await unitOfWork.RollbackAsync(ct);
        }

        return Ok(await localizationService.TranslateAsync(UserId, "nothing-to-do"));
    }


    /// <summary>
    /// Returns a list of a given role associated with the reading list
    /// </summary>
    /// <param name="readingListId"></param>
    /// <param name="role">PersonRole</param>
    /// <returns></returns>
    [ReadingListAccess]
    [HttpGet("people")]
    [ResponseCache(CacheProfileName = ResponseCacheProfiles.TenMinute, VaryByQueryKeys = ["readingListId", "role"])]
    public async Task<ActionResult<IEnumerable<PersonDto>>> GetPeopleByRoleForList(int readingListId, PersonRole role)
    {
        var ct = HttpContext.RequestAborted;
        return Ok(await unitOfWork.ReadingListRepository.GetReadingListPeopleAsync(readingListId, UserId, role, ct));
    }

    /// <summary>
    /// Returns all people in given roles for a reading list
    /// </summary>
    /// <param name="readingListId"></param>
    /// <returns></returns>
    [ReadingListAccess]
    [HttpGet("all-people")]
    [ResponseCache(CacheProfileName = ResponseCacheProfiles.TenMinute, VaryByQueryKeys = ["readingListId"])]
    public async Task<ActionResult<IEnumerable<PersonDto>>> GetAllPeopleForList(int readingListId)
    {
        var ct = HttpContext.RequestAborted;
        return Ok(await unitOfWork.ReadingListRepository.GetReadingListAllPeopleAsync(readingListId, UserId, ct));
    }

    /// <summary>
    /// Returns the next chapter within the reading list
    /// </summary>
    /// <param name="currentChapterId"></param>
    /// <param name="readingListId"></param>
    /// <returns>Chapter ID for next item, -1 if nothing exists</returns>
    [ReadingListAccess]
    [HttpGet("next-chapter")]
    public async Task<ActionResult<int>> GetNextChapter(int currentChapterId, int readingListId)
    {
        var ct = HttpContext.RequestAborted;
        var chapterIds = await unitOfWork.ReadingListRepository.GetReadingListChapterIdsAsync(readingListId, UserId, ct);

        var index = chapterIds.IndexOf(currentChapterId);
        if (index < 0) return BadRequest(await localizationService.TranslateAsync(UserId, "chapter-doesnt-exist"));

        return Ok(index + 1 < chapterIds.Count ? chapterIds[index + 1] : -1);
    }

    /// <summary>
    /// Returns the prev chapter within the reading list
    /// </summary>
    /// <param name="currentChapterId"></param>
    /// <param name="readingListId"></param>
    /// <returns>ChapterId for next item, -1 if nothing exists</returns>
    [ReadingListAccess]
    [HttpGet("prev-chapter")]
    public async Task<ActionResult<int>> GetPrevChapter(int currentChapterId, int readingListId)
    {
        var ct = HttpContext.RequestAborted;
        var chapterIds = await unitOfWork.ReadingListRepository.GetReadingListChapterIdsAsync(readingListId, UserId, ct);

        var index = chapterIds.IndexOf(currentChapterId);
        if (index < 0) return BadRequest(await localizationService.TranslateAsync(UserId, "chapter-doesnt-exist"));

        return Ok(index > 0 ? chapterIds[index - 1] : -1);
    }

    /// <summary>
    /// Checks if a reading list exists with the name
    /// </summary>
    /// <param name="name">If empty or null, will return true as that is invalid</param>
    /// <returns></returns>
    [HttpGet("name-exists")]
    [Authorize(Policy = PolicyGroups.AdminPolicy)]
    public async Task<ActionResult<bool>> DoesNameExists(string name)
    {
        var ct = HttpContext.RequestAborted;
        if (string.IsNullOrEmpty(name)) return true;
        return Ok(await unitOfWork.ReadingListRepository.ReadingListExists(name, ct: ct));
    }



    /// <summary>
    /// Promote/UnPromote multiple reading lists in one go. Will only update the authenticated user's reading lists and will only work if the user has promotion role
    /// </summary>
    /// <param name="dto"></param>
    /// <returns></returns>
    [HttpPost("promote-multiple")]
    [DisallowRole(PolicyConstants.ReadOnlyRole)]
    public async Task<ActionResult> PromoteMultipleReadingLists(PromoteReadingListsDto dto)
    {
        var ct = HttpContext.RequestAborted;
        // This needs to take into account owner as I can select other users cards
        var userId = UserId;
        if (!User.IsInRole(PolicyConstants.PromoteRole) && !User.IsInRole(PolicyConstants.AdminRole))
        {
            return BadRequest(await localizationService.TranslateAsync(userId, "permission-denied"));
        }

        var readingLists = await unitOfWork.ReadingListRepository.GetReadingListsByIds(dto.ReadingListIds, ct: ct);

        foreach (var readingList in readingLists)
        {
            if (readingList.AppUserId != userId) continue;
            readingList.Promoted = dto.Promoted;
            unitOfWork.ReadingListRepository.Update(readingList);
        }

        if (!unitOfWork.HasChanges()) return Ok();
        await unitOfWork.CommitAsync(ct);

        return Ok();
    }


    /// <summary>
    /// Delete multiple reading lists in one go
    /// </summary>
    /// <param name="dto"></param>
    /// <returns></returns>
    [HttpPost("delete-multiple")]
    public async Task<ActionResult> DeleteMultipleReadingLists(DeleteReadingListsDto dto)
    {
        var ct = HttpContext.RequestAborted;
        // This needs to take into account owner as I can select other users cards
        var user = await unitOfWork.UserRepository.GetUserByIdAsync(UserId, AppUserIncludes.ReadingLists, ct);
        if (user == null) return Unauthorized();

        user.ReadingLists = user.ReadingLists.Where(uc => !dto.ReadingListIds.Contains(uc.Id)).ToList();
        unitOfWork.UserRepository.Update(user);


        if (!unitOfWork.HasChanges()) return Ok();
        await unitOfWork.CommitAsync(ct);

        return Ok();
    }

    /// <summary>
    /// Returns random information about a Reading List
    /// </summary>
    /// <param name="readingListId"></param>
    /// <returns></returns>
    [HttpGet("info")]
    [ReadingListAccess]
    [ResponseCache(CacheProfileName = ResponseCacheProfiles.Hour, VaryByQueryKeys = ["readingListId"])]
    public async Task<ActionResult<ReadingListInfoDto?>> GetReadingListInfo(int readingListId)
    {
        var ct = HttpContext.RequestAborted;
        var result = await unitOfWork.ReadingListRepository.GetReadingListInfoAsync(readingListId, UserId, ct);

        if (result == null) return Ok(null);

        var timeEstimate = ReaderService.GetTimeEstimate(result.WordCount, result.Pages, result.IsAllEpub);

        result.MinHoursToRead = timeEstimate.MinHours;
        result.AvgHoursToRead = timeEstimate.AvgHours;
        result.MaxHoursToRead = timeEstimate.MaxHours;

        return Ok(result);
    }

    /// <summary>
    /// Export a Reading List to CBL format
    /// </summary>
    /// <param name="readingListId"></param>
    /// <param name="asV2"></param>
    /// <returns></returns>
    [ReadingListAccess]
    [HttpPost("export-as-cbl")]
    public async Task<ActionResult> ExportAsCbl([FromQuery] int readingListId, [FromQuery] bool asV2 = false)
    {
        var ct = HttpContext.RequestAborted;
        var filepath = await cblExportService.ExportReadingList(readingListId, UserId,  asV2);
        if (string.IsNullOrEmpty(filepath)) return BadRequest(await localizationService.TranslateAsync(UserId, "cbl-export-failed"));

        var contentType = asV2 ? "application/json" : "application/xml";
        return PhysicalFile(filepath, contentType, Path.GetFileName(filepath));
    }

    /// <summary>
    /// Regenerates the cover image for a reading list, you must own the given reading list to do this
    /// </summary>
    /// <param name="readingListId"></param>
    /// <returns></returns>
    [HttpPost("regenerate-cover")]
    [ReadingListAccess(allowPromoted: false)]
    [DisallowRole(PolicyConstants.ReadOnlyRole)]
    public ActionResult RegenerateCover([FromQuery] int readingListId)
    {
        BackgroundJob.Enqueue(() => compositeCoverService.RefreshAsync(ImageKind.ReadingListCover, readingListId, true, CancellationToken.None));

        return Ok();
    }
}
