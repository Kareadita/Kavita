using System;
using System.Collections.Generic;
using System.Linq;
using AlephMapper;
using Kavita.Models.DTOs.Kobo;
using Kavita.Models.Entities;
using Kavita.Models.Entities.Enums;
using Kavita.Models.Entities.Kobo;
using Kavita.Models.Entities.Metadata;
using Kavita.Models.Entities.Person;
using Kavita.Models.Entities.User;

namespace Kavita.Models.Mappers;

public static partial class KoboMapper
{
    public static KoboTagItemDto ToTagItemDto(int chapterId) => new()
    {
        RevisionId = chapterId.ToString()
    };

    public static KoboSyncItem ToDeletedTagSyncItem(string tagId) => new()
    {
        DeletedTag = new KoboWrappedTagDto { Tag = new KoboTagDto { Id = tagId } }
    };

    private static KoboContributorRoleDto ToContributorRoleDto(ChapterPeople source) => new()
    {
        Name = source.Person.Name,
        Role = source.Role.ToString()
    };

    private static KoboSeriesDto ToSeriesDto(Chapter source) => new()
    {
        Id = source.Volume.SeriesId.ToString(),
        Name = source.Volume.Series.Name,
        Number = source.Number
    };

    [Projectable]
    public static KoboBookMetadataDto ToBookMetadataDto(Chapter source) => new()
    {
        Id = source.Id,
        Language = string.IsNullOrEmpty(source.Language) ? "en" : source.Language,
        ISBN = source.ISBN,
        LibraryType = source.Volume.Series.Library.Type,
        WorkId = source.Id.ToString(),
        CoverImageId = source.Id.ToString(),
        RevisionId = source.Id.ToString(),
        CrossRevisionId = source.Id.ToString(),
        EntitlementId = source.Id.ToString(),
        Contributors = source.People
            .Where(credit => credit.Role == PersonRole.Writer)
            .Select(credit => credit.Person.Name)
            .ToList(),
        Description = source.Summary,
        ContributorRoles = GetContributorRoles(source),
        Publisher = source.People
            .Where(credit => credit.Role == PersonRole.Publisher)
            .OrderBy(credit => credit.PersonId)
            .Select(credit => new KoboPublisherDto { Name = credit.Person.Name })
            .FirstOrDefault(),
        FileSize = source.Files.Sum(f => f.Bytes),
        FileCount = source.Files.Count,
        Format = source.Volume.Series.Format,
        Series = ToSeriesDto(source)
    };

    [Projectable]
    public static KoboBookRecommendationDto ToBookRecommendationDto(Chapter source) => new()
    {
        Id = source.Id.ToString(),
        Language = source.Language ?? "en",
        ISBN = source.ISBN ?? string.Empty,
        WorkId = source.Id.ToString(),
        KoboId = source.Id.ToString(),
        CrossRevisionId = source.Id.ToString(),
        ImageId = source.Id.ToString(),
        Description = source.Summary,
        Locale = new KoboLocaleDto { LanguageCode = ToIso6392(source.Language) },
        PublisherName = source.People
            .Where(p => p.Role == PersonRole.Publisher)
            .OrderBy(p => p.PersonId)
            .Select(p => p.Person.Name)
            .FirstOrDefault(),
        Contributors = string.Join(", ",
            source.People
                .Where(credit => credit.Role == PersonRole.Writer)
                .OrderBy(credit => credit.PersonId)
                .Select(credit => credit.Person.Name)),
        ContributorRoles = GetContributorRoles(source),
        Series = ToSeriesDto(source)
    };

    public static KoboBookDetailsDto ToBookDetailsDto(this KoboBookMetadataDto source) => new()
    {
        WorkId = source.WorkId,
        CrossRevisionId = source.CrossRevisionId,
        Title = source.Title,
        Description = source.Description,
        Language = source.Language,
        ISBN = source.ISBN,
        PublisherName = source.Publisher?.Name ?? string.Empty,
        Contributors = string.Join(", ", source.Contributors),
        ContributorRoles = source.ContributorRoles?.ToList() ?? [],
        PublicationDate = source.PublicationDate,
        SeriesName = source.Series?.Name ?? string.Empty,
        SeriesNumber = source.Series?.Number ?? string.Empty,
        IsPreOrder = source.IsPreOrder,
        IsInternetArchive = source.IsInternetArchive,
        KoboId = source.WorkId,
        ImageId = source.CoverImageId,
        Locale = new KoboLocaleDto
        {
            LanguageCode = ToIso6392(source.Language)
        }
    };

