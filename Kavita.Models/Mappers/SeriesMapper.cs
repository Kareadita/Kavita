using AlephMapper;
using Kavita.Models.Constants;
using Kavita.Models.DTOs;
using Kavita.Models.DTOs.KavitaPlus.ExternalMetadata;
using Kavita.Models.DTOs.KavitaPlus.Manage;
using Kavita.Models.DTOs.Person;
using Kavita.Models.DTOs.Search;
using Kavita.Models.Entities;
using Kavita.Models.Entities.Enums;
using Kavita.Models.Entities.Metadata;
using Kavita.Models.Extensions;
using Kavita.Models.Parser;
using System;
using System.Collections.Generic;
using System.Linq;

namespace Kavita.Models.Mappers;

public static partial class SeriesMapper
{
    [Projectable]
    public static SeriesDto ToDto(this Series source, int userId) => new()
    {
        Id = source.Id,
        Name = source.Name,
        OriginalName = source.OriginalName,
        LocalizedName = source.LocalizedName,
        SortName = source.SortName,
        Pages = source.Pages,
        CoverImageLocked = source.CoverImageLocked,
        LastChapterAdded = source.LastChapterAdded,
        LastChapterAddedUtc = source.LastChapterAddedUtc,
        Format = source.Format,
        Created = source.Created,
        SortNameLocked = source.SortNameLocked,
        LocalizedNameLocked = source.LocalizedNameLocked,
        NameLocked = source.NameLocked,
        WordCount = source.WordCount,
        LibraryId = source.LibraryId,
        LibraryName = source.Library.Name,
        MinHoursToRead = source.MinHoursToRead,
        MaxHoursToRead = source.MaxHoursToRead,
        AvgHoursToRead = source.AvgHoursToRead,
        FolderPath = source.FolderPath,
        LowestFolderPath = source.LowestFolderPath,
        LastFolderScanned = source.LastFolderScanned,
        DontMatch = source.DontMatch,
        IsBlacklisted = source.IsBlacklisted,
        IsStandAlone = source.IsStandAlone,
        MetadataProviderOverride = source.MetadataProviderOverride,
        AniListId = source.AniListId,
        MalId = source.MalId,
        HardcoverId = source.HardcoverId,
        MetronId = source.MetronId,
        ComicVineId = source.ComicVineId,
        MangaBakaId = source.MangaBakaId,
        MangaBakaEditionId = source.MangaBakaEditionId,
        CbrId = source.CbrId,
        PagesRead = source.Progress
            .Where(p => p.AppUserId == userId)
            .Sum(p => (int?)p.PagesRead) ?? 0,
        LatestReadDate = source.Progress
            .Where(p => p.AppUserId == userId)
            .Max(p => (DateTime?)p.LastModified) ?? DateTime.MinValue,
        TotalReads = source.Progress
            .Where(p => p.AppUserId == userId)
            .Min(p => (int?)p.TotalReads) ?? 0,
        UserRating = source.Ratings
            .Where(r => r.AppUserId == userId)
            .Select(r => (float?)r.Rating)
            .FirstOrDefault() ?? 0f,
        HasUserRated = source.Ratings
            .Any(r => r.AppUserId == userId && r.HasBeenRated),
        HasCoverImage = source.CoverImageFileId != null
    };

