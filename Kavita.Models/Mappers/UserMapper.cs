using AlephMapper;
using Kavita.Models.DTOs;
using Kavita.Models.DTOs.Account;
using Kavita.Models.DTOs.SideNav;
using Kavita.Models.Entities;
using Kavita.Models.Entities.Enums.UserPreferences;
using Kavita.Models.Entities.User;
using System.Collections.Generic;
using System.Linq;

namespace Kavita.Models.Mappers;

public static partial class UserMapper
{
    [Projectable]
    public static ExternalSourceDto ToExternalSourceDto(AppUserExternalSource source) => new()
    {
        Id = source.Id,
        Name = source.Name,
        Host = source.Host,
        ApiKey = source.ApiKey
    };

    [Projectable(NullConditionalRewrite = NullConditionalRewrite.Rewrite)]
    public static UserDto ToDto(AppUser source) => new()
    {
        Id = source.Id,
        OidcId = source.OidcId,
        Username = source.UserName,
        Email = source.Email,
        ApiKey = source.ApiKey,
        AgeRestriction = ToAgeRestrictionDto(source),
        IdentityProvider = source.IdentityProvider,
        Created = source.Created,
        CreatedUtc = source.CreatedUtc,
        AuthKeys = source.AuthKeys?.Select(ToAuthKeyDto).ToList(),
        Roles = source.UserRoles?.Select(role => role.Role?.Name).ToList(),
        HasCoverImage = source.CoverImageFileId != null
    };

    public static UserPreferencesDto ToPreferencesDto(AppUserPreferences source) => source == null ? null : new()
    {
        Theme = source.Theme?.ToThemeDto(),
        GlobalPageLayoutMode = source.GlobalPageLayoutMode,
        BlurUnreadSummaries = source.BlurUnreadSummaries,
        PromptForDownloadSize = source.PromptForDownloadSize,
        NoTransitions = source.NoTransitions,
        CollapseSeriesRelationships = source.CollapseSeriesRelationships,
        Locale = source.Locale,
        ColorScapeEnabled = source.ColorScapeEnabled,
        DataSaver = source.DataSaver,
        PromptForRereadsAfter = source.PromptForRereadsAfter,
        OnDeckProgressDays = source.OnDeckProgressDays,
        OnDeckUpdateDays = source.OnDeckUpdateDays,
        CustomKeyBinds = source.CustomKeyBinds?.ToDictionary(
            binding => binding.Key, binding => binding.Value ?? []) ?? [],
        AniListScrobblingEnabled = source.AniListScrobblingEnabled,
        WantToReadSync = source.WantToReadSync,
        BookReaderHighlightSlots = source.BookReaderHighlightSlots ?? [],
        SocialPreferences = source.SocialPreferences,
        OpdsPreferences = source.OpdsPreferences,
        KoboSyncPreferences = source.KoboSyncPreferences
    };

    [Projectable]
    public static UserReadingProfileDto ToReadingProfileDto(AppUserReadingProfile source) => new()
    {
        Id = source.Id,
        Name = source.Name,
        Kind = source.Kind,
        // Copy the JSON values after projection so SQLite does not need a collection subquery.
        DeviceIds = new List<int>(source.DeviceIds ?? new List<int>()),
        SeriesIds = new List<int>(source.SeriesIds ?? new List<int>()),
        LibraryIds = new List<int>(source.LibraryIds ?? new List<int>()),
        ReadingDirection = source.ReadingDirection,
        ScalingOption = source.ScalingOption,
        PageSplitOption = source.PageSplitOption,
        ReaderMode = source.ReaderMode,
        AutoCloseMenu = source.AutoCloseMenu,
        ShowScreenHints = source.ShowScreenHints,
        EmulateBook = source.EmulateBook,
        LayoutMode = source.LayoutMode,
        BackgroundColor = source.BackgroundColor,
        SwipeToPaginate = source.SwipeToPaginate,
        AllowAutomaticWebtoonReaderDetection = source.AllowAutomaticWebtoonReaderDetection,
        WidthOverride = source.WidthOverride,
        DisableWidthOverride = source.DisableWidthOverride,
        BookReaderMargin = source.BookReaderMargin,
        BookReaderLineSpacing = source.BookReaderLineSpacing,
        BookReaderFontSize = source.BookReaderFontSize,
        BookReaderFontFamily = source.BookReaderFontFamily,
        BookReaderTapToPaginate = source.BookReaderTapToPaginate,
        BookReaderReadingDirection = source.BookReaderReadingDirection,
        BookReaderWritingStyle = source.BookReaderWritingStyle,
        BookReaderLayoutMode = source.BookReaderLayoutMode,
        BookReaderImmersiveMode = source.BookReaderImmersiveMode,
        BookReaderDisableBookmarkIcon = source.BookReaderDisableBookmarkIcon,
        PdfTheme = source.PdfTheme,
        PdfScrollMode = source.PdfScrollMode,
        PdfSpreadMode = source.PdfSpreadMode,
        BookReaderThemeName = source.BookThemeName
    };

    public static MemberDto ToMemberDto(AppUser source) => new()
    {
        Id = source.Id,
        Username = source.UserName,
        Email = source.Email,
        AgeRestriction = ToAgeRestrictionDto(source),
        Created = source.Created,
        CreatedUtc = source.CreatedUtc,
        LastActive = source.LastActive,
        LastActiveUtc = source.LastActiveUtc,
        Libraries = source.Libraries?.Select(library => LibraryMapper.ToDto(library)).ToList() ?? [],
        IdentityProvider = source.IdentityProvider
    };

    public static MemberInfoDto ToMemberInfoDto(AppUser source) => new()
    {
        Id = source.Id,
        Username = source.UserName,
        Created = source.Created,
        CreatedUtc = source.CreatedUtc
    };

    [Projectable]
    public static AuthKeyDto ToAuthKeyDto(AppUserAuthKey source) => new()
    {
        Id = source.Id,
        Key = source.Key,
        Name = source.Name,
        CreatedAtUtc = source.CreatedAtUtc,
        ExpiresAtUtc = source.ExpiresAtUtc,
        LastAccessedAtUtc = source.LastAccessedAtUtc,
        Provider = source.Provider
    };

    [Projectable]
    public static MemberDto ToMemberListDto(AppUser source) => new()
    {
        Id = source.Id,
        Username = source.UserName,
        Email = source.Email,
        Created = source.Created,
        CreatedUtc = source.CreatedUtc,
        LastActive = source.LastActive,
        LastActiveUtc = source.LastActiveUtc,
        Roles = source.UserRoles.Select(role => role.Role.Name).ToList(),
        IsPending = !source.EmailConfirmed,
        IdentityProvider = source.IdentityProvider,
        AgeRestriction = ToAgeRestrictionDto(source),
        Libraries = source.Libraries.Select(library => ToMemberLibraryDto(library)).ToList()
    };

    private static LibraryDto ToMemberLibraryDto(Library source) => new()
    {
        Id = source.Id,
        Name = source.Name,
        Type = source.Type,
        LastScanned = source.LastScanned,
        Folders = source.Folders.Select(folder => folder.Path).ToList()
    };

    [Projectable]
    public static AgeRestriction ToAgeRestriction(AppUser source) => new()
    {
        AgeRating = source.AgeRestriction,
        IncludeUnknowns = source.AgeRestrictionIncludeUnknowns
    };

    private static AgeRestrictionDto ToAgeRestrictionDto(AppUser user) => new()
    {
        AgeRating = user.AgeRestriction,
        IncludeUnknowns = user.AgeRestrictionIncludeUnknowns
    };
}
