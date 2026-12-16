using System;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Kavita.Models.Helpers;

/// <summary>
/// Reads and writes an enum as its camelCase name ("contains"). Integers are rejected.
/// </summary>
/// <remarks>Applied per property, not on the enum type, because v2 filters send the same enums as integers</remarks>
public sealed class CamelCaseEnumConverter<TEnum>() : JsonStringEnumConverter<TEnum>(JsonNamingPolicy.CamelCase, allowIntegerValues: false)
    where TEnum : struct, Enum;
