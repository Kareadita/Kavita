using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Kavita.API.Database;
using Kavita.API.Repositories;
using Kavita.API.Services;
using Kavita.Common;
using Kavita.Common.EnvironmentInfo;
using Kavita.Common.Extensions;
using Kavita.Common.Helpers;
using Kavita.Database.Extensions.Filters.v3;
using Kavita.Models.DTOs.Filtering.v2;
using Kavita.Models.DTOs.Filtering.v2.FilterFields;
using Kavita.Models.DTOs.Filtering.v3;
using Kavita.Models.DTOs.JumpBar;
using Kavita.Models.Entities.Enums;
using Kavita.Models.Entities.Enums.ReadingList;
using Kavita.Models.Filtering;
using Microsoft.Extensions.Caching.Memory;
using static Kavita.Models.DTOs.Filtering.v2.FilterComparison;

namespace Kavita.Services;

public class FilterService(IUnitOfWork unitOfWork, ILocalizationService localizationService, IMemoryCache cache) : IFilterService
{
    private static readonly MemoryCacheEntryOptions CacheOptions = new MemoryCacheEntryOptions()
        .SetSize(1)
        .SetAbsoluteExpiration(TimeSpan.FromHours(24));

    public async Task<FieldCatalogueDto> GetCatalogue(int userId, bool isAdmin, CancellationToken ct = default)
    {
        var locale = await unitOfWork.UserRepository.GetLocale(userId, ct);
        var version = BuildInfo.Version.ToString();

        var cacheKey = $"filter-catalogue_{version}_{locale}_{isAdmin}";
        if (cache.TryGetValue(cacheKey, out FieldCatalogueDto? cached) && cached != null) return cached;

        var catalogue = await BuildCatalogue(version, locale, isAdmin);
        cache.Set(cacheKey, catalogue, CacheOptions);

        return catalogue;
    }

    public async Task<PagedList<FilterOptionDto>> GetOptions(int userId, FilterOptionsRequestDto request, CancellationToken ct = default)
    {
        if (SeriesFieldTable.ByKey.GetValueOrDefault(request.Field) is { Options: FilterOptionSource.Search } seriesRow)
        {
            return await GetSeriesOptions(userId, SeriesFieldKeys.FieldsByKey[request.Field], seriesRow, request, ct);
        }

        if (ChapterFieldTable.ByKey.GetValueOrDefault(request.Field) is { Options: FilterOptionSource.Search } chapterRow)
        {
            return await GetChapterOptions(userId, ChapterFieldKeys.FieldsByKey[request.Field], chapterRow, request, ct);
        }

        if (ReadingListFieldTable.ByKey.GetValueOrDefault(request.Field) is { Options: FilterOptionSource.Search } readingListRow)
        {
            return await GetReadingListOptions(userId, ReadingListFieldKeys.FieldsByKey[request.Field], readingListRow, request, ct);
        }

        if (PersonFieldKeys.FieldsByKey.GetValueOrDefault(request.Field) == PersonFilterField.Library)
        {
            return await unitOfWork.LibraryRepository.GetFilterOptionsAsync(userId, request.Query, ParseIds(request.Ids), Page(request), ct);
        }

        if (AnnotationFieldKeys.FieldsByKey.TryGetValue(request.Field, out var annotationField))
        {
            return await GetAnnotationOptions(userId, annotationField, request, ct);
        }

        throw new KavitaException("smart-filter-invalid");
    }

    public Task<int> GetCount(int userId, FilterV3RequestDto request, QueryContext context = QueryContext.None, CancellationToken ct = default)
    {
        return request.Filter.Entity switch
        {
            FilterEntityType.Series => unitOfWork.SeriesRepository.GetFilterCountAsync(userId, request, context, ct),
            FilterEntityType.Chapter => unitOfWork.ChapterRepository.GetFilterCountAsync(userId, request, context, ct),
            FilterEntityType.ReadingList => unitOfWork.ReadingListRepository.GetFilterCountAsync(userId, request, ct),
            FilterEntityType.Person => unitOfWork.PersonRepository.GetFilterCountAsync(userId, request, ct),
            FilterEntityType.Annotation => unitOfWork.AnnotationRepository.GetFilterCountAsync(userId, request, ct),
            _ => throw new KavitaException("smart-filter-entity-not-supported"),
        };
    }

