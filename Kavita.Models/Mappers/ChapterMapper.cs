using AlephMapper;
using Kavita.Models.DTOs;
using Kavita.Models.DTOs.Person;
using Kavita.Models.DTOs.SeriesDetail;
using Kavita.Models.Entities;
using Kavita.Models.Entities.Enums;
using Kavita.Models.Reading;
using System;
using System.Collections.Generic;
using System.Linq;
using Kavita.Models.DTOs.Theme;
using Kavita.Models.Entities.Person;
using Kavita.Models.Entities.ReadingLists;
using Kavita.Models.Entities.User;

namespace Kavita.Models.Mappers;

public static partial class ChapterMapper
{
    [Projectable]
    public static RecentlyAddedSeriesDto ToRecentlyAddedSeriesDto(Chapter source) => new()
    {
        AgeRating = source.Volume.Series.Metadata.AgeRating,
        ChapterId = source.Id,
        ChapterNumber = source.MinNumber.ToString(),
        ChapterRange = source.Range,
        ChapterTitle = source.Title,
        Created = source.Created,
        Format = source.Volume.Series.Format,
        IsSpecial = source.IsSpecial,
        LibraryId = source.Volume.Series.LibraryId,
        LibraryType = source.Volume.Series.Library.Type,
        LocalizedSeriesName = source.Volume.Series.LocalizedName,
        SeriesId = source.Volume.Series.Id,
        SeriesName = source.Volume.Series.Name,
        VolumeId = source.VolumeId,
        VolumeNumber = source.Volume.MinNumber
    };

    [Projectable]
    public static ChapterDto ToDto(Chapter source, int userId) => new()
    {
        Id = source.Id,
        AgeRating = source.AgeRating,
        AgeRatingLocked = source.AgeRatingLocked,
        AniListId = source.AniListId,
        AvgHoursToRead = source.AvgHoursToRead,
        CbrId = source.CbrId,
        CharacterLocked = source.CharacterLocked,
        ColoristLocked = source.ColoristLocked,
        ComicVineId = source.ComicVineId,
        Count = source.Count,
        CoverArtistLocked = source.CoverArtistLocked,
        CoverImageLocked = source.CoverImageLocked,
        Created = source.Created,
        CreatedUtc = source.CreatedUtc,
        EditorLocked = source.EditorLocked,
        Files = source.Files.Select(MetadataMapper.ToFileDto).ToList(),
        Genres = source.Genres.Select(MetadataMapper.ToGenreDto).ToList(),
        GenresLocked = source.GenresLocked,
        HardcoverId = source.HardcoverId,
        ISBN = source.ISBN,
        ImprintLocked = source.ImprintLocked,
        InkerLocked = source.InkerLocked,
        IsSpecial = source.IsSpecial,
        Language = source.Language,
        LanguageLocked = source.LanguageLocked,
        LastModifiedUtc = source.LastModifiedUtc,
        LastReadingProgressUtc = source.UserProgress
            .Where(p => p.AppUserId == userId)
            .Select(p => (DateTime?)p.LastModifiedUtc)
            .FirstOrDefault() ?? DateTime.MinValue,
        LastReadingProgress = source.UserProgress
            .Where(p => p.AppUserId == userId)
            .Select(p => (DateTime?)p.LastModified)
            .FirstOrDefault() ?? DateTime.MinValue,
        LettererLocked = source.LettererLocked,
        LocationLocked = source.LocationLocked,
        MalId = source.MalId,
        MangaBakaId = source.MangaBakaId,
        MaxHoursToRead = source.MaxHoursToRead,
        MaxNumber = source.MaxNumber,
        MetronId = source.MetronId,
        MinHoursToRead = source.MinHoursToRead,
        MinNumber = source.MinNumber,
        Number = source.Number,
        Characters = PeopleByRole(source, PersonRole.Character),
        Colorists = PeopleByRole(source, PersonRole.Colorist),
        CoverArtists = PeopleByRole(source, PersonRole.CoverArtist),
        Editors = PeopleByRole(source, PersonRole.Editor),
        HasCoverImage = source.CoverImageFileId != null,
        Imprints = PeopleByRole(source, PersonRole.Imprint),
        Inkers = PeopleByRole(source, PersonRole.Inker),
        Letterers = PeopleByRole(source, PersonRole.Letterer),
        Locations = PeopleByRole(source, PersonRole.Location),
        Pages = source.Pages,
        PagesRead = GetPagesRead(source, userId),
        PencillerLocked = source.PencillerLocked,
        Pencillers = PeopleByRole(source, PersonRole.Penciller),
        PublisherLocked = source.PublisherLocked,
        Publishers = PeopleByRole(source, PersonRole.Publisher),
        Range = source.Range,
        ReleaseDate = source.ReleaseDate,
        ReleaseDateLocked = source.ReleaseDateLocked,
        SortOrder = source.SortOrder,
        SortOrderLocked = source.SortOrderLocked,
        Summary = source.Summary,
        SummaryLocked = source.SummaryLocked,
        Tags = source.Tags.Select(MetadataMapper.ToTagDto).ToList(),
        TagsLocked = source.TagsLocked,
        TeamLocked = source.TeamLocked,
        Teams = PeopleByRole(source, PersonRole.Team),
        Title = source.Title,
        TitleName = source.TitleName,
        TitleNameLocked = source.TitleNameLocked,
        TotalCount = source.TotalCount,
        TotalReads = source.UserProgress
            .Where(p => p.AppUserId == userId)
            .Select(p => (int?)p.TotalReads)
            .FirstOrDefault() ?? 0,
        TranslatorLocked = source.TranslatorLocked,
        Translators = PeopleByRole(source, PersonRole.Translator),
        VolumeId = source.VolumeId,
        WebLinks = source.WebLinks,
        WordCount = source.WordCount,
        WriterLocked = source.WriterLocked,
        Writers = PeopleByRole(source, PersonRole.Writer)
    };

