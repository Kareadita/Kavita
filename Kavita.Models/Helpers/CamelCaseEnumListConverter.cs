using System;
using System.Collections.Generic;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Kavita.Models.Helpers;

/// <summary>
/// Reads and writes a list of enums as their camelCase names (<c>["contains","isEmpty"]</c>)
/// </summary>
/// <remarks>A <see cref="CamelCaseEnumConverter{TEnum}"/> attribute on a list property is rejected by System.Text.Json</remarks>
public sealed class CamelCaseEnumListConverter<TEnum> : JsonConverter<IList<TEnum>> where TEnum : struct, Enum
{
    private static readonly CamelCaseEnumConverter<TEnum> Element = new();

    public override IList<TEnum> Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        if (reader.TokenType != JsonTokenType.StartArray) throw new JsonException($"Expected an array of {typeof(TEnum).Name}");

        var converter = (JsonConverter<TEnum>) Element.CreateConverter(typeof(TEnum), options)!;
        var values = new List<TEnum>();
        while (reader.Read() && reader.TokenType != JsonTokenType.EndArray)
        {
            values.Add(converter.Read(ref reader, typeof(TEnum), options));
        }

        return values;
    }

    public override void Write(Utf8JsonWriter writer, IList<TEnum> value, JsonSerializerOptions options)
    {
        var converter = (JsonConverter<TEnum>) Element.CreateConverter(typeof(TEnum), options)!;
        writer.WriteStartArray();
        foreach (var item in value)
        {
            converter.Write(writer, item, options);
        }
        writer.WriteEndArray();
    }
}