    public async Task<List<JumpKeyDto>> GetJumpKeys(int userId, FilterV3RequestDto request, QueryContext context = QueryContext.None,
        CancellationToken ct = default)
    {
        return request.Filter.Entity switch
        {
            FilterEntityType.Series => await unitOfWork.SeriesRepository.GetFilterJumpKeysAsync(userId, request, context, ct),
            FilterEntityType.ReadingList => await unitOfWork.ReadingListRepository.GetFilterJumpKeysAsync(userId, request, ct),
            FilterEntityType.Person => await unitOfWork.PersonRepository.GetFilterJumpKeysAsync(userId, request, ct),
            FilterEntityType.Chapter => await unitOfWork.ChapterRepository.GetFilterJumpKeysAsync(userId, request, context, ct),
            FilterEntityType.Annotation => await unitOfWork.AnnotationRepository.GetFilterJumpKeysAsync(userId, request, ct),
            _ => throw new KavitaException("smart-filter-entity-not-supported"),
        };
    }

    private async Task<PagedList<FilterOptionDto>> GetAnnotationOptions(int userId, AnnotationFilterField field, FilterOptionsRequestDto request,
        CancellationToken ct)
    {
        var page = Page(request);
        var ids = ParseIds(request.Ids);

        return field switch
        {
            AnnotationFilterField.Owner or AnnotationFilterField.LikedBy =>
                await unitOfWork.AnnotationRepository.GetOwnerFilterOptionsAsync(userId, request.Query, ids, page, ct),
            AnnotationFilterField.Library => await unitOfWork.LibraryRepository.GetFilterOptionsAsync(userId, request.Query, ids, page, ct),
            AnnotationFilterField.Series => await unitOfWork.AnnotationRepository.GetSeriesFilterOptionsAsync(userId, request.Query, ids, page, ct),
            AnnotationFilterField.HighlightSlot => await GetHighlightSlotOptions(userId, ids, ct),
            _ => throw new KavitaException("smart-filter-invalid"),
        };
    }

    /// <remarks>Slots are the user's own book reader slots, stored from 0 and shown from 1</remarks>
    private async Task<PagedList<FilterOptionDto>> GetHighlightSlotOptions(int userId, IList<int>? ids, CancellationToken ct)
    {
        var locale = await unitOfWork.UserRepository.GetLocale(userId, ct);
        var preferences = await unitOfWork.UserRepository.GetPreferencesForUser(userId, ct);

        var options = new List<FilterOptionDto>();
        foreach (var slot in preferences.BookReaderHighlightSlots.OrderBy(s => s.SlotNumber))
        {
            if (ids != null && !ids.Contains(slot.SlotNumber)) continue;
            options.Add(new FilterOptionDto(slot.SlotNumber.ToString(CultureInfo.InvariantCulture),
                await localizationService.GetAsync(locale, "filter-option.highlightSlot", slot.SlotNumber + 1)));
        }

        return PagedList<FilterOptionDto>.Create(options, options.Count, 1, Math.Max(options.Count, 1));
    }

    private async Task<PagedList<FilterOptionDto>> GetReadingListOptions(int userId, ReadingListFilterField field, FilterFieldDefinition row,
        FilterOptionsRequestDto request, CancellationToken ct)
    {
        var page = Page(request);
        var ids = ParseIds(request.Ids);

        return field switch
        {
            _ when row.Role is { } role => await unitOfWork.PersonRepository.GetFilterOptionsAsync(userId, FilterEntityType.ReadingList, role,
                request.Query, ids, page, ct),
            ReadingListFilterField.Tags => await unitOfWork.ReadingListRepository.GetTagFilterOptionsAsync(userId, request.Query, ids, page, ct),
            ReadingListFilterField.Owner => await unitOfWork.ReadingListRepository.GetOwnerFilterOptionsAsync(userId, request.Query, ids, page, ct),
            _ => throw new ArgumentOutOfRangeException(nameof(field), field, null),
        };
    }