    [Projectable]
    public static KoboReviewDto ToChapterReviewDto(AppUserChapterRating source) => new()
    {
        Id = source.Id.ToString(),
        Rating = (int)source.Rating,
        AuthorDisplayName = source.AppUser.UserName,
        Body = source.Review,
        CreationDate = source.Created,
        CrossRevisionId = source.ChapterId.ToString(),
        KoboId = source.Id.ToString(),
        ProductId = source.ChapterId.ToString(),
        PublicationId = source.ChapterId.ToString(),
        RevisionId = source.ChapterId.ToString(),
        Title = source.AppUser.UserName + "'s review"
    };

    [Projectable]
    public static KoboReviewDto ToExternalReviewDto(ExternalReview source) => new()
    {
        Id = source.Id.ToString(),
        Body = source.BodyJustText,
        Rating = Math.Max(0, Math.Min(5, (source.Score + 10) / 20)),
        AuthorDisplayName = source.Username,
        CreationDate = DateTime.UtcNow,
        CrossRevisionId = source.ChapterId.ToString(),
        KoboId = source.Id.ToString(),
        ProductId = source.ChapterId.ToString(),
        PublicationId = source.ChapterId.ToString(),
        RevisionId = source.ChapterId.ToString(),
        Title = source.Username + "'s review"
    };

    [Projectable]
    public static KoboSyncPointDto ToSyncPointDto(KoboSyncPoint source) => new()
    {
        Id = source.Id,
        ClientDevice = source.ClientDevice == null ? null : DeviceMapper.ToClientDeviceDto(source.ClientDevice),
        DeviceId = source.KoboDeviceId,
        RemovedChapterCount = source.RemovedChapterIds.Count,
        LastSync = source.ProgressSyncTime >= source.ChapterSyncTime
            ? source.ProgressSyncTime
            : source.ChapterSyncTime
    };

    public static KoboImageStepDto ToImageStepDto(this KoboImageStep source) => new()
    {
        AllowUpscale = source.AllowUpscale,
        AutoContrast = source.AutoContrast,
        BlackLevel = source.BlackLevel,
        CropMargins = source.CropMargins,
        Gamma = source.Gamma,
        Quality = source.Quality,
        Spreads = source.Spreads
    };

    public static KoboImageStep ToImageStep(KoboImageStepDto source) => new()
    {
        Quality = source.Quality,
        AllowUpscale = source.AllowUpscale,
        BlackLevel = source.BlackLevel,
        AutoContrast = source.AutoContrast,
        Gamma = source.Gamma,
        CropMargins = source.CropMargins,
        Spreads = source.Spreads
    };

    [Projectable(NullConditionalRewrite = NullConditionalRewrite.Rewrite)]
    public static KoboDeviceProfileDto ToDeviceProfileDto(KoboDeviceProfile source) => new()
    {
        Id = source.Id,
        Preset = source.Preset,
        ReadingDirectionOverride = source.ReadingDirectionOverride,
        Width = source.Width,
        Height = source.Height,
        IsGreyscale = source.IsGreyscale,
        KoboDeviceId = source.KoboDeviceId,
        KoboModelId = source.KoboModelId,
        ImageSteps = source.ImageSteps?.ToImageStepDto()
    };

    private static List<KoboContributorRoleDto> GetContributorRoles(Chapter chapter) =>
        chapter.People
            .Where(credit => credit.Role == PersonRole.Writer
                || credit.Role == PersonRole.Translator
                || credit.Role == PersonRole.Editor)
            .Select(ToContributorRoleDto)
            .ToList();

    /// <summary>
    /// Maps a 2-letter language code to a 3-letter ISO 639-2 code.
    /// Used to populate <see cref="KoboLocaleDto.LanguageCode"/>.
    /// </summary>
    private static string ToIso6392(string twoLetter) => (twoLetter == null ? "" : twoLetter.ToLowerInvariant()) switch
    {
        "fr" => "fre",
        "en" => "eng",
        "de" => "ger",
        "es" => "spa",
        "it" => "ita",
        "pt" => "por",
        "ja" => "jpn",
        "ko" => "kor",
        "zh" => "chi",
        "ru" => "rus",
        "" => "eng",
        _ => twoLetter
    };
}