    [Projectable]
    public static StandaloneChapterDto ToStandaloneDto(Chapter source, int userId) => new()
    {
        Id = source.Id,
        AgeRating = source.AgeRating,
        AgeRatingLocked = source.AgeRatingLocked,
        AniListId = source.AniListId,
        AvgHoursToRead = source.AvgHoursToRead,
        CbrId = source.CbrId,
        CharacterLocked = source.CharacterLocked,
        ColoristLocked = source.ColoristLocked,
        ComicVineId = source.ComicVineId,
        Count = source.Count,
        CoverArtistLocked = source.CoverArtistLocked,
        CoverImageLocked = source.CoverImageLocked,
        Created = source.Created,
        CreatedUtc = source.CreatedUtc,
        EditorLocked = source.EditorLocked,
        Files = source.Files.Select(MetadataMapper.ToFileDto).ToList(),
        Genres = source.Genres.Select(MetadataMapper.ToGenreDto).ToList(),
        GenresLocked = source.GenresLocked,
        HardcoverId = source.HardcoverId,
        ISBN = source.ISBN,
        ImprintLocked = source.ImprintLocked,
        InkerLocked = source.InkerLocked,
        IsSpecial = source.IsSpecial,
        Language = source.Language,
        LanguageLocked = source.LanguageLocked,
        LastModifiedUtc = source.LastModifiedUtc,
        LastReadingProgressUtc = source.UserProgress
            .Where(p => p.AppUserId == userId)
            .Select(p => (DateTime?)p.LastModifiedUtc)
            .FirstOrDefault() ?? DateTime.MinValue,
        LastReadingProgress = source.UserProgress
            .Where(p => p.AppUserId == userId)
            .Select(p => (DateTime?)p.LastModified)
            .FirstOrDefault() ?? DateTime.MinValue,
        LettererLocked = source.LettererLocked,
        LocationLocked = source.LocationLocked,
        Characters = PeopleByRole(source, PersonRole.Character),
        Colorists = PeopleByRole(source, PersonRole.Colorist),
        CoverArtists = PeopleByRole(source, PersonRole.CoverArtist),
        Editors = PeopleByRole(source, PersonRole.Editor),
        Imprints = PeopleByRole(source, PersonRole.Imprint),
        Inkers = PeopleByRole(source, PersonRole.Inker),
        Letterers = PeopleByRole(source, PersonRole.Letterer),
        LibraryId = source.Volume.Series.LibraryId,
        LibraryType = source.Volume.Series.Library.Type,
        Locations = PeopleByRole(source, PersonRole.Location),
        MalId = source.MalId,
        MangaBakaId = source.MangaBakaId,
        MaxHoursToRead = source.MaxHoursToRead,
        MaxNumber = source.MaxNumber,
        MetronId = source.MetronId,
        MinHoursToRead = source.MinHoursToRead,
        MinNumber = source.MinNumber,
        Number = source.Number,
        Pages = source.Pages,
        PagesRead = GetPagesRead(source, userId),
        PencillerLocked = source.PencillerLocked,
        Pencillers = PeopleByRole(source, PersonRole.Penciller),
        PublisherLocked = source.PublisherLocked,
        Publishers = PeopleByRole(source, PersonRole.Publisher),
        Range = source.Range,
        ReleaseDate = source.ReleaseDate,
        ReleaseDateLocked = source.ReleaseDateLocked,
        SeriesId = source.Volume.SeriesId,
        SortOrder = source.SortOrder,
        SortOrderLocked = source.SortOrderLocked,
        Summary = source.Summary,
        SummaryLocked = source.SummaryLocked,
        Tags = source.Tags.Select(MetadataMapper.ToTagDto).ToList(),
        TagsLocked = source.TagsLocked,
        TeamLocked = source.TeamLocked,
        Teams = PeopleByRole(source, PersonRole.Team),
        Title = source.Title,
        TitleName = source.TitleName,
        TitleNameLocked = source.TitleNameLocked,
        TotalCount = source.TotalCount,
        TotalReads = source.UserProgress
            .Where(p => p.AppUserId == userId)
            .Select(p => (int?)p.TotalReads)
            .FirstOrDefault() ?? 0,
        TranslatorLocked = source.TranslatorLocked,
        Translators = PeopleByRole(source, PersonRole.Translator),
        VolumeId = source.VolumeId,
        VolumeTitle = source.Volume.Name,
        WebLinks = source.WebLinks,
        WordCount = source.WordCount,
        WriterLocked = source.WriterLocked,
        Writers = PeopleByRole(source, PersonRole.Writer),
    };