    private async Task<PagedList<FilterOptionDto>> GetSeriesOptions(int userId, SeriesFilterField field, FilterFieldDefinition row,
        FilterOptionsRequestDto request, CancellationToken ct)
    {
        var page = Page(request);
        if (field == SeriesFilterField.Languages) return await GetLanguageOptions(userId, FilterEntityType.Series, request, page, ct);

        var ids = ParseIds(request.Ids);

        return field switch
        {
            _ when row.Role is { } role => await unitOfWork.PersonRepository.GetFilterOptionsAsync(userId, FilterEntityType.Series, role,
                request.Query, ids, page, ct),
            SeriesFilterField.People => await unitOfWork.PersonRepository.GetFilterOptionsAsync(userId, FilterEntityType.Series, null,
                request.Query, ids, page, ct),
            SeriesFilterField.Genres => await unitOfWork.GenreRepository.GetFilterOptionsAsync(userId, FilterEntityType.Series, request.Query, ids, page, ct),
            SeriesFilterField.Tags => await unitOfWork.TagRepository.GetFilterOptionsAsync(userId, FilterEntityType.Series, request.Query, ids, page, ct),
            SeriesFilterField.CollectionTags => await unitOfWork.CollectionTagRepository.GetFilterOptionsAsync(userId, request.Query, ids, page, ct),
            SeriesFilterField.ReadingLists => await unitOfWork.ReadingListRepository.GetFilterOptionsAsync(userId, request.Query, ids, page, ct),
            SeriesFilterField.Series => await unitOfWork.SeriesRepository.GetFilterOptionsAsync(userId, request.Query, ids, page, ct),
            SeriesFilterField.Libraries => await unitOfWork.LibraryRepository.GetFilterOptionsAsync(userId, request.Query, ids, page, ct),
            _ => throw new ArgumentOutOfRangeException(nameof(field), field, null),
        };
    }

    private async Task<PagedList<FilterOptionDto>> GetChapterOptions(int userId, ChapterFilterField field, FilterFieldDefinition row,
        FilterOptionsRequestDto request, CancellationToken ct)
    {
        var page = Page(request);
        if (field == ChapterFilterField.Language) return await GetLanguageOptions(userId, FilterEntityType.Chapter, request, page, ct);

        var ids = ParseIds(request.Ids);

        return field switch
        {
            ChapterFilterField.People => await unitOfWork.PersonRepository.GetFilterOptionsAsync(userId, FilterEntityType.Chapter, null,
                request.Query, ids, page, ct),
            _ when row.Role is { } role => await unitOfWork.PersonRepository.GetFilterOptionsAsync(userId, FilterEntityType.Chapter, role,
                request.Query, ids, page, ct),
            ChapterFilterField.Genres => await unitOfWork.GenreRepository.GetFilterOptionsAsync(userId, FilterEntityType.Chapter, request.Query, ids, page, ct),
            ChapterFilterField.Tags => await unitOfWork.TagRepository.GetFilterOptionsAsync(userId, FilterEntityType.Chapter, request.Query, ids, page, ct),
            ChapterFilterField.ReadingLists => await unitOfWork.ReadingListRepository.GetFilterOptionsAsync(userId, request.Query, ids, page, ct),
            _ => throw new ArgumentOutOfRangeException(nameof(field), field, null),
        };
    }

    private static UserParams Page(FilterOptionsRequestDto request)
    {
        return request.Ids != null ? UserParams.Infinite : new UserParams { PageNumber = request.PageNumber, PageSize = request.PageSize };
    }

