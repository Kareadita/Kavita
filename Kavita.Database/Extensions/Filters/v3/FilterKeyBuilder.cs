using System;
using System.Collections.Frozen;
using System.Linq;
using System.Text.Json;

namespace Kavita.Database.Extensions.Filters.v3;

/// <summary>
/// Builds the string keys of a filter or sort enum: <c>SeriesFilterField.Publisher</c> is <c>series.publisher</c>
/// </summary>
public static class FilterKeyBuilder
{
    public static FrozenDictionary<TEnum, string> Build<TEnum>(string entity, params TEnum[] excluded) where TEnum : struct, Enum
    {
        return Enum.GetValues<TEnum>()
            .Except(excluded)
            .ToFrozenDictionary(field => field, field => $"{entity}.{JsonNamingPolicy.CamelCase.ConvertName(field.ToString())}");
    }
}
