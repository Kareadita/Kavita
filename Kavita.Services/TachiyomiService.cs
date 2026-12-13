using System;
using System.Threading.Tasks;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading;
using AutoMapper;
using Hangfire;
using Kavita.API.Database;
using Kavita.API.Services;
using Kavita.API.Services.Reading;
using Kavita.Models.DTOs;
using Kavita.Models.Entities;
using Kavita.Models.Entities.Progress;
using Kavita.Models.Entities.User;
using Kavita.Services.Extensions;
using Microsoft.Extensions.Logging;

namespace Kavita.Services;

/// <summary>
/// All APIs are for Tachiyomi extension and app. They have hacks for our implementation and should not be used for any
/// other purposes.
/// </summary>
public class TachiyomiService(
    IUnitOfWork unitOfWork,
    IMapper mapper,
    ILogger<TachiyomiService> logger,
    IReaderService readerService)
    : ITachiyomiService
{
    private static readonly CultureInfo EnglishCulture = CultureInfo.CreateSpecificCulture("en-US");

    public async Task<TachiyomiChapterDto?> GetLatestChapter(int seriesId, int userId, CancellationToken ct = default)
    {
        var chapters = await unitOfWork.ChapterRepository.GetReadingOrderAsync(seriesId, userId, ct);

        // Mihon posts this number back to mark-chapter-until-as-read, so an unread chapter before it would become read
        var lastRead = chapters
            .Where(c => !c.IsSpecial)
            .TakeWhile(c => c.PagesRead >= c.Pages)
            .LastOrDefault();

        // Null is sent as 204 (no content), which the app takes as nothing read
        if (lastRead == null) return null;

        var chapter = (await unitOfWork.ChapterRepository.GetChapterDtoAsync(lastRead.Id, userId, ct))!;

        var volumeWithProgress = (await unitOfWork.VolumeRepository.GetVolumeDtoAsync(chapter.VolumeId, userId, ct))!;
        // We only encode for single-file volumes
        if (!volumeWithProgress.IsLooseLeaf() && volumeWithProgress.Chapters.Count == 1)
        {
            // The progress is on a volume, encode it as a fake chapterDTO
            return CreateTachiyomiChapterDto(volumeWithProgress.MinNumber);
        }

        // Progress is just on a chapter, return as is
        return mapper.Map<TachiyomiChapterDto>(chapter);
    }

    private static TachiyomiChapterDto CreateTachiyomiChapterDto(float number)
    {
        return new TachiyomiChapterDto()
        {
            // Use R to ensure that localization of underlying system doesn't affect the stringification
            // https://docs.microsoft.com/en-us/globalization/locale/number-formatting-in-dotnet-framework
            Number = (number / 10_000f).ToString("R", EnglishCulture),
            Files = new List<MangaFileDto>()
        };
    }

    public async Task<bool> MarkChaptersUntilAsRead(AppUser user, int seriesId, float chapterNumber, bool generateReadingSessions,
        CancellationToken ct = default)
    {

        logger.LogDebug("Marking chapters until {ChapterNumber} for series {SeriesId} for user {UserId}",
            chapterNumber, seriesId, user.Id);

        var chapters = chapterNumber switch
        {
            // When Tachiyomi sync's progress, if there is no current progress in Tachiyomi, 0.0f is sent.
            // Due to the encoding for volumes, this marks all chapters in volume 0 (loose chapters) as read.
            // Hence we catch and return early, so we ignore the request.
            0.0f => [],
            // This is a hack to track volume number. We need to map it back by x10,000
            // Rounded as 0.0007f * 10,000 is just under 7. Two decimals keep volumes like 1.5
            < 1.0f => await GetChaptersUntilVolume(seriesId, MathF.Round(chapterNumber * 10_000, 2)),
            _ => await GetChaptersUntilChapter(seriesId, chapterNumber)
        };

        if (chapters.Count == 0) return true;

        var chapterIds = chapters.Select(c => c.Id).ToList();

        var progressDictionary = await unitOfWork.AppUserProgressRepository
            .GetUserProgressForChaptersByChapters(user.Id, seriesId, chapterIds, ct);

        // Mihon posts on every refresh, and marking a read chapter again counts as another read
        chapters = chapters.Where(c => progressDictionary.GetValueOrDefault(c.Id) < c.Pages).ToList();
        if (chapters.Count == 0) return true;

        await readerService.MarkChaptersAsRead(user, seriesId, chapters, ct);

        if (generateReadingSessions)
        {
            BackgroundJob.Enqueue<IReadingSessionService>(s
                => s.GenerateReadingSessionForChapters(user.Id, seriesId, progressDictionary, CancellationToken.None));
        }

        try {
            if (!unitOfWork.HasChanges()) return true;
            if (await unitOfWork.CommitAsync(ct)) return true;
        } catch (Exception ex) {
            logger.LogError(ex, "There was an error saving progress from tachiyomi");
            await unitOfWork.RollbackAsync(ct);
        }
        return false;
    }

    private async Task<List<Chapter>> GetChaptersUntilVolume(int seriesId, float volumeNumber)
    {
        var volumes = await unitOfWork.VolumeRepository.GetVolumesForSeriesIdsAsync([seriesId], true);

        return volumes
            .Where(v => v.MinNumber <= volumeNumber && v.MinNumber > 0)
            .OrderBy(v => v.MinNumber)
            .SelectMany(v => v.Chapters)
            .ToList();
    }

    private async Task<List<Chapter>> GetChaptersUntilChapter(int seriesId, float chapterNumber)
    {
        var volumes = await unitOfWork.VolumeRepository.GetVolumesForSeriesIdsAsync([seriesId], true);

        return volumes
            .OrderBy(v => v.MinNumber)
            .SelectMany(v => v.Chapters)
            .Where(c => !c.IsSpecial && c.MaxNumber <= chapterNumber)
            .OrderBy(c => c.MinNumber)
            .ToList();
    }


}