    private async Task<FieldCatalogueDto> BuildCatalogue(string version, string locale, bool isAdmin)
    {
        var seriesRows = SeriesFieldTable.Rows.Values.Where(row => isAdmin || !row.AdminOnly).ToList();
        var chapterRows = ChapterFieldTable.Rows.Values.Where(row => isAdmin || !row.AdminOnly).ToList();
        var readingListRows = ReadingListFieldTable.Rows.Values.Where(row => isAdmin || !row.AdminOnly).ToList();
        var personRows = PersonFieldTable.Rows.Values.Where(row => isAdmin || !row.AdminOnly).ToList();
        var annotationRows = AnnotationFieldTable.Rows.Values.Where(row => isAdmin || !row.AdminOnly).ToList();
        var allRows = seriesRows.Concat(chapterRows).Concat(readingListRows).Concat(personRows).Concat(annotationRows).ToList();

        var fieldLabels = new Dictionary<string, string>();
        foreach (var row in allRows)
        {
            fieldLabels[row.Key] = await Label(locale, $"filter-field.{row.Key}");
        }

        var seriesSorts = SeriesFieldKeys.Sorts
            .Where(s => isAdmin || !SeriesFieldTable.AdminOnlySorts.Contains(s.Key))
            .Select(s => new SortRow(s.Value, SeriesFieldTable.KavitaPlusSorts.Contains(s.Key)));
        var chapterSorts = ChapterFieldKeys.Sorts.Select(s => new SortRow(s.Value, ChapterFieldTable.KavitaPlusSorts.Contains(s.Key),
            s.Key == ChapterSortField.ReadingListOrder ? ChapterFieldKeys.Fields[ChapterFilterField.ReadingLists] : null));
        var readingListSorts = ReadingListFieldKeys.Sorts.Values.Select(key => new SortRow(key, false));
        var personSorts = PersonFieldKeys.Sorts.Values.Select(key => new SortRow(key, false));
        var annotationSorts = AnnotationFieldKeys.Sorts.Values.Select(key => new SortRow(key, false));

        var entities = new List<FilterEntityCatalogueDto>
        {
            await EntityCatalogue(locale, FilterEntityType.Series, seriesRows, seriesSorts, fieldLabels),
            await EntityCatalogue(locale, FilterEntityType.Chapter, chapterRows, chapterSorts, fieldLabels),
            await EntityCatalogue(locale, FilterEntityType.ReadingList, readingListRows, readingListSorts, fieldLabels),
            await EntityCatalogue(locale, FilterEntityType.Person, personRows, personSorts, fieldLabels),
            await EntityCatalogue(locale, FilterEntityType.Annotation, annotationRows, annotationSorts, fieldLabels),
        };

        var categories = new List<FilterCategoryOptionDto>();
        foreach (var category in Enum.GetValues<FilterFieldCategory>().Where(c => allRows.Any(row => row.Category == c)))
        {
            categories.Add(new FilterCategoryOptionDto { Value = category, Label = await Label(locale, $"filter-category.{Camel(category)}") });
        }

        return new FieldCatalogueDto
        {
            Version = version,
            Locale = locale,
            Categories = categories,
            Entities = entities,
        };
    }

    /// <summary>
    /// The comparisons the field offers, worded for its value type: Contains is "is any of" on genres, Equal is "exactly" on pages
    /// </summary>
    private async Task<IList<FilterComparisonOptionDto>> ComparisonOptions(string locale, FilterFieldDefinition row)
    {
        var wording = Wording(row.ValueType);

        var options = new List<FilterComparisonOptionDto>();
        foreach (var comparison in row.Comparisons
                     .Where(c => FilterComparisonSets.Offered(row.ValueType, c) == c)
                     .OrderBy(c => Array.IndexOf(wording.Order, c)))
        {
            var key = comparison is IsEmpty or IsNotEmpty ? Camel(comparison) : $"{wording.Name}.{Camel(comparison)}";
            options.Add(new FilterComparisonOptionDto { Value = comparison, Label = await Label(locale, $"filter-comparison.{key}") });
        }

        return options;
    }

    private static ComparisonWording Wording(FilterValueType valueType)
    {
        return valueType switch
        {
            FilterValueType.Text => new ComparisonWording("text",
                [Matches, Equal, NotEqual, BeginsWith, EndsWith, IsEmpty, IsNotEmpty]),
            FilterValueType.Number or FilterValueType.FileSize or FilterValueType.Days => new ComparisonWording("number",
                [LessThan, LessThanEqual, GreaterThan, GreaterThanEqual, Equal, NotEqual, IsEmpty, IsNotEmpty]),
            FilterValueType.Date => new ComparisonWording("date",
                [IsAfter, IsBefore, GreaterThanEqual, LessThanEqual, Equal, NotEqual, IsInLast, IsNotInLast, IsEmpty, IsNotEmpty]),
            FilterValueType.Year => new ComparisonWording("year",
                [Equal, NotEqual, IsAfter, IsBefore, GreaterThanEqual, LessThanEqual, IsInLast, IsNotInLast, IsEmpty, IsNotEmpty]),
            FilterValueType.Boolean => new ComparisonWording("boolean", [Equal]),
            FilterValueType.IdList or FilterValueType.EnumList or FilterValueType.TextList or FilterValueType.FieldList => new ComparisonWording("list",
                [Contains, MustContains, NotContains, LessThan, LessThanEqual, GreaterThan, GreaterThanEqual, Matches, IsEmpty, IsNotEmpty]),
            _ => throw new ArgumentOutOfRangeException(nameof(valueType), valueType, null),
        };
    }

