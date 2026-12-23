using System;
using System.Linq;
using AlephMapper;
using Kavita.Common.Helpers;
using Kavita.Models.DTOs;
using Kavita.Models.DTOs.Recommendation;
using Kavita.Models.DTOs.SeriesDetail;
using Kavita.Models.Entities;
using Kavita.Models.Entities.Enums;
using Kavita.Models.Entities.Metadata;
using Kavita.Models.Entities.Person;
using Kavita.Models.Entities.User;

namespace Kavita.Models.Mappers;

public static partial class ReviewMapper
{
    [Projectable]
    public static UserReviewDto ToSeriesReviewDto(AppUserRating source) => new()
    {
        SeriesId = source.SeriesId,
        Rating = source.Rating,
        LibraryId = source.Series == null ? 0 : source.Series.LibraryId,
        Body = source.Review,
        UserId = source.AppUser == null ? 0 : source.AppUser.Id,
        Username = source.AppUser == null ? null : source.AppUser.UserName
    };

    [Projectable]
    public static UserReviewDto ToChapterReviewDto(AppUserChapterRating source) => new()
    {
        SeriesId = source.SeriesId,
        ChapterId = source.ChapterId,
        Rating = source.Rating,
        LibraryId = source.Series == null ? 0 : source.Series.LibraryId,
        Body = source.Review,
        Username = source.AppUser == null ? null : source.AppUser.UserName
    };

    [Projectable]
    public static RatingDto ToRatingDto(ExternalRating source) => new()
    {
        AverageScore = source.AverageScore,
        Provider = source.Provider,
        Authority = source.Authority,
        ProviderUrl = source.ProviderUrl
    };

    public static ExternalRating ToExternalRating(RatingDto source) => new()
    {
        AverageScore = source.AverageScore,
        Provider = source.Provider,
        Authority = source.Authority,
        ProviderUrl = source.ProviderUrl
    };

    [Projectable]
    public static UserReviewDto ToExternalReviewDto(ExternalReview source) => new()
    {
        Tagline = source.Tagline,
        Body = source.Body,
        BodyJustText = source.BodyJustText,
        SeriesId = source.SeriesId,
        ChapterId = source.ChapterId,
        Username = source.Username,
        TotalVotes = source.TotalVotes,
        Rating = source.Rating,
        RawBody = source.RawBody,
        Score = source.Score,
        SiteUrl = source.SiteUrl,
        Provider = source.Provider,
        Authority = source.Authority,
        IsExternal = true
    };

    public static ExternalReview ToExternalReview(UserReviewDto source) => new()
    {
        Tagline = source.Tagline,
        Body = source.Body,
        BodyJustText = HtmlHelper.GetCharacters(source.Body),
        RawBody = source.RawBody,
        Provider = source.Provider,
        Authority = source.Authority,
        SiteUrl = source.SiteUrl,
        Username = source.Username,
        Rating = Convert.ToInt32(source.Rating),
        Score = source.Score,
        TotalVotes = source.TotalVotes,
        SeriesId = source.SeriesId,
        ChapterId = source.ChapterId
    };

    public static ExternalSeriesDto ToExternalSeriesDto(ExternalRecommendation source) => new()
    {
        Name = source.Name,
        CoverUrl = source.CoverUrl,
        Url = source.Url,
        Summary = source.Summary,
        AniListId = source.AniListId,
        MangaBakaId = source.MangaBakaId,
        MalId = source.MalId,
        HardcoverId = source.HardCoverId,
        Provider = source.Provider,
        MetadataProvider = source.MetadataProvider,
        RecommendationSource = source.RecommendationSource,
        AgeRating = source.AgeRating
    };

    [Projectable]
    public static UserReviewExtendedDto ToExtendedSeriesReviewDto(AppUserRating source) => new()
    {
        Id = source.Id,
        SeriesId = source.SeriesId,
        Rating = source.Rating,
        Series = SeriesMapper.ToDto(source.Series, 0),
        CreatedUtc = source.CreatedUtc,
        Body = source.Review,
        ChapterId = null,
        LibraryId = source.Series.LibraryId,
        Username = source.AppUser.UserName,
        Writers = source.Series.Metadata.People
            .Where(credit => credit.Role == PersonRole.Writer)
            .OrderBy(credit => credit.OrderWeight)
            .Select(credit => MetadataMapper.ToPersonDto(credit.Person))
            .ToList(),
        Chapter = null
    };

    [Projectable]
    public static UserReviewExtendedDto ToExtendedChapterReviewDto(AppUserChapterRating source) => new()
    {
        Id = source.Id,
        SeriesId = source.SeriesId,
        ChapterId = source.ChapterId,
        Rating = source.Rating,
        Series = SeriesMapper.ToDto(source.Series, 0),
        Chapter = source.Chapter == null ? null : ChapterMapper.ToDto(source.Chapter, 0),
        CreatedUtc = source.CreatedUtc,
        Body = source.Review,
        LibraryId = source.Series.LibraryId,
        Username = source.AppUser.UserName,
        Writers = source.Chapter.People
            .Where(credit => credit.Role == PersonRole.Writer)
            .OrderBy(credit => credit.OrderWeight)
            .Select(credit => MetadataMapper.ToPersonDto(credit.Person))
            .ToList()
    };

    [Projectable]
    public static UserRatingAndReviewDto ToRatingAndReviewDto(AppUserRating source) => new()
    {
        Rating = source.Rating,
        Review = source.Review,
        HasBeenRated = source.HasBeenRated
    };
}