    [Projectable]
    public static SeriesMetadataDto ToMetadataDto(SeriesMetadata source) => new()
    {
        Id = source.Id,
        Summary = source.Summary,
        Genres = source.Genres
            .OrderBy(genre => genre.NormalizedTitle)
            .Select(MetadataMapper.ToGenreDto)
            .ToList(),
        Tags = source.Tags
            .OrderBy(tag => tag.NormalizedTitle)
            .Select(MetadataMapper.ToTagDto)
            .ToList(),
        AgeRating = source.AgeRating,
        ReleaseYear = source.ReleaseYear,
        Language = source.Language,
        MaxCount = source.MaxCount,
        TotalCount = source.TotalCount,
        PublicationStatus = source.PublicationStatus,
        WebLinks = source.WebLinks,
        LanguageLocked = source.LanguageLocked,
        SummaryLocked = source.SummaryLocked,
        AgeRatingLocked = source.AgeRatingLocked,
        PublicationStatusLocked = source.PublicationStatusLocked,
        GenresLocked = source.GenresLocked,
        TagsLocked = source.TagsLocked,
        WriterLocked = source.WriterLocked,
        CharacterLocked = source.CharacterLocked,
        ColoristLocked = source.ColoristLocked,
        EditorLocked = source.EditorLocked,
        InkerLocked = source.InkerLocked,
        ImprintLocked = source.ImprintLocked,
        LettererLocked = source.LettererLocked,
        PencillerLocked = source.PencillerLocked,
        PublisherLocked = source.PublisherLocked,
        TranslatorLocked = source.TranslatorLocked,
        TeamLocked = source.TeamLocked,
        LocationLocked = source.LocationLocked,
        CoverArtistLocked = source.CoverArtistLocked,
        ReleaseYearLocked = source.ReleaseYearLocked,
        SeriesId = source.SeriesId,
        Writers = PeopleByRole(source, PersonRole.Writer),
        CoverArtists = PeopleByRole(source, PersonRole.CoverArtist),
        Publishers = PeopleByRole(source, PersonRole.Publisher),
        Characters = source.People
            .Where(credit => credit.Role == PersonRole.Character)
            .OrderBy(credit => credit.OrderWeight)
            .Select(credit => MetadataMapper.ToPersonDto(credit.Person))
            .ToList(),
        Pencillers = PeopleByRole(source, PersonRole.Penciller),
        Inkers = PeopleByRole(source, PersonRole.Inker),
        Imprints = PeopleByRole(source, PersonRole.Imprint),
        Colorists = PeopleByRole(source, PersonRole.Colorist),
        Letterers = PeopleByRole(source, PersonRole.Letterer),
        Editors = PeopleByRole(source, PersonRole.Editor),
        Translators = PeopleByRole(source, PersonRole.Translator),
        Teams = PeopleByRole(source, PersonRole.Team),
        Locations = PeopleByRole(source, PersonRole.Location)
    };

    [Projectable]
    public static SearchResultDto ToSearchResultDto(Series source) => new()
    {
        Name = source.Name,
        OriginalName = source.OriginalName,
        SortName = source.SortName,
        LocalizedName = source.LocalizedName,
        Format = source.Format,
        LibraryName = source.Library.Name,
        LibraryId = source.LibraryId,
        SeriesId = source.Id,
        ReleaseYear = source.Metadata.ReleaseYear,
        VolumeCount = source.Volumes.Count(v => v.MinNumber != ParserConstants.LooseLeafVolumeNumber),
        ChapterCount = source.Volumes
            .SelectMany(volume => volume.Chapters)
            .Count(chapter => chapter.MinNumber != ParserConstants.DefaultChapterNumber)
    };

    [Projectable(NullConditionalRewrite = NullConditionalRewrite.Rewrite)]
    public static ManageMatchSeriesDto ToManageMatchDto(Series source) => new()
    {
        Series = ToDto(source, 0),
        IsMatched = source.ExternalSeriesMetadata != null && source.ExternalSeriesMetadata.ValidUntilUtc > DateTime.MinValue,
        ValidUntilUtc = source.ExternalSeriesMetadata?.ValidUntilUtc ?? DateTime.MinValue
    };

    [Projectable]
    public static SeriesDetailRequestV3Dto ToDetailRequestDto(Series source) => new()
    {
        Provider = source.MetadataProviderOverride ?? source.Library.MetadataProvider,
        Format = source.Library.Type.ConvertToPlusMediaFormat(source.Format),
        SeriesName = source.Name,
        AlternativeNames = new List<string> { source.LocalizedName },
        // Scanning resolves IDs from web links and stores them on the series.
        AniListId = source.AniListId,
        MalId = source.MalId,
        CbrId = source.CbrId,
        MangabakaId = source.MangaBakaId,
        MangaBakaEditionId = source.MangaBakaEditionId,
        HardcoverId = source.HardcoverId,
        IsStandAlone = source.IsStandAlone,
        VolumeCount = source.Volumes.Count,
        ChapterCount = source.Volumes.SelectMany(volume => volume.Chapters).Count(chapter => !chapter.IsSpecial),
        Year = source.Metadata.ReleaseYear
    };

    [Projectable]
    public static SeriesNameMatch ToNameMatch(Series source) => new(
        source.Id, source.Format, source.NormalizedName, source.NormalizedLocalizedName,
        source.NormalizedOriginalName);

    private static List<PersonDto> PeopleByRole(SeriesMetadata metadata, PersonRole role) =>
        metadata.People
            .Where(credit => credit.Role == role)
            .OrderBy(credit => credit.Person.NormalizedName)
            .Select(credit => MetadataMapper.ToPersonDto(credit.Person))
            .ToList();
}
