using System;
using System.Collections.Generic;
using System.Linq;
using Kavita.Models.Entities.Enums;

namespace Kavita.Models.Kobo;
#nullable enable

public static class KoboPresets
{
    // Names match Kobo's model list (see KoboDevicePreset), sizes are from KCC's Kobo profiles since Kobo does not publish them.
    // Only "Kobo Clara Colour" is confirmed as the x-kobo-devicemodel value from a real sync (TODO: Gather the rest from Stats)
    public static readonly IReadOnlyList<KoboPreset> All =
    [
        new(KoboDevicePreset.LibraColour, 1264, 1680, false, ["Kobo Libra Colour"]),
        new(KoboDevicePreset.ClaraColour, 1072, 1448, false, ["Kobo Clara Colour"]),
        new(KoboDevicePreset.LibraTwo, 1264, 1680, true, ["Kobo Libra 2", "Kobo Libra H2O"]),
        new(KoboDevicePreset.ClaraBw, 1072, 1448, true, ["Kobo Clara BW", "Kobo Clara 2E", "Kobo Clara HD"]),
        new(KoboDevicePreset.Sage, 1440, 1920, true, ["Kobo Sage", "Kobo Forma"]),
        new(KoboDevicePreset.Elipsa, 1404, 1872, true, ["Kobo Elipsa", "Kobo Elipsa 2E", "Kobo Aura ONE"]),
    ];

    /// <summary>
    /// Used for a model not in <see cref="All"/>. Defaults to Kobo Libra 2
    /// </summary>
    public static readonly KoboPreset Unknown = new(KoboDevicePreset.Custom, 1264, 1680, true, []);

    private static readonly Dictionary<string, KoboPreset> ByModel = All
        .SelectMany(p => p.Models.Select(model => new KeyValuePair<string, KoboPreset>(model, p)))
        .ToDictionary(StringComparer.OrdinalIgnoreCase);

    public static KoboPreset FromModel(string? deviceModel)
    {
        if (string.IsNullOrWhiteSpace(deviceModel)) return Unknown;

        return ByModel.GetValueOrDefault(deviceModel.Trim(), Unknown);
    }

    public static KoboPreset? Get(KoboDevicePreset preset)
    {
        return All.FirstOrDefault(p => p.Preset == preset);
    }
}