    private async Task<FilterEntityCatalogueDto> EntityCatalogue(string locale, FilterEntityType entity, IList<FilterFieldDefinition> rows,
        IEnumerable<SortRow> sortRows, Dictionary<string, string> fieldLabels)
    {
        var byLabel = LabelComparer(locale);

        var fields = new List<FieldDefinitionDto>();
        foreach (var row in rows)
        {
            fields.Add(new FieldDefinitionDto
            {
                Key = row.Key,
                Label = fieldLabels[row.Key],
                Category = row.Category,
                ValueType = row.ValueType,
                Comparisons = await ComparisonOptions(locale, row),
                Options = new FieldOptionsDto
                {
                    Source = row.Options,
                    Values = row.Options == FilterOptionSource.Inline ? await InlineOptions(locale, row, fieldLabels) : [],
                },
                Hint = row.HasHint ? await Label(locale, $"filter-hint.{row.Key}") : null,
                RequiresKavitaPlus = row.RequiresKavitaPlus,
            });
        }

        var sorts = new List<FilterSortOptionDto>();
        foreach (var sort in sortRows)
        {
            sorts.Add(new FilterSortOptionDto
            {
                Value = sort.Key,
                Label = await Label(locale, $"filter-sort.{sort.Key}"),
                RequiresKavitaPlus = sort.RequiresKavitaPlus,
                RequiresField = sort.RequiresField,
            });
        }

        return new FilterEntityCatalogueDto
        {
            Value = entity,
            Label = await Label(locale, $"filter-entity.{Camel(entity)}"),
            Fields = fields.OrderBy(f => f.Category).ThenBy(f => f.Label, byLabel).ToList(),
            Sorts = sorts.OrderBy(s => s.Label, byLabel).ToList(),
        };
    }

    private async Task<IList<FilterOptionDto>> InlineOptions(string locale, FilterFieldDefinition row, Dictionary<string, string> fieldLabels)
    {
        if (row.ValueType == FilterValueType.Boolean)
        {
            return
            [
                new FilterOptionDto("true", await Label(locale, $"filter-option.{row.Key}.true")),
                new FilterOptionDto("false", await Label(locale, $"filter-option.{row.Key}.false")),
            ];
        }

        if (ReadingListFieldKeys.FieldsByKey.TryGetValue(row.Key, out var readingListField))
        {
            return readingListField == ReadingListFilterField.Provider
                ? await EnumOptions<ReadingListProvider>(locale)
                : throw new InvalidOperationException($"{row.Key} is inline but has no option list");
        }

        if (PersonFieldKeys.FieldsByKey.TryGetValue(row.Key, out var personField))
        {
            return personField == PersonFilterField.Role
                ? await EnumOptions<PersonRole>(locale)
                : throw new InvalidOperationException($"{row.Key} is inline but has no option list");
        }

        return SeriesFieldKeys.FieldsByKey[row.Key] switch
        {
            SeriesFilterField.AgeRating => await EnumOptions<AgeRating>(locale),
            SeriesFilterField.Formats => await EnumOptions<MangaFormat>(locale),
            SeriesFilterField.PublicationStatus => await EnumOptions<PublicationStatus>(locale),
            SeriesFilterField.Provider => await EnumOptions<MetadataProvider>(locale),
            SeriesFilterField.Missing => SeriesFieldTable.MissingOptions
                .Where(fieldLabels.ContainsKey)
                .Select(key => new FilterOptionDto(key, fieldLabels[key]))
                .OrderBy(option => option.Label, LabelComparer(locale))
                .ToList(),
            _ => throw new InvalidOperationException($"{row.Key} is inline but has no option list"),
        };
    }

