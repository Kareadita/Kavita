using System;
using System.Buffers.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using Kavita.Common;
using Kavita.Database.Extensions.Filters.v3;
using Kavita.Models.DTOs.Filtering.v3;

namespace Kavita.Services.Helpers.SmartFilter;

/// <summary>
/// Encodes a v3 filter as <c>3.</c> followed by base64url JSON. Decoding also accepts v2 strings and converts them
/// </summary>
public static class SmartFilterV3Encoder
{
    public const string Prefix = "3.";

    public static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        // Clients may write "type" after the other properties of a rule or group
        AllowOutOfOrderMetadataProperties = true,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    };

    public static string Encode(FilterV3Dto filter)
    {
        return Prefix + Base64Url.EncodeToString(JsonSerializer.SerializeToUtf8Bytes(filter, JsonOptions));
    }

    public static FilterV3Dto Decode(string? encoded)
    {
        if (string.IsNullOrWhiteSpace(encoded)) return new FilterV3Dto();

        if (!encoded.StartsWith(Prefix, StringComparison.Ordinal))
        {
            var converted = FilterV2ToV3Converter.Convert(SmartFilterHelper.Decode(encoded));
            FilterV3Validator.Validate(converted);

            return converted;
        }

        FilterV3Dto? filter;
        try
        {
            var json = Base64Url.DecodeFromChars(encoded.AsSpan(Prefix.Length));
            filter = JsonSerializer.Deserialize<FilterV3Dto>(json, JsonOptions);
        }
        // NotSupportedException: a child with no "type" cannot be created as the abstract FilterNodeDto
        catch (Exception ex) when (ex is FormatException or JsonException or NotSupportedException)
        {
            throw new KavitaException("smart-filter-invalid");
        }

        if (filter == null)
        {
            throw new KavitaException("smart-filter-invalid");
        }

        FilterV3Validator.Validate(filter);

        return filter;
    }
}
