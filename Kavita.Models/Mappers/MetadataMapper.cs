using AlephMapper;
using Kavita.Common.Extensions;
using Kavita.Common.Helpers;
using Kavita.Models.DTOs;
using Kavita.Models.DTOs.Filtering;
using Kavita.Models.DTOs.KavitaPlus.Metadata;
using Kavita.Models.DTOs.Metadata;
using Kavita.Models.DTOs.Metadata.Browse;
using Kavita.Models.DTOs.Person;
using Kavita.Models.DTOs.Recommendation;
using Kavita.Models.DTOs.Stats;
using Kavita.Models.Entities;
using Kavita.Models.Entities.Enums;
using Kavita.Models.Entities.Person;
using Kavita.Models.Extensions;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace Kavita.Models.Mappers;

public static partial class MetadataMapper
{
    [Projectable]
    public static MangaFileDto ToFileDto(MangaFile source) => new()
    {
        Id = source.Id,
        ChapterId = source.ChapterId,
        FilePath = source.FilePath,
        Pages = source.Pages,
        Bytes = source.Bytes,
        Format = source.Format,
        Created = source.Created,
        Extension = source.Extension,
        KoreaderHash = source.KoreaderHash
    };

    [Projectable]
    public static PersonDto ToPersonDto(this Person source) => new()
    {
        Id = source.Id,
        Name = source.Name,
        CoverImageLocked = source.CoverImageLocked,
        Aliases = source.Aliases.Select(s => s.Alias).ToList(),
        Description = source.Description,
        Asin = source.Asin,
        AniListId = source.AniListId,
        MalId = source.MalId,
        HardcoverId = source.HardcoverId,
        HasCoverImage = source.CoverImageFileId != null
    };

    [Projectable]
    public static BrowsePersonDto ToBrowsePersonDto(Person source,
        bool hasAllLibraries,
        List<int> seriesIds,
        AgeRestriction ageRestriction) => new()
    {
        Id = source.Id,
        Name = source.Name,
        Description = source.Description,
        HasCoverImage = source.CoverImageFileId != null,
        SeriesCount = source.SeriesMetadataPeople
            .Select(credit => credit.SeriesMetadata)
            .Where(metadata => (hasAllLibraries || seriesIds.Contains(metadata.SeriesId))
                && metadata.AgeRating.IsAllowedBy(ageRestriction))
            .Select(metadata => metadata.Id)
            .Distinct()
            .Count(),
        ChapterCount = source.ChapterPeople
            .Select(credit => credit.Chapter)
            .Where(chapter => (hasAllLibraries || seriesIds.Contains(chapter.Volume.SeriesId))
                && chapter.AgeRating.IsAllowedBy(ageRestriction))
            .Select(chapter => chapter.Id)
            .Distinct()
            .Count()
    };

    [Projectable]
    public static GenreTagDto ToGenreDto(Genre source) => new()
    {
        Id = source.Id,
        Title = source.Title
    };

    [Projectable]
    public static TagDto ToTagDto(Tag source) => new()
    {
        Id = source.Id,
        Title = source.Title
    };

    [Projectable]
    [Adapt(typeof(Genre), typeof(BrowseGenreDto), Name = "ToBrowseGenreDto", Generate = AdaptGeneration.Expression)]
    public static BrowseTagDto ToBrowseTagDto(Tag source, bool hasAllLibraries, IQueryable<int> seriesIds,
        AgeRestriction ageRestriction) => new()
    {
        Id = source.Id,
        ChapterCount = source.Chapters
            .Where(chapter => (hasAllLibraries || seriesIds.Contains(chapter.Volume.SeriesId))
                              && chapter.AgeRating.IsAllowedBy(ageRestriction))
            .Select(chapter => chapter.Id)
            .Distinct()
            .Count(),
        SeriesCount = source.SeriesMetadatas
            .Where(metadata => (hasAllLibraries || seriesIds.Contains(metadata.SeriesId))
                               && metadata.AgeRating.IsAllowedBy(ageRestriction))
            .Select(metadata => metadata.Id)
            .Distinct()
            .Count(),
        Title = source.Title
    };

    [Projectable]
    public static FileExtensionExportDto ToFileExtensionDto(MangaFile source) => new()
    {
        FilePath = source.FilePath,
        Extension = source.Extension
    };

    [Projectable]
    public static AgeRatingDto ToAgeRatingDto(AgeRating source) => new()
    {
        Value = source,
        Title = source.ToDescription()
    };

    public static PublicationStatusDto ToPublicationStatusDto(PublicationStatus source) => new()
    {
        Value = source,
        Title = source.ToDescription()
    };

    public static LanguageDto ToLanguageDto(CultureInfo source, string isoCode) => new()
    {
        Title = source.DisplayName,
        IsoCode = isoCode
    };

    public static PersonDto ToCharacterDto(SeriesCharacter source) => new()
    {
        Name = source.Name.Trim(),
        AniListId = ExternalIdParser.GetAniListCharacterId(source.Url),
        Description = FormatPersonDescription(source.Description)
    };

    public static PersonDto ToStaffDto(SeriesStaffDto source) => new()
    {
        Name = source.Name.Trim(),
        AniListId = ExternalIdParser.GetAniListStaffId(source.Url),
        HardcoverId = ExternalIdParser.GetHardcoverStaffId(source.Url),
        Description = FormatPersonDescription(source.Description)
    };

    private static string FormatPersonDescription(string description) =>
        StringHelper.CorrectUrls(StringHelper.RemoveSourceInDescription(StringHelper.SquashBreaklines(description)));
}