    private async Task<IList<FilterOptionDto>> EnumOptions<TEnum>(string locale) where TEnum : struct, Enum
    {
        var options = new List<FilterOptionDto>();
        foreach (var value in Enum.GetValues<TEnum>())
        {
            var label = await Label(locale, $"filter-option.{Camel(typeof(TEnum).Name)}.{Camel(value)}");
            options.Add(new FilterOptionDto(Convert.ToInt32(value).ToString(CultureInfo.InvariantCulture), label));
        }

        return options;
    }

    private async Task<PagedList<FilterOptionDto>> GetLanguageOptions(int userId, FilterEntityType entity, FilterOptionsRequestDto request,
        UserParams page, CancellationToken ct)
    {
        var locale = await unitOfWork.UserRepository.GetLocale(userId, ct);
        var codes = await unitOfWork.LibraryRepository.GetLanguageCodesForUserAsync(userId, entity, ct);
        var labelCulture = locale.ToLocaleCulture() ?? CultureInfo.InvariantCulture;
        var query = request.Query?.Trim() ?? string.Empty;

        var options = codes
            .GroupBy(code => code.ToLowerInvariant())
            .Select(spellings => spellings.FirstOrDefault(code => code == spellings.Key) ?? spellings.First())
            .Select(code => new FilterOptionDto(code, LanguageName(code, labelCulture)))
            .Where(o => request.Ids == null || request.Ids.Contains(o.Value, StringComparer.OrdinalIgnoreCase))
            .Where(o => request.Ids != null || query.Length == 0
                        || o.Label.Contains(query, StringComparison.CurrentCultureIgnoreCase)
                        || o.Value.Contains(query, StringComparison.OrdinalIgnoreCase))
            .OrderBy(o => o.Label, LabelComparer(locale))
            .ToList();

        return PagedList<FilterOptionDto>.Create(options.Skip((page.PageNumber - 1) * page.PageSize).Take(page.PageSize),
            options.Count, page);
    }

    private static string LanguageName(string code, CultureInfo labelCulture)
    {
        CultureInfo language;
        try
        {
            language = CultureInfo.GetCultureInfo(code);
        }
        catch (CultureNotFoundException)
        {
            return code;
        }

        // DisplayName is written in the current UI culture, so switch to the user's for the call
        var previous = CultureInfo.CurrentUICulture;
        try
        {
            CultureInfo.CurrentUICulture = labelCulture;
            return language.DisplayName;
        }
        finally
        {
            CultureInfo.CurrentUICulture = previous;
        }
    }

    private static List<int>? ParseIds(IList<string>? ids)
    {
        if (ids == null) return null;

        var parsed = new List<int>(ids.Count);
        foreach (var id in ids)
        {
            if (!int.TryParse(id, NumberStyles.None, CultureInfo.InvariantCulture, out var value))
            {
                throw new KavitaException("smart-filter-invalid");
            }

            parsed.Add(value);
        }

        return parsed;
    }

    private Task<string> Label(string locale, string key)
    {
        return localizationService.GetAsync(locale, key);
    }

    private static string Camel<TEnum>(TEnum value) where TEnum : struct, Enum
    {
        return Camel(value.ToString());
    }

    private static string Camel(string name)
    {
        return JsonNamingPolicy.CamelCase.ConvertName(name);
    }

    internal static StringComparer LabelComparer(string locale)
    {
        return locale.ToLocaleCulture() is { } culture
            ? StringComparer.Create(culture, CompareOptions.IgnoreCase)
            : StringComparer.InvariantCultureIgnoreCase;
    }

    private sealed record SortRow(string Key, bool RequiresKavitaPlus, string? RequiresField = null);

    /// <param name="Name">The part of the <c>filter-comparison.</c> locale key that names the group of labels</param>
    /// <param name="Order">Display order. A comparison a field offers has to be listed</param>
    private sealed record ComparisonWording(string Name, FilterComparison[] Order);
}
