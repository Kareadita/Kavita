using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Kavita.API.Database;
using Kavita.API.Services;
using Kavita.Common.EnvironmentInfo;
using Kavita.Database.Extensions.Filters.v3;
using Kavita.Models.DTOs.Filtering.v2;
using Kavita.Models.DTOs.Filtering.v3;
using Kavita.Models.Entities.Enums;
using Kavita.Models.Filtering;
using Microsoft.Extensions.Caching.Memory;
using static Kavita.Models.DTOs.Filtering.v2.FilterComparison;

namespace Kavita.Services;

public class FilterCatalogueService(IUnitOfWork unitOfWork, ILocalizationService localizationService, IMemoryCache cache)
    : IFilterCatalogueService
{
    internal static readonly FilterComparison[] ComparisonOrder =
    [
        Equal, NotEqual, GreaterThan, GreaterThanEqual, LessThan, LessThanEqual,
        Contains, MustContains, NotContains, BeginsWith, EndsWith, Matches,
        IsBefore, IsAfter, IsInLast, IsNotInLast, IsEmpty, IsNotEmpty,
    ];

    private static readonly MemoryCacheEntryOptions CacheOptions = new MemoryCacheEntryOptions()
        .SetSize(1)
        .SetAbsoluteExpiration(TimeSpan.FromHours(24));

    public async Task<FieldCatalogueDto> GetCatalogue(int userId, bool isAdmin, CancellationToken ct = default)
    {
        var locale = await unitOfWork.UserRepository.GetLocale(userId, ct);
        var version = BuildInfo.Version.ToString();

        var cacheKey = $"filter-catalogue_{version}_{locale}_{isAdmin}";
        if (cache.TryGetValue(cacheKey, out FieldCatalogueDto? cached) && cached != null) return cached;

        var catalogue = await Build(version, locale, isAdmin);
        cache.Set(cacheKey, catalogue, CacheOptions);

        return catalogue;
    }

    private async Task<FieldCatalogueDto> Build(string version, string locale, bool isAdmin)
    {
        var byLabel = LabelComparer(locale);
        var rows = SeriesFieldTable.Rows.Values.Where(row => isAdmin || !row.AdminOnly).ToList();

        var fieldLabels = new Dictionary<string, string>();
        foreach (var row in rows)
        {
            fieldLabels[row.Key] = await Label(locale, $"filter-field.{row.Key}");
        }

        var fields = new List<FieldDefinitionDto>();
        foreach (var row in rows)
        {
            fields.Add(new FieldDefinitionDto
            {
                Key = row.Key,
                Label = fieldLabels[row.Key],
                Entity = FilterEntityType.Series,
                Category = row.Category,
                ValueType = row.ValueType,
                Comparisons = ComparisonOrder.Where(row.Comparisons.Contains).ToList(),
                Options = new FieldOptionsDto
                {
                    Source = row.Options,
                    Values = row.Options == FilterOptionSource.Inline ? await InlineOptions(locale, row, fieldLabels) : [],
                },
                Hint = row.HasHint ? await Label(locale, $"filter-hint.{row.Key}") : null,
                RequiresKavitaPlus = row.RequiresKavitaPlus,
            });
        }

        var categories = new List<FilterCategoryOptionDto>();
        foreach (var category in Enum.GetValues<FilterFieldCategory>().Where(c => rows.Any(row => row.Category == c)))
        {
            categories.Add(new FilterCategoryOptionDto { Value = category, Label = await Label(locale, $"filter-category.{Camel(category)}") });
        }

        var comparisons = new List<FilterComparisonOptionDto>();
        foreach (var comparison in ComparisonOrder)
        {
            comparisons.Add(new FilterComparisonOptionDto { Value = comparison, Label = await Label(locale, $"filter-comparison.{Camel(comparison)}") });
        }

        var sorts = new List<FilterSortOptionDto>();
        foreach (var (sort, key) in SeriesFieldKeys.Sorts.Where(s => isAdmin || !SeriesFieldTable.AdminOnlySorts.Contains(s.Key)))
        {
            sorts.Add(new FilterSortOptionDto
            {
                Value = key,
                Label = await Label(locale, $"filter-sort.{key}"),
                Entity = FilterEntityType.Series,
                RequiresKavitaPlus = SeriesFieldTable.KavitaPlusSorts.Contains(sort),
            });
        }

        return new FieldCatalogueDto
        {
            Version = version,
            Locale = locale,
            Categories = categories,
            Comparisons = comparisons,
            Fields = fields.OrderBy(f => f.Category).ThenBy(f => f.Label, byLabel).ToList(),
            Sorts = sorts.OrderBy(s => s.Label, byLabel).ToList(),
        };
    }

    private async Task<IList<FilterOptionDto>> InlineOptions(string locale, FilterFieldDefinition row, Dictionary<string, string> fieldLabels)
    {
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

    private static StringComparer LabelComparer(string locale)
    {
        try
        {
            // Kavita locale files use underscores (pt_BR, zh_Hans), .NET culture names use hyphens
            return StringComparer.Create(CultureInfo.GetCultureInfo(locale.Replace('_', '-')), CompareOptions.IgnoreCase);
        }
        catch (CultureNotFoundException)
        {
            return StringComparer.InvariantCultureIgnoreCase;
        }
    }
}
