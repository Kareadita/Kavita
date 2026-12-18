using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Kavita.API.Database;
using Kavita.API.Services;
using Kavita.Common;
using Kavita.Common.Extensions;
using Kavita.Common.Helpers;
using Kavita.Database.Extensions.Filters.v3;
using Kavita.Models.DTOs.Filtering.v2;
using Kavita.Models.DTOs.Filtering.v2.FilterFields;
using Kavita.Models.DTOs.Filtering.v3;
using Kavita.Models.Filtering;

namespace Kavita.Services;

public class FilterOptionService(IUnitOfWork unitOfWork) : IFilterOptionService
{
    public async Task<PagedList<FilterOptionDto>> GetOptions(int userId, FilterOptionsRequestDto request, CancellationToken ct = default)
    {
        if (!SeriesFieldKeys.FieldsByKey.TryGetValue(request.Field, out var field)
            || SeriesFieldTable.Rows.GetValueOrDefault(field) is not { Options: FilterOptionSource.Search } row)
        {
            throw new KavitaException("smart-filter-invalid");
        }

        var page = request.Ids != null ? UserParams.Infinite : new UserParams { PageNumber = request.PageNumber, PageSize = request.PageSize };
        if (field == SeriesFilterField.Languages) return await GetLanguageOptions(userId, request, page, ct);

        var ids = ParseIds(request.Ids);

        return field switch
        {
            _ when row.Role is { } role => await unitOfWork.PersonRepository.GetFilterOptionsAsync(userId, FilterEntityType.Series, role,
                request.Query, ids, page, ct),
            SeriesFilterField.Genres => await unitOfWork.GenreRepository.GetFilterOptionsAsync(userId, request.Query, ids, page, ct),
            SeriesFilterField.Tags => await unitOfWork.TagRepository.GetFilterOptionsAsync(userId, request.Query, ids, page, ct),
            SeriesFilterField.CollectionTags => await unitOfWork.CollectionTagRepository.GetFilterOptionsAsync(userId, request.Query, ids, page, ct),
            SeriesFilterField.Libraries => await unitOfWork.LibraryRepository.GetFilterOptionsAsync(userId, request.Query, ids, page, ct),
            _ => throw new ArgumentOutOfRangeException(nameof(request), $"No option source for {request.Field}"),
        };
    }

    private async Task<PagedList<FilterOptionDto>> GetLanguageOptions(int userId, FilterOptionsRequestDto request, UserParams page,
        CancellationToken ct)
    {
        var locale = await unitOfWork.UserRepository.GetLocale(userId, ct);
        var codes = await unitOfWork.LibraryRepository.GetLanguageCodesForUserAsync(userId, ct);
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
            .OrderBy(o => o.Label, FilterCatalogueService.LabelComparer(locale))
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
}
