using System;
using System.Linq;
using AutoMapper;
using Kavita.Models.DTOs.Kobo;
using Kavita.Models.Entities;
using Kavita.Models.Entities.Enums;
using Kavita.Models.Entities.Metadata;
using Kavita.Models.Entities.Person;
using Kavita.Models.Entities.User;
using Kavita.Models.Extensions;

namespace Kavita.Models.AutoMapper;

public class AutoMapperKoboProfile: Profile
{
    public AutoMapperKoboProfile()
    {
        CreateMap<ChapterPeople, KoboPublisherDto>()
            .ForMemberSimple(d => d.Name, p => p.Person.Name);

        CreateMap<ChapterPeople, KoboContributorRoleDto>()
            .ForMemberSimple(d => d.Name, p => p.Person.Name)
            .ForMemberSimple(d => d.Role, p => p.Role.ToString());

        CreateMap<Chapter, KoboSeriesDto>()
            .ForMemberSimple(d => d.Id, c => c.Volume.SeriesId.ToString())
            .ForMemberSimple(d => d.Name, c => c.Volume.Series.Name);

        // Title is set by KoboSyncService from the naming service
        CreateMap<Chapter, KoboBookMetadataDto>()
            .ForMember(d => d.Title, opt => opt.Ignore())
            .ForMemberSimple(d => d.LibraryType, c => c.Volume.Series.Library.Type)
            .ForMemberSimple(d => d.WorkId, c => c.Id.ToString())
            .ForMemberSimple(d => d.CoverImageId, c => c.Id.ToString())
            .ForMemberSimple(d => d.RevisionId, c => c.Id.ToString())
            .ForMemberSimple(d => d.CrossRevisionId, c => c.Id.ToString())
            .ForMemberSimple(d => d.EntitlementId, c => c.Id.ToString())
            .ForMember(d => d.Contributors, opt => opt.MapFrom(c => c.People
                .Where(p => p.Role == PersonRole.Writer)
                .Select(p => p.Person.Name)))
            .ForMemberSimple(d => d.Description, c => c.Summary)
            // Kobo has an aneurysm if there is no language present, default to English
            .ForMemberSimple(d => d.Language, c => string.IsNullOrEmpty(c.Language) ? "en" : c.Language)
            .ForMember(d => d.ContributorRoles, opt => opt.MapFrom(c => c.People
                .Where(p => p.Role == PersonRole.Writer
                            || p.Role == PersonRole.Translator
                            || p.Role == PersonRole.Editor)))
            .ForMember(d => d.Publisher, opt => opt.MapFrom(c => c.People
                .Where(p => p.Role == PersonRole.Publisher)
                .OrderBy(p => p.PersonId)
                .FirstOrDefault()))
            .ForMemberSimple(d => d.FileSize, c => c.Files.Sum(f => f.Bytes))
            .ForMemberSimple(d => d.FileCount, c => c.Files.Count)
            .ForMemberSimple(d => d.Format, c => c.Volume.Series.Format)
            .ForMember(d => d.Series, opt => opt.MapFrom(c => c));

        CreateMap<Chapter, KoboBookRecommendationDto>()
            .ForMemberSimple(d => d.WorkId, c => c.Id.ToString())
            .ForMemberSimple(d => d.KoboId, c => c.Id.ToString())
            .ForMemberSimple(d => d.Id, c => c.Id.ToString())
            .ForMemberSimple(d => d.CrossRevisionId, c => c.Id.ToString())
            .ForMemberSimple(d => d.ImageId, c => c.Id.ToString())
            .ForMember(d => d.Title, opt => opt.Ignore())
            .ForMemberSimple(d => d.Description, c => c.Summary)
            .ForMemberSimple(d => d.Language, c => c.Language ?? "en")
            .ForMember(d => d.Locale, opt => opt.MapFrom(c => new KoboLocaleDto
            {
                LanguageCode = ToIso6392(c.Language)
            }))
            .ForMember(d => d.PublisherName, opt => opt.MapFrom(c => c.People
                .Where(p => p.Role == PersonRole.Publisher)
                .OrderBy(p => p.PersonId)
                .Select(p => p.Person.Name)
                .FirstOrDefault()))
            .ForMember(d => d.Contributors, opt => opt.MapFrom(c => string.Join(", ",
                c.People
                    .Where(p => p.Role == PersonRole.Writer)
                    .OrderBy(p => p.PersonId)
                    .Select(p => p.Person.Name))))
            .ForMember(d => d.ContributorRoles, opt => opt.MapFrom(c => c.People
                .Where(p => p.Role == PersonRole.Writer
                            || p.Role == PersonRole.Translator
                            || p.Role == PersonRole.Editor)))
            .ForMember(d => d.Series, opt => opt.MapFrom(c => c))
            .ForMemberSimple(d => d.ISBN, c => c.ISBN ?? string.Empty)
            .ForMember(d => d.ContributorRoles, opt => opt.MapFrom(c => c.People
                .Where(p => p.Role == PersonRole.Writer
                            || p.Role == PersonRole.Translator
                            || p.Role == PersonRole.Editor)))
            ;

        CreateMap<KoboBookMetadataDto, KoboBookDetailsDto>()
            .ForMemberSimple(d => d.KoboId, m => m.WorkId)
            .ForMemberSimple(d => d.WorkId, m => m.WorkId)
            .ForMemberSimple(d => d.CrossRevisionId, m => m.CrossRevisionId)
            .ForMemberSimple(d => d.ImageId, m => m.CoverImageId)
            .ForMemberSimple(d => d.Title, m => m.Title)
            .ForMemberSimple(d => d.Description, m => m.Description)
            .ForMemberSimple(d => d.Language, m => m.Language)
            .ForMemberSimple(d => d.Locale, m => new KoboLocaleDto
            {
                LanguageCode = ToIso6392(m.Language)
            })
            .ForMemberSimple(d => d.ISBN, m => m.ISBN)
            .ForMember(d => d.Contributors, opt => opt.MapFrom(m => string.Join(", ", m.Contributors)))
            .ForMemberSimple(d => d.ContributorRoles, m => m.ContributorRoles)
            .ForMemberSimple(d => d.PublisherName, m => m.Publisher != null ? m.Publisher.Name : string.Empty)
            .ForMemberSimple(d => d.PublicationDate, m => m.PublicationDate)
            .ForMember(d => d.SeriesName, opt => opt.MapFrom(m => m.Series != null ? m.Series.Name : string.Empty))
            .ForMember(d => d.SeriesNumber, opt => opt.MapFrom(m => m.Series != null ? m.Series.Number : string.Empty))
            ;

        CreateMap<AppUserChapterRating, KoboReviewDto>()
            .ForMemberSimple(d => d.Id, r => r.Id.ToString())
            .ForMemberSimple(d => d.AuthorDisplayName, r => r.AppUser.UserName)
            .ForMemberSimple(d => d.Body, r => r.Review)
            .ForMemberSimple(d => d.CreationDate, r => r.CreatedUtc)
            .ForMemberSimple(d => d.CrossRevisionId, r => r.ChapterId.ToString())
            .ForMemberSimple(d => d.KoboId, r => r.Id.ToString())
            .ForMemberSimple(d => d.ProductId, r => r.ChapterId.ToString())
            .ForMemberSimple(d => d.PublicationId, r => r.ChapterId.ToString())
            .ForMember(d => d.Rating, opt => opt.MapFrom(c => (int) c.Rating))
            .ForMemberSimple(d => d.RevisionId, r => r.ChapterId.ToString())
            .ForMemberSimple(d => d.Title, r => r.AppUser.UserName + "'s review")
            ;
        CreateMap<ExternalReview, KoboReviewDto>()
            .ForMemberSimple(d => d.Id, r => r.Id.ToString())
            .ForMemberSimple(d => d.AuthorDisplayName, r => r.Username)
            .ForMemberSimple(d => d.Body, r => r.BodyJustText)
            .ForMemberSimple(d => d.CreationDate, r => DateTime.UtcNow)
            .ForMemberSimple(d => d.CrossRevisionId, r => r.ChapterId.ToString())
            .ForMemberSimple(d => d.KoboId, r => r.Id.ToString())
            .ForMemberSimple(d => d.ProductId, r => r.ChapterId.ToString())
            .ForMemberSimple(d => d.PublicationId, r => r.ChapterId.ToString())
            .ForMember(d => d.Rating, opt => opt.MapFrom(c => Math.Max(0, Math.Min(5, (c.Score + 10) / 20))))
            .ForMemberSimple(d => d.RevisionId, r => r.ChapterId.ToString())
            .ForMemberSimple(d => d.Title, r => r.Username + "'s review")
            ;
    }

    /// <summary>
    /// Maps a 2-letter language code to a 3-letter ISO 639-2 code.
    /// Used to populate <see cref="KoboLocaleDto.LanguageCode"/>.
    /// </summary>
    private static string ToIso6392(string? twoLetter) => (twoLetter?.ToLowerInvariant() ?? "") switch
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
        _ => twoLetter,
    };
}
