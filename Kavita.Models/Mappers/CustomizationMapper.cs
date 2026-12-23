using AlephMapper;
using Kavita.Models.DTOs.Collection;
using Kavita.Models.DTOs.Dashboard;
using Kavita.Models.DTOs.Filtering.v2;
using Kavita.Models.DTOs.Font;
using Kavita.Models.DTOs.SideNav;
using Kavita.Models.DTOs.Theme;
using Kavita.Models.Entities;
using Kavita.Models.Entities.User;
using System;
using System.Linq;
using Kavita.Models.Entities.Person;
using Kavita.Models.Entities.ReadingLists;

namespace Kavita.Models.Mappers;

public static partial class CustomizationMapper
{
    [Projectable]
    [Adapt(typeof(Volume), typeof(ColorScapeDto), Generate = AdaptGeneration.Expression, Name = "VolumeCoverImageFileToColorScapeDto")]
    [Adapt(typeof(AppUserCollection), typeof(ColorScapeDto), Generate = AdaptGeneration.Expression, Name = "AppUserCollectionCoverImageFileToColorScapeDto")]
    [Adapt(typeof(Series), typeof(ColorScapeDto), Generate = AdaptGeneration.Expression, Name = "SeriesCoverImageFileToColorScapeDto")]
    [Adapt(typeof(Person), typeof(ColorScapeDto), Generate = AdaptGeneration.Expression, Name = "PersonCoverImageFileToColorScapeDto")]
    [Adapt(typeof(ReadingList), typeof(ColorScapeDto), Generate = AdaptGeneration.Expression, Name = "ReadingListCoverImageFileToColorScapeDto")]
    public static ColorScapeDto ChapterCoverImageFileToColorScapeDto(Chapter source) =>
        new (source.CoverImageFile!.PrimaryColor, source.CoverImageFile!.SecondaryColor);

    [Projectable(NullConditionalRewrite = NullConditionalRewrite.Rewrite)]
    public static DashboardStreamDto ToDashboardStreamDto(AppUserDashboardStream source) => new()
    {
        Id = source.Id,
        EntityType = source.SmartFilter?.EntityType ?? FilterEntityType.Series,
        IsProvided = source.IsProvided,
        Name = source.Name,
        Order = source.Order,
        SmartFilterEncoded = source.SmartFilter?.Filter,
        SmartFilterId = source.SmartFilter?.Id ?? 0,
        StreamType = source.StreamType,
        Visible = source.Visible
    };

    [Projectable(NullConditionalRewrite = NullConditionalRewrite.Rewrite)]
    public static SideNavStreamDto ToSideNavStreamDto(AppUserSideNavStream source) => new()
    {
        Id = source.Id,
        EntityType = source.SmartFilter?.EntityType ?? FilterEntityType.Series,
        ExternalSourceId = source.ExternalSourceId ?? 0,
        IsProvided = source.IsProvided,
        LibraryId = source.LibraryId ?? 0,
        Name = source.Name,
        Order = source.Order,
        SmartFilterEncoded = source.SmartFilter?.Filter,
        SmartFilterId = source.SmartFilter?.Id ?? 0,
        StreamType = source.StreamType,
        Visible = source.Visible
    };

    [Projectable]
    public static AppUserCollectionDto ToCollectionDto(AppUserCollection source) => new()
    {
        Id = source.Id,
        AgeRating = source.AgeRating,
        CoverImageLocked = source.CoverImageLocked,
        HasCoverImage = source.CoverImageFileId != null,
        ItemCount = source.Items.Count,
        LastSyncUtc = source.LastSyncUtc,
        MissingSeriesFromSource = source.MissingSeriesFromSource,
        Owner = source.AppUser.UserName,
        Promoted = source.Promoted,
        Source = source.Source,
        SourceUrl = source.SourceUrl,
        Summary = source.Summary,
        Title = source.Title,
        TotalSourceCount = source.TotalSourceCount
    };

    [Projectable]
    public static SiteThemeDto ToThemeDto(this SiteTheme source) => new()
    {
        Id = source.Id,
        Author = source.Author,
        CompatibleVersion = source.CompatibleVersion,
        Description = source.Description,
        FileName = source.FileName,
        IsDefault = source.IsDefault,
        Name = source.Name,
        NormalizedName = source.NormalizedName,
        PreviewUrls = (source.PreviewUrls ?? string.Empty).Split('|', StringSplitOptions.TrimEntries).ToList(),
        Provider = source.Provider,
    };

    [Projectable]
    public static EpubFontDto ToFontDto(this EpubFont source) => new()
    {
        Id = source.Id,
        Family = source.Family,
        FileName = source.FileName,
        Name = source.Name,
        Provider = source.Provider,
        Style = source.Style,
        Weight = source.Weight
    };

    [Projectable]
    public static SmartFilterDto ToSmartFilterDto(AppUserSmartFilter source) => new()
    {
        Id = source.Id,
        EntityType = source.EntityType,
        Filter = source.Filter,
        Name = source.Name,
    };

    public static AppUserDashboardStream Clone(AppUserDashboardStream source) => new()
    {
        Id = source.Id,
        AppUser = source.AppUser,
        AppUserId = source.AppUserId,
        IsProvided = source.IsProvided,
        Name = source.Name,
        Order = source.Order,
        SmartFilter = source.SmartFilter,
        StreamType = source.StreamType,
        Visible = source.Visible,
    };

    public static AppUserSideNavStream Clone(AppUserSideNavStream source) => new()
    {
        Id = source.Id,
        AppUser = source.AppUser,
        AppUserId = source.AppUserId,
        ExternalSourceId = source.ExternalSourceId,
        IsProvided = source.IsProvided,
        LibraryId = source.LibraryId,
        Name = source.Name,
        Order = source.Order,
        SmartFilter = source.SmartFilter,
        StreamType = source.StreamType,
        Visible = source.Visible
    };
}
