using System;
using System.Linq;
using AlephMapper;
using Kavita.Models.DTOs.ReadingLists;
using Kavita.Models.DTOs.ReadingLists.CBL.RemapRules;
using Kavita.Models.Entities;
using Kavita.Models.Entities.Enums;
using Kavita.Models.Entities.Enums.ReadingList;
using Kavita.Models.Entities.Person;
using Kavita.Models.Entities.ReadingLists;
using Kavita.Models.Entities.User;

namespace Kavita.Models.Mappers;

public static partial class ReadingListMapper
{
    [Projectable]
    public static ReadingListTagDto ToTagDto(ReadingListTag source) => new()
    {
        Id = source.Id,
        Title = source.Title,
        NormalizedTitle = source.NormalizedTitle
    };

    [Projectable]
    public static ReadingListDto ToDto(ReadingList source) => new()
    {
        Id = source.Id,
        Title = source.Title,
        Summary = source.Summary,
        Promoted = source.Promoted,
        CoverImageLocked = source.CoverImageLocked,
        StartingYear = source.StartingYear,
        StartingMonth = source.StartingMonth,
        EndingYear = source.EndingYear,
        EndingMonth = source.EndingMonth,
        AgeRating = source.AgeRating,
        SourcePath = source.SourcePath,
        DownloadUrl = source.DownloadUrl,
        ShaHash = source.ShaHash,
        Provider = source.Provider,
        LastSyncCheckUtc = source.LastSyncCheckUtc,
        LastSyncedUtc = source.LastSyncedUtc,
        TotalItemsAtImport = source.TotalItemsAtImport,
        Tags = source.Tags.Select(tag => ToTagDto(tag)).ToList(),
        CanSync = source.CanSync,
        ItemCount = source.Items.Count,
        OwnerUserName = source.AppUser.UserName,
        HasCoverImage = source.CoverImageFileId != null
    };

    [Projectable]
    public static RemapRuleDto ToRemapRuleDto(ReadingListRemapRule source) => new()
    {
        Id = source.Id,
        NormalizedCblSeriesName = source.NormalizedCblSeriesName,
        CblSeriesName = source.CblSeriesName,
        CblVolume = source.CblVolume,
        CblNumber = source.CblNumber,
        SeriesId = source.SeriesId,
        VolumeId = source.VolumeId,
        VolumeNumber = source.Volume != null ? source.Volume.Name : string.Empty,
        ChapterId = source.ChapterId,
        Kind = source.ChapterId != null
            ? CblRemapRuleKind.Chapter
            : source.VolumeId != null ? CblRemapRuleKind.Volume : CblRemapRuleKind.Series,
        ChapterRange = source.Chapter != null ? source.Chapter.Range : string.Empty,
        ChapterTitleName = source.Chapter != null ? source.Chapter.TitleName : string.Empty,
        ChapterIsSpecial = source.Chapter != null && source.Chapter.IsSpecial,
        SeriesNameAtMapping = source.SeriesNameAtMapping,
        AppUserId = source.AppUserId,
        IsGlobal = source.IsGlobal,
        CreatedUtc = source.CreatedUtc,
        CreatedByUserName = source.AppUser != null ? source.AppUser.UserName : string.Empty,
        LibraryType = source.Series != null && source.Series.Library != null ? source.Series.Library.Type : LibraryType.Comic
    };

    [Projectable]
    public static ReadingListItemDto ToItemDto(ReadingListItem source, int userId) => new()
    {
        Id = source.Id,
        Order = source.Order,
        ChapterId = source.ChapterId,
        SeriesId = source.SeriesId,
        SeriesName = source.Series.Name,
        SeriesSortName = source.Series.SortName,
        SeriesFormat = source.Series.Format,
        ChapterNumber = source.Chapter.Range,
        VolumeNumber = source.Volume.Name,
        ChapterTitleName = source.Chapter.TitleName,
        VolumeId = source.VolumeId,
        ReadingListId = source.ReadingListId,
        Chapter = new ReadingListItemChapterDto
        {
            Id = source.Chapter.Id,
            Range = source.Chapter.Range,
            TitleName = source.Chapter.TitleName,
            MinNumber = source.Chapter.MinNumber,
            MaxNumber = source.Chapter.MaxNumber,
            SortOrder = source.Chapter.SortOrder,
            Pages = source.Chapter.Pages,
            IsSpecial = source.Chapter.IsSpecial,
            ReleaseDate = source.Chapter.ReleaseDate,
            Summary = source.Chapter.Summary,
            WriterName = source.Chapter.People
                .Where(p => p.Role == PersonRole.Writer)
                .OrderBy(p => p.OrderWeight)
                .Select(p => p.Person.Name)
                .FirstOrDefault(),
            WriterId = source.Chapter.People
                .Where(p => p.Role == PersonRole.Writer)
                .OrderBy(p => p.OrderWeight)
                .Select(p => (int?)p.PersonId)
                .FirstOrDefault(),
            PencillerName = source.Chapter.People
                .Where(p => p.Role == PersonRole.Penciller)
                .OrderBy(p => p.OrderWeight)
                .Select(p => p.Person.Name)
                .FirstOrDefault(),
            PencillerId = source.Chapter.People
                .Where(p => p.Role == PersonRole.Penciller)
                .OrderBy(p => p.OrderWeight)
                .Select(p => (int?)p.PersonId)
                .FirstOrDefault()
        },
        Volume = new ReadingListItemVolumeDto
        {
            Id = source.Volume.Id,
            Name = source.Volume.Name,
            MinNumber = source.Volume.MinNumber,
            MaxNumber = source.Volume.MaxNumber,
            SeriesId = source.Volume.SeriesId
        },
        LibraryId = source.Series.LibraryId,
        LibraryName = source.Series.Library.Name,
        LibraryType = source.Series.Library.Type,
        PagesTotal = source.Chapter.Pages,
        ReleaseDate = source.Chapter.ReleaseDate,
        Summary = source.Chapter.Summary,
        IsSpecial = source.Chapter.IsSpecial,
        FileSize = source.Chapter.Files.Sum(f => f.Bytes),
        PagesRead = ChapterMapper.GetPagesRead(source.Chapter, userId),
        LastReadingProgressUtc = source.Chapter.UserProgress
            .Where(p => p.AppUserId == userId)
            .Select(p => (DateTime?)p.LastModifiedUtc)
            .FirstOrDefault()
    };
}