    [Projectable]
    public static ReadingOrderChapter ToReadingOrderChapter(Chapter source, int userId) => new(
        source.Id,
        source.VolumeId,
        source.IsSpecial,
        source.Pages,
        GetPagesRead(source, userId));

    public static TachiyomiChapterDto ToTachiyomiDto(ChapterDto source) => new()
    {
        Id = source.Id,
        AgeRating = source.AgeRating,
        AgeRatingLocked = source.AgeRatingLocked,
        AniListId = source.AniListId,
        AvgHoursToRead = source.AvgHoursToRead,
        CbrId = source.CbrId,
        CharacterLocked = source.CharacterLocked,
        Characters = source.Characters,
        ColoristLocked = source.ColoristLocked,
        Colorists = source.Colorists,
        ComicVineId = source.ComicVineId,
        Count = source.Count,
        CoverArtistLocked = source.CoverArtistLocked,
        CoverArtists = source.CoverArtists,
        CoverImageLocked = source.CoverImageLocked,
        Created = source.Created,
        CreatedUtc = source.CreatedUtc,
        EditorLocked = source.EditorLocked,
        Editors = source.Editors,
        Files = source.Files,
        Genres = source.Genres,
        GenresLocked = source.GenresLocked,
        HardcoverId = source.HardcoverId,
        HasCoverImage = source.HasCoverImage,
        ISBN = source.ISBN,
        ImprintLocked = source.ImprintLocked,
        Imprints = source.Imprints,
        InkerLocked = source.InkerLocked,
        Inkers = source.Inkers,
        IsSpecial = source.IsSpecial,
        Language = source.Language,
        LanguageLocked = source.LanguageLocked,
        LastModifiedUtc = source.LastModifiedUtc,
        LastReadingProgress = source.LastReadingProgress,
        LastReadingProgressUtc = source.LastReadingProgressUtc,
        LettererLocked = source.LettererLocked,
        Letterers = source.Letterers,
        LocationLocked = source.LocationLocked,
        Locations = source.Locations,
        MalId = source.MalId,
        MangaBakaId = source.MangaBakaId,
        MaxHoursToRead = source.MaxHoursToRead,
        MaxNumber = source.MaxNumber,
        MetronId = source.MetronId,
        MinHoursToRead = source.MinHoursToRead,
        MinNumber = source.MinNumber,
        Number = source.Number,
        Pages = source.Pages,
        PagesRead = source.PagesRead,
        PencillerLocked = source.PencillerLocked,
        Pencillers = source.Pencillers,
        PublicationStatus = source.PublicationStatus,
        PublicationStatusLocked = source.PublicationStatusLocked,
        PublisherLocked = source.PublisherLocked,
        Publishers = source.Publishers,
        Range = source.Range,
        ReleaseDate = source.ReleaseDate,
        ReleaseDateLocked = source.ReleaseDateLocked,
        SortOrder = source.SortOrder,
        SortOrderLocked = source.SortOrderLocked,
        Summary = source.Summary,
        SummaryLocked = source.SummaryLocked,
        Tags = source.Tags,
        TagsLocked = source.TagsLocked,
        TeamLocked = source.TeamLocked,
        Teams = source.Teams,
        Title = source.Title,
        TitleName = source.TitleName,
        TitleNameLocked = source.TitleNameLocked,
        TotalCount = source.TotalCount,
        TotalReads = source.TotalReads,
        TranslatorLocked = source.TranslatorLocked,
        Translators = source.Translators,
        VolumeId = source.VolumeId,
        VolumeTitle = source.VolumeTitle,
        WebLinks = source.WebLinks,
        WordCount = source.WordCount,
        WriterLocked = source.WriterLocked,
        Writers = source.Writers
    };

    internal static int GetPagesRead(Chapter chapter, int userId) =>
        chapter.UserProgress
            .Where(progress => progress.AppUserId == userId)
            .Select(progress => (int?)progress.PagesRead)
            .FirstOrDefault() ?? 0;

    private static List<PersonDto> PeopleByRole(Chapter chapter, PersonRole role) =>
        chapter.People
            .Where(credit => credit.Role == role)
            .OrderBy(credit => credit.Person.NormalizedName)
            .Select(ChapterPeopleMapper.ChapterToPersonDto)
            .ToList();
}
