using AlephMapper;
using Kavita.Models.DTOs.Annotations;
using Kavita.Models.DTOs.Reader;
using Kavita.Models.Entities.User;
using System.Collections.Generic;

namespace Kavita.Models.Mappers;

public static partial class AnnotationMapper
{
    [Projectable]
    public static AnnotationDto ToDto(AppUserAnnotation source) => new()
    {
        Id = source.Id,
        AgeRating = source.Series.Metadata.AgeRating,
        ChapterId = source.ChapterId,
        ChapterTitle = source.ChapterTitle,
        Comment = source.Comment,
        CommentHtml = source.CommentHtml,
        CommentPlainText = source.CommentPlainText,
        ContainsSpoiler = source.ContainsSpoiler,
        Context = source.Context,
        CreatedUtc = source.CreatedUtc,
        EndingXPath = source.EndingXPath,
        HighlightCount = source.HighlightCount,
        LastModifiedUtc = source.LastModifiedUtc,
        LibraryId = source.LibraryId,
        LibraryName = source.Library.Name,
        Likes = source.Likes ?? new List<int>(),
        OwnerUserId = source.AppUserId,
        OwnerUsername = source.AppUser.UserName,
        PageNumber = source.PageNumber,
        SelectedSlotIndex = source.SelectedSlotIndex,
        SelectedText = source.SelectedText,
        SeriesId = source.SeriesId,
        SeriesName = source.Series.Name,
        VolumeId = source.VolumeId,
        XPath = source.XPath
    };

    [Projectable]
    public static FullAnnotationDto ToFullDto(AppUserAnnotation source) => new()
    {
        Id = source.Id,
        ChapterId = source.ChapterId,
        ChapterTitle = source.ChapterTitle,
        Comment = source.Comment,
        CommentHtml = source.CommentHtml,
        CommentPlainText = source.CommentPlainText,
        ContainsSpoiler = source.ContainsSpoiler,
        Context = source.Context,
        CreatedUtc = source.CreatedUtc,
        LastModifiedUtc = source.LastModifiedUtc,
        LibraryId = source.LibraryId,
        LibraryName = source.Library.Name,
        PageNumber = source.PageNumber,
        SelectedSlotIndex = source.SelectedSlotIndex,
        SelectedText = source.SelectedText,
        SeriesId = source.SeriesId,
        SeriesName = source.Series.Name,
        UserId = source.AppUserId,
        VolumeId = source.VolumeId,
        VolumeName = source.Chapter.Volume.Name
    };
}
