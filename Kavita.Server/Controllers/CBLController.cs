using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Kavita.API.Database;
using Kavita.API.Repositories;
using Kavita.API.Services;
using Kavita.API.Services.ReadingLists;
using Kavita.Common;
using Kavita.Common.Extensions;
using Kavita.Common.Helpers;
using Kavita.Database;
using Kavita.Models.Constants;
using Kavita.Models.DTOs.ReadingLists.CBL;
using Kavita.Models.Entities.Enums.ReadingList;
using Kavita.Models.Entities.ReadingLists;
using Kavita.Server.Attributes;
using Flurl.Http;
using Kavita.Services;
using Kavita.Models.DTOs.ReadingLists.CBL.Import;
using Kavita.Models.DTOs.ReadingLists.CBL.RemapRules;
using Kavita.Models.DTOs.Uploads;
using AutoMapper;
using Hangfire;
using Kavita.Models.DTOs.SignalR;
using Kavita.Services.ReadingLists;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Kavita.Server.Controllers;

/// <summary>
/// Responsible for the CBL import flow
/// </summary>
public class CblController(IReadingListService readingListService, IDirectoryService directoryService,
    ICblGithubService cblGithubService, DataContext dataContext, ICblImportService cblImporterService,
    IUnitOfWork unitOfWork, IMapper mapper, ILocalizationService localizationService,
    IUrlValidationService urlValidationService) : BaseApiController
{

    /// <summary>
    /// Enqueues the Reading List to be synced on a background thread. UI will be informed from <see cref="MessageFactory.ReadingListUpdated"/> event
    /// </summary>
    /// <param name="readingListId"></param>
    /// <param name="force">Ignore Hash and force sync flow</param>
    /// <returns></returns>
    [HttpPost("sync")]
    [DisallowRole(PolicyConstants.ReadOnlyRole)]
    [ReadingListAccess]
    public ActionResult SyncReadingList([FromQuery] int readingListId, bool force = false)
    {
        BackgroundJob.Enqueue(() => cblImporterService.SyncReadingListAsync(UserId, readingListId, force));
        return Ok();
    }

    /// <summary>
    /// Saves an uploaded CBL file to disk without importing. Returns the saved file info.
    /// </summary>
    [HttpPost("file-import")]
    [DisallowRole(PolicyConstants.ReadOnlyRole)]
    public async Task<ActionResult<CblSavedFileDto>> SaveCblFromFile(IFormFile cblFile)
    {
        var userId = UserId;
        var filename = cblFile.FileName;

        var invalidFileName = await ValidateCblFileNameAsync(filename);
        if (invalidFileName != null) return invalidFileName;

        await SaveCblFile(cblFile, userId, filename);

        return Ok(new CblSavedFileDto
        {
            Name = filename,
            FileName = filename,
            Provider = ReadingListProvider.File
        });
    }

    /// <summary>
    /// Downloads a CBL file from a URL and saves it to disk without importing.
    /// </summary>
    [HttpPost("upload-cbl-file")]
    [DisallowRole(PolicyConstants.ReadOnlyRole)]
    public async Task<ActionResult<CblSavedFileDto>> SaveCblFromUrl(UploadUrlDto dto)
    {
        var ct = HttpContext.RequestAborted;
        try
        {
            await urlValidationService.ValidateUrlAsync(dto.Url);
        }
        catch (Exception ex)
        {
            return BadRequest(ex.Message);
        }

        var filename = dto.Url.UrlFilePath().SanitizeFileName();

        var invalidFileName = await ValidateCblFileNameAsync(filename);
        if (invalidFileName != null) return invalidFileName;

        var dir = GetCblManagerFolder(UserId);
        Directory.CreateDirectory(dir);

        try
        {
            await FlurlConfiguration.DownloadToFileAsync(dto.Url, Path.Join(dir, filename), ControllerConstants.MaxUploadSizeBytes, ct);
        }
        catch (Exception ex) when (ex is FlurlHttpException or KavitaException)
        {
            return BadRequest(await localizationService.TranslateAsync("cbl-import-download-from-url"));
        }

        return Ok(new CblSavedFileDto
        {
            Name = filename,
            FileName = filename,
            Provider = ReadingListProvider.Url,
            DownloadUrl = dto.Url
        });
    }

    private async Task<ActionResult?> ValidateCblFileNameAsync(string filename)
    {
        var ext = Path.GetExtension(filename);
        var isCblFile = ext.Equals(".cbl", StringComparison.OrdinalIgnoreCase) || ext.Equals(".json", StringComparison.OrdinalIgnoreCase);

        if (!isCblFile || !IsPathWithinDirectory(GetCblManagerFolder(UserId), filename))
        {
            return BadRequest(await localizationService.TranslateAsync("cbl-import-validation-types"));
        }

        return null;
    }


    /// <summary>
    /// Downloads selected CBL files from the GitHub repo and saves them to disk without importing.
    /// </summary>
    [HttpPost("repo-import")]
    [DisallowRole(PolicyConstants.ReadOnlyRole)]
    public async Task<ActionResult<IList<CblSavedFileDto>>> SaveCblFromRepo([FromBody] CblRepoImportRequestDto request)
    {
        var ct = HttpContext.RequestAborted;
        var userId = UserId;
        var savedFiles = new List<CblSavedFileDto>();

        foreach (var item in request.Items)
        {
            CblRepoItemDto file;
            string content;
            try
            {
                file = await cblGithubService.GetFile(item.Path);

                var invalidFileName = await ValidateCblFileNameAsync(file.Name);
                if (invalidFileName != null) return invalidFileName;

                content = await cblGithubService.GetFileContent(file.Path);
            }
            catch (KavitaException ex)
            {
                return BadRequest(await localizationService.TranslateAsync(userId, ex.Message, item.Path));
            }

            SaveCblFileFromContent(content, userId, file.Name);

            savedFiles.Add(new CblSavedFileDto
            {
                Name = file.Name,
                FileName = file.Name,
                Provider = ReadingListProvider.Url,
                RepoPath = file.Path,
                DownloadUrl = file.DownloadUrl,
                Sha = file.Sha
            });
        }

        return Ok(savedFiles);
    }

    /// <summary>
    /// Validates an already-saved CBL file on disk. Called by the import modal after remap rule changes.
    /// </summary>
    [HttpPost("re-validate")]
    [DisallowRole(PolicyConstants.ReadOnlyRole)]
    public async Task<ActionResult<CblImportSummaryDto>> ReValidate([FromBody] CblReValidateRequestDto dto)
    {
        var ct = HttpContext.RequestAborted;
        var userId = UserId;
        if (!IsPathWithinDirectory(GetCblManagerFolder(userId), dto.FileName)) return BadRequest(await localizationService.TranslateAsync("invalid-filename"));

        var fullPath = Path.Join(GetCblManagerFolder(userId), dto.FileName);

        if (!System.IO.File.Exists(fullPath))
        {
            return BadRequest(await localizationService.TranslateAsync("file-doesnt-exist"));
        }

        var summary = await cblImporterService.ValidateList(userId, fullPath, dto.Provider, dto.RepoPath, dto.DownloadUrl);
        summary.FileName = dto.FileName;
        return Ok(summary);
    }

    /// <summary>
    /// Finalizes the import of a saved CBL file with user decisions
    /// </summary>
    [HttpPost("finalize-import")]
    [DisallowRole(PolicyConstants.ReadOnlyRole)]
    public async Task<ActionResult<CblImportSummaryDto>> FinalizeImport([FromBody] CblFinalizeRequestDto dto)
    {
        var ct = HttpContext.RequestAborted;
        var userId = UserId;
        if (!IsPathWithinDirectory(GetCblManagerFolder(userId), dto.FileName)) return BadRequest(await localizationService.TranslateAsync("invalid-filename"));

        var fullPath = Path.Join(GetCblManagerFolder(userId), dto.FileName);

        if (!System.IO.File.Exists(fullPath))
        {
            return BadRequest(await localizationService.TranslateAsync("file-doesnt-exist"));
        }

        try
        {
            var summary = await cblImporterService.UpsertReadingList(
                userId, fullPath, dto.Decisions, dto.Promote, dto.Provider, dto.RepoPath, dto.DownloadUrl);
            summary.FileName = dto.FileName;


            // Set provider and sync tracking fields
            if (dto.Provider != ReadingListProvider.None)
            {
                var readingList = await unitOfWork.ReadingListRepository
                    .GetReadingListByIdAsync(summary.ReadingListId, ct: ct);

                if (readingList != null)
                {
                    readingList.Provider = dto.Provider;

                    // Repo-specific sync tracking
                    if (!string.IsNullOrEmpty(dto.RepoPath))
                    {
                        readingList.SourcePath = dto.RepoPath;
                        readingList.DownloadUrl = dto.DownloadUrl;
                        readingList.ShaHash = dto.Sha;
                        readingList.LastSyncedUtc = DateTime.UtcNow;
                        readingList.LastSyncCheckUtc = DateTime.UtcNow;
                    }
                    else if (dto.Provider == ReadingListProvider.File && string.IsNullOrEmpty(readingList.SourcePath))
                    {
                        // Allow syncing on re-upload when name changes
                        readingList.SourcePath = Path.GetFileName(dto.FileName);
                    }
                    else if (!string.IsNullOrEmpty(dto.DownloadUrl))
                    {
                        // URL-only import — compute SHA from file content for change detection
                        var fileContent = await directoryService.FileSystem.File.ReadAllTextAsync(fullPath, ct);
                        readingList.DownloadUrl = dto.DownloadUrl;
                        readingList.ShaHash = FileService.ComputeSha256(fileContent);
                        readingList.LastSyncedUtc = DateTime.UtcNow;
                        readingList.LastSyncCheckUtc = DateTime.UtcNow;
                    }

                    await readingListService.CalculateReadingListAgeRating(readingList);
                    if (CblImportService.ShouldCalcReleaseDatesFromIssues(readingList))
                    {
                        await readingListService.CalculateStartAndEndDates(readingList);
                    }


                    await unitOfWork.CommitAsync(ct);
                }
            }

            return Ok(summary);
        }
        finally
        {
            if (System.IO.File.Exists(fullPath))
            {
                System.IO.File.Delete(fullPath);
            }
        }
    }

    /// <summary>
    /// Returns all remap rules accessible to the current user (own rules + global/admin rules).
    /// </summary>
    [HttpGet("remap-rules")]
    public async Task<ActionResult<IList<RemapRuleDto>>> GetRemapRules()
    {
        var ct = HttpContext.RequestAborted;
        var rules = await unitOfWork.RemapRuleRepository.GetRuleDtosForUserAsync(UserId, ct);
        return Ok(mapper.Map<IList<RemapRuleDto>>(rules));
    }

    /// <summary>
    /// Returns all rules across all users
    /// </summary>
    [Authorize(Policy = PolicyGroups.AdminPolicy)]
    [HttpGet("remap-rules/all")]
    public async Task<ActionResult<IList<RemapRuleDto>>> GetAllRemapRules()
    {
        var ct = HttpContext.RequestAborted;
        return Ok(await unitOfWork.RemapRuleRepository.GetAllRuleDtosAsync(ct));
    }

    /// <summary>
    /// Creates a new remap rule, or updates an existing one if a rule with the same
    /// CBL matching key (normalized name + volume + number) already exists for this user.
    /// When no explicit VolumeId is provided, attempts to auto-resolve a matching volume
    /// on the target series from the CBL volume string.
    /// </summary>
    [HttpPost("remap-rules")]
    [DisallowRole(PolicyConstants.ReadOnlyRole)]
    public async Task<ActionResult<RemapRuleDto>> CreateRemapRule([FromBody] CreateRemapRuleDto dto)
    {
        var ct = HttpContext.RequestAborted;
        if (!await IsAccessibleRemapTarget(dto.SeriesId, dto.VolumeId, dto.ChapterId, ct))
            return BadRequest(await localizationService.TranslateAsync(UserId, "series-doesnt-exist"));

        var series = await unitOfWork.SeriesRepository.GetSeriesByIdAsync(dto.SeriesId, ct: ct);
        if (series == null) return BadRequest(await localizationService.TranslateAsync(UserId, "series-doesnt-exist"));

        var normalizedName = dto.CblSeriesName.ToNormalized();

        // Auto-resolve VolumeId when the caller didn't provide one and there's a CBL volume string
        var volumeId = dto.VolumeId;
        if (volumeId == null && dto.ChapterId == null && !string.IsNullOrEmpty(dto.CblVolume) && series.Volumes != null)
        {
            var realVolumes = series.Volumes
                .Where(v => v.MinNumber is not (ParserConstants.LooseLeafVolumeNumber or ParserConstants.SpecialVolumeNumber))
                .ToList();

            if (realVolumes.Count > 0)
            {
                var matched = realVolumes.FirstOrDefault(v =>
                    v.Name.Equals(dto.CblVolume, StringComparison.OrdinalIgnoreCase)
                    || v.LookupName.Equals(dto.CblVolume, StringComparison.OrdinalIgnoreCase));
                volumeId = matched?.Id;
            }
        }

        // Check for an existing rule with the same CBL matching key for this user
        var existing = await unitOfWork.RemapRuleRepository.GetExactRuleAsync(normalizedName, dto.CblVolume, dto.CblNumber, UserId, ct);

        if (existing != null)
        {
            existing.SeriesId = dto.SeriesId;
            existing.VolumeId = volumeId;
            existing.ChapterId = dto.ChapterId;
            existing.CblSeriesName = dto.CblSeriesName;
            existing.SeriesNameAtMapping = series.Name;
            existing.CreatedUtc = DateTime.UtcNow;
        }
        else
        {
            existing = new ReadingListRemapRule
            {
                NormalizedCblSeriesName = normalizedName,
                CblSeriesName = dto.CblSeriesName,
                SeriesId = dto.SeriesId,
                CblVolume = dto.CblVolume,
                CblNumber = dto.CblNumber,
                VolumeId = volumeId,
                ChapterId = dto.ChapterId,
                SeriesNameAtMapping = series.Name,
                AppUserId = UserId,
                IsGlobal = false,
                CreatedUtc = DateTime.UtcNow
            };
            unitOfWork.RemapRuleRepository.Add(existing);
        }

        await unitOfWork.CommitAsync(ct);

        var resultDto = await unitOfWork.RemapRuleRepository.GetDtoByIdAsync(existing.Id, ct);
        return Ok(resultDto);
    }

    /// <summary>
    /// Promotes a remap rule to global scope. Admin-only.
    /// </summary>
    [Authorize(Policy = PolicyGroups.AdminPolicy)]
    [DisallowRole(PolicyConstants.ReadOnlyRole)]
    [HttpPost("remap-rules/{id}/promote")]
    public async Task<ActionResult<RemapRuleDto>> PromoteRemapRule(int id)
    {
        var ct = HttpContext.RequestAborted;
        var rule = await unitOfWork.RemapRuleRepository.GetByIdAsync(id, ct);
        if (rule == null) return NotFound();

        rule.IsGlobal = true;
        await unitOfWork.CommitAsync(ct);

        return Ok(await unitOfWork.RemapRuleRepository.GetDtoByIdAsync(id, ct));
    }

    /// <summary>
    /// Demotes a global remap rule back to user-scoped. Admin-only.
    /// </summary>
    [Authorize(Policy = PolicyGroups.AdminPolicy)]
    [DisallowRole(PolicyConstants.ReadOnlyRole)]
    [HttpPost("remap-rules/{id}/demote")]
    public async Task<ActionResult<RemapRuleDto>> DemoteRemapRule(int id)
    {
        var ct = HttpContext.RequestAborted;
        var rule = await unitOfWork.RemapRuleRepository.GetByIdAsync(id, ct);
        if (rule == null) return NotFound();

        rule.IsGlobal = false;
        await unitOfWork.CommitAsync(ct);

        return Ok(await unitOfWork.RemapRuleRepository.GetDtoByIdAsync(id, ct));
    }

    /// <summary>
    /// Updates a remap rule with issue-level detail (volume/chapter).
    /// </summary>
    [HttpPost("remap-rules/{id}")]
    [DisallowRole(PolicyConstants.ReadOnlyRole)]
    public async Task<ActionResult<RemapRuleDto>> UpdateRemapRule(int id, [FromBody] UpdateRemapRuleDto dto)
    {
        var ct = HttpContext.RequestAborted;
        var rule = await unitOfWork.RemapRuleRepository.GetByIdAsync(id, ct);
        if (rule == null) return NotFound();
        if (rule.AppUserId != UserId) return Forbid();

        if (!await IsAccessibleRemapTarget(dto.SeriesId ?? rule.SeriesId, dto.VolumeId, dto.ChapterId, ct))
            return BadRequest(await localizationService.TranslateAsync(UserId, "series-doesnt-exist"));

        if (dto.SeriesId.HasValue && dto.SeriesId.Value != rule.SeriesId)
        {
            var series = await unitOfWork.SeriesRepository.GetSeriesByIdAsync(dto.SeriesId.Value, ct: ct);
            if (series == null) return BadRequest(await localizationService.TranslateAsync(UserId, "series-doesnt-exist"));

            rule.SeriesId = dto.SeriesId.Value;
            rule.SeriesNameAtMapping = series.Name;

            if (!string.IsNullOrEmpty(dto.CblSeriesName))
            {
                rule.CblSeriesName = dto.CblSeriesName;
                rule.NormalizedCblSeriesName = dto.CblSeriesName.ToNormalized();
            }

            // Auto-resolve VolumeId when not explicitly provided
            if (dto.VolumeId == null && dto.ChapterId == null && !string.IsNullOrEmpty(dto.CblVolume) && series.Volumes != null)
            {
                var realVolumes = series.Volumes
                    .Where(v => v.MinNumber is not (ParserConstants.LooseLeafVolumeNumber or ParserConstants.SpecialVolumeNumber))
                    .ToList();

                if (realVolumes.Count > 0)
                {
                    var matched = realVolumes.FirstOrDefault(v =>
                        v.Name.Equals(dto.CblVolume, StringComparison.OrdinalIgnoreCase)
                        || v.LookupName.Equals(dto.CblVolume, StringComparison.OrdinalIgnoreCase));
                    dto.VolumeId = matched?.Id;
                }
            }
        }

        rule.VolumeId = dto.VolumeId;
        rule.ChapterId = dto.ChapterId;
        rule.CblVolume = dto.CblVolume;
        rule.CblNumber = dto.CblNumber;
        if (!string.IsNullOrEmpty(dto.CblSeriesName))
        {
            rule.CblSeriesName = dto.CblSeriesName;
        }

        await unitOfWork.CommitAsync(ct);

        return Ok(await unitOfWork.RemapRuleRepository.GetDtoByIdAsync(id, ct));
    }

    /// <summary>
    /// Deletes a remap rule. Users can only delete their own rules.
    /// </summary>
    [HttpDelete("remap-rules/{id}")]
    [DisallowRole(PolicyConstants.ReadOnlyRole)]
    public async Task<ActionResult> DeleteRemapRule(int id)
    {
        var ct = HttpContext.RequestAborted;
        var rule = await unitOfWork.RemapRuleRepository.GetByIdAsync(id, ct);
        if (rule == null) return NotFound();
        if (rule.AppUserId != UserId) return Forbid();

        unitOfWork.RemapRuleRepository.Remove(rule);
        await unitOfWork.CommitAsync(ct);

        return Ok();
    }

    /// <summary>
    /// Provides the browse CBL Repo interface. Requires Download role.
    /// </summary>
    /// <param name="path"></param>
    /// <returns></returns>
    [HttpGet("browse")]
    [DisallowRole(PolicyConstants.ReadOnlyRole)]
    public async Task<ActionResult<CblRepoBrowseResultDto>> BrowseCblRepo([FromQuery] string path = "")
    {
        var ct = HttpContext.RequestAborted;
        if (path.Contains("..") || path.Contains("http://")) return BadRequest();

        CblRepoBrowseResultDto result;
        try
        {
            result = await cblGithubService.BrowseRepo(path);
        }
        catch (KavitaException ex)
        {
            return BadRequest(await localizationService.TranslateAsync(UserId, ex.Message, path));
        }

        var syncedPaths = await dataContext.ReadingList
            .Where(rl => rl.AppUserId == UserId
                         && rl.Provider == ReadingListProvider.Url
                         && rl.SourcePath != null)
            .Select(rl => new { rl.SourcePath, rl.Id })
            .ToDictionaryAsync(x => x.SourcePath!, x => x.Id, cancellationToken: ct);

        foreach (var item in result.Items.Where(i => !i.IsDirectory))
        {
            if (syncedPaths.TryGetValue(item.Path, out var readingListId))
            {
                item.ExistingReadingListId = readingListId;
            }
        }

        return Ok(result);
    }

    private async Task SaveCblFile(IFormFile file, int userId, string filename)
    {
        var dir = GetCblManagerFolder(userId);
        Directory.CreateDirectory(dir);
        var outputFile = Path.Join(dir, filename);
        await using var stream = System.IO.File.Create(outputFile);
        await file.CopyToAsync(stream);
        stream.Close();
    }

    private void SaveCblFileFromContent(string content, int userId, string filename)
    {
        var dir = GetCblManagerFolder(userId);
        Directory.CreateDirectory(dir);
        var outputFile = Path.Join(dir, filename);
        System.IO.File.WriteAllText(outputFile, content);
    }

    private string GetCblManagerFolder(int userId)
    {
        return Path.Join(directoryService.TempDirectory, $"{userId}", "cbl-manager-download");
    }

    private async Task<bool> IsAccessibleRemapTarget(int seriesId, int? volumeId, int? chapterId, CancellationToken ct)
    {
        if (!await unitOfWork.UserRepository.HasAccessToSeries(UserId, seriesId, ct)) return false;

        if (volumeId.HasValue)
        {
            var volume = await unitOfWork.VolumeRepository.GetVolumeByIdAsync(volumeId.Value, VolumeIncludes.None, ct);
            if (volume?.SeriesId != seriesId) return false;
        }

        if (chapterId.HasValue && await unitOfWork.ChapterRepository.GetSeriesIdForChapter(chapterId.Value, ct) != seriesId)
            return false;

        return true;
    }
}
