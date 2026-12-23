using Kavita.Models.DTOs.KavitaPlus.Metadata;
using Kavita.Models.DTOs.Settings;
using Kavita.Models.Entities;
using Kavita.Models.Entities.MetadataMatching;
using System.Linq;

namespace Kavita.Models.Mappers;

public static class SettingsMapper
{
    private static MetadataFieldMappingDto ToFieldMappingDto(MetadataFieldMapping source) => new()
    {
        Id = source.Id,
        SourceType = source.SourceType,
        DestinationType = source.DestinationType,
        SourceValue = source.SourceValue,
        DestinationValue = source.DestinationValue,
        ExcludeFromSource = source.ExcludeFromSource
    };

    public static MetadataSettingsDto ToMetadataSettingsDto(MetadataSettings source) => new()
    {
        Enabled = source.Enabled,
        EnableExtendedMetadataProcessing = source.EnableExtendedMetadataProcessing,
        EnableSummary = source.EnableSummary,
        EnablePublicationStatus = source.EnablePublicationStatus,
        EnableAgeRating = source.EnableAgeRating,
        EnableRelationships = source.EnableRelationships,
        EnablePeople = source.EnablePeople,
        EnableStartDate = source.EnableStartDate,
        EnableLocalizedName = source.EnableLocalizedName,
        EnableName = source.EnableName,
        EnableCoverImage = source.EnableCoverImage,
        EnableChapterSummary = source.EnableChapterSummary,
        EnableChapterReleaseDate = source.EnableChapterReleaseDate,
        EnableChapterTitle = source.EnableChapterTitle,
        EnableChapterPublisher = source.EnableChapterPublisher,
        EnableChapterCoverImage = source.EnableChapterCoverImage,
        EnableVolumeCoverImage = source.EnableVolumeCoverImage,
        EnableGenres = source.EnableGenres,
        EnableTags = source.EnableTags,
        FirstLastPeopleNaming = source.FirstLastPeopleNaming,
        ExternalAgeRatingMappings = source.ExternalAgeRatingMappings ?? [],
        LibraryLanguageTitleOverrides = source.LibraryLanguageTitleOverrides?.ToDictionary(
            entry => entry.Key, entry => ToSeriesNameLanguageDto(entry.Value)) ?? [],
        Overrides = source.Overrides?.ToList() ?? [],
        PersonRoles = source.PersonRoles?.ToList() ?? [],
        FilterAboveWeight = source.FilterAboveWeight,
        Blacklist = source.Blacklist?.ToList() ?? [],
        Whitelist = source.Whitelist?.ToList() ?? [],
        AgeRatingMappings = source.AgeRatingMappings ?? [],
        FieldMappings = source.FieldMappings?.Select(ToFieldMappingDto).ToList() ?? [],
        GlobalLanguageTitleSettings = new SeriesNameLanguageDto
        {
            Name = source.GlobalNameLanguages ?? string.Empty,
            LocalizedName = source.GlobalLocalizedNameLanguages ?? string.Empty
        }
    };

    private static SeriesNameLanguageDto ToSeriesNameLanguageDto(SeriesNameLanguage source) => new()
    {
        Name = source.Name,
        LocalizedName = source.LocalizedName
    };

    public static OidcPublicConfigDto ToOidcPublicConfigDto(OidcConfigDto source) => new()
    {
        AutoLogin = source.AutoLogin,
        DisablePasswordAuthentication = source.DisablePasswordAuthentication,
        ProviderName = source.ProviderName,
        Enabled = source.Enabled
    };
}
