using AlephMapper;
using Kavita.Models.DTOs;
using Kavita.Models.Entities;
using System.Linq;

namespace Kavita.Models.Mappers;

public static partial class VolumeMapper
{
    [Projectable]
    public static VolumeDto ToDto(Volume source, int userId) => new()
    {
        Id = source.Id,
        MinNumber = source.MinNumber,
        MaxNumber = source.MaxNumber,
        Name = source.Name,
        Number = (int)source.MinNumber,
        Pages = source.Pages,
        LastModifiedUtc = source.LastModifiedUtc,
        CreatedUtc = source.CreatedUtc,
        Created = source.Created,
        LastModified = source.LastModified,
        SeriesId = source.SeriesId,
        Chapters = source.Chapters
            .OrderBy(chapter => chapter.SortOrder)
            .Select(chapter => ChapterMapper.ToDto(chapter, userId))
            .ToList(),
        MinHoursToRead = source.MinHoursToRead,
        MaxHoursToRead = source.MaxHoursToRead,
        AvgHoursToRead = source.AvgHoursToRead,
        WordCount = source.WordCount,
        CoverImageLocked = source.CoverImageLocked,
        AniListId = source.AniListId,
        MalId = source.MalId,
        HardcoverId = source.HardcoverId,
        MetronId = source.MetronId,
        ComicVineId = source.ComicVineId,
        MangaBakaId = source.MangaBakaId,
        CbrId = source.CbrId,
        PagesRead = source.Chapters
            .SelectMany(c => c.UserProgress)
            .Where(p => p.AppUserId == userId)
            .Sum(p => (int?)p.PagesRead) ?? 0,
        HasCoverImage = source.CoverImageFileId != null
    };
}
