using AlephMapper;
using Kavita.Models.DTOs.Progress;
using Kavita.Models.DTOs.Reader;
using Kavita.Models.Entities.Progress;
using Kavita.Models.Entities.User;
using System;
using System.Linq;

namespace Kavita.Models.Mappers;

public static partial class ReadingMapper
{
    [Projectable]
    public static ProgressDto ToProgressDto(AppUserProgress source) => new()
    {
        BookScrollId = source.BookScrollId,
        ChapterId = source.ChapterId,
        KoboSpan = source.KoboSpan,
        LastModifiedUtc = source.LastModifiedUtc,
        LibraryId = source.LibraryId,
        PageNum = source.PagesRead,
        SeriesId = source.SeriesId,
        VolumeId = source.Chapter.VolumeId,
    };

    [Projectable]
    public static PersonalToCDto ToPersonalToCDto(AppUserTableOfContent source) => new()
    {
        Id = source.Id,
        BookScrollId = source.BookScrollId,
        ChapterId = source.ChapterId,
        ChapterTitle = source.ChapterTitle,
        PageNumber = source.PageNumber,
        SelectedText = source.SelectedText,
        Title = source.Title,
    };

    private static ReadingActivityDataDto ToActivityDto(AppUserReadingSessionActivityData source) => new()
    {
        ChapterId = source.ChapterId,
        ChapterTitle = source.Chapter.TitleName ?? string.Empty,
        ClientInfo = source.ClientInfo?.ToClientInfoDto(),
        EndPage = source.EndPage,
        EndTimeUtc = source.EndTimeUtc,
        LibraryId = source.LibraryId,
        LibraryName = source.Library.Name ?? string.Empty,
        PagesRead = source.PagesRead,
        SeriesId = source.SeriesId,
        SeriesName = source.Series.Name ?? string.Empty,
        StartPage = source.StartPage,
        StartTimeUtc = source.StartTimeUtc,
        TotalPages = source.TotalPages,
        TotalWords = Convert.ToInt32(source.TotalWords),
        VolumeId = source.VolumeId,
        WordsRead = source.WordsRead,
    };

    [Projectable(NullConditionalRewrite = NullConditionalRewrite.Rewrite)]
    public static ReadingSessionDto ToSessionDto(AppUserReadingSession source) => new()
    {
        Id = source.Id,
        ActivityData = source.ActivityData
            .OrderByDescending(activity => activity.EndTimeUtc)
            .Select(ToActivityDto)
            .ToList(),
        EndTimeUtc = source.EndTimeUtc,
        IsActive = source.IsActive,
        StartTimeUtc = source.StartTimeUtc,
        UserId = source.AppUserId,
        Username = source.AppUser.UserName
    };
}
