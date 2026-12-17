using System;
using Kavita.Common;
using Kavita.Models.DTOs.Filtering.v2;
using Kavita.Models.DTOs.Filtering.v2.FilterFields;
using Kavita.Models.DTOs.Filtering.v2.Requests;
using Kavita.Models.DTOs.Filtering.v3;
using Kavita.Models.Entities.User;

namespace Kavita.Services.Helpers.SmartFilter;

/// <summary>
/// Turns the string in <see cref="AppUserSmartFilter.Filter"/> into the v2 and v3 strings clients receive
/// </summary>
/// <remarks>A rename only changes the row, so the name always comes from there and not from the stored string</remarks>
public static class StoredSmartFilterHelper
{
    /// <summary>
    /// Null when v2 cannot hold the filter
    /// </summary>
    public static string? ToV2(string stored, string name)
    {
        if (!IsV3(stored))
        {
            var v2 = SmartFilterHelper.Decode(stored);
            v2.Name = name;

            return SmartFilterHelper.Encode(v2);
        }

        var filter = Read(stored, name);
        var converted = filter == null ? null : FilterV3ToV2Converter.Convert(filter);

        return converted == null ? null : SmartFilterHelper.Encode(converted);
    }

    /// <summary>
    /// Like <see cref="ToV2"/>, but gives a filter that matches nothing when v2 cannot hold it
    /// </summary>
    /// <remarks>An empty string decodes to a filter without rules, which shows the whole library</remarks>
    public static string ToV2OrNoResults(string stored, string name)
    {
        return ToV2(stored, name) ?? SmartFilterHelper.Encode(new SeriesFilterV2Dto
        {
            Name = name,
            Statements = [new SeriesFilterStatementDto { Field = SeriesFilterField.Libraries, Comparison = FilterComparison.Equal, Value = "0" }],
        });
    }

    /// <summary>
    /// Null when the filter's entity is not on v3 yet
    /// </summary>
    public static string? ToV3(string stored, string name)
    {
        var filter = Read(stored, name);

        return filter == null ? null : SmartFilterV3Encoder.Encode(filter);
    }

    public static bool IsV3(string stored) => stored.StartsWith(SmartFilterV3Encoder.Prefix, StringComparison.Ordinal);

    private static FilterV3Dto? Read(string stored, string name)
    {
        try
        {
            var filter = SmartFilterV3Encoder.Decode(stored);
            filter.Name = name;

            return filter;
        }
        catch (KavitaException)
        {
            return null;
        }
    }
}
