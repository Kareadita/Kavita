using System.ComponentModel.DataAnnotations;
using Kavita.Models.Entities.Enums;
using Kavita.Models.Entities.User;
using Kavita.Models.Kobo;

namespace Kavita.Models.Entities.Kobo;
#nullable enable

/// <summary>
/// Records information about a Given Kobo
/// </summary>
public class KoboDeviceProfile
{
    public int Id { get; set; }

    public string Name { get; set; }
    public KoboDevicePreset Preset { get; set; }
    /// <summary>
    /// Null - From Reading Profile
    /// </summary>
    public ReadingDirection? ReadingDirectionOverride { get; set; }
    public int Width { get; set; }
    public int Height { get; set; }
    public bool IsGreyscale { get; set; }
    /// <summary>
    /// Raw string from the header, drives presets
    /// </summary>
    public string KoboModelId { get; set; }

    public string KoboDeviceId { get; set; }
    public KoboImageStep ImageSteps { get; set; } = new();

    public int AppUserId { get; set; }
    public AppUser AppUser { get; set; }

    public static KoboDeviceProfile Create(KoboRequestHeaders headers, int userId)
    {
        var preset = KoboPresets.FromModel(headers.DeviceModel);
        var profile = FromPreset(preset, userId);

        profile.KoboDeviceId = headers.DeviceId;
        profile.KoboModelId = headers.DeviceModel ?? "unknown";
        profile.Name = headers.DeviceModel ?? "Kobo";

        return profile;
    }

    public static KoboDeviceProfile FromPreset(KoboPreset preset, int userId)
    {
        return new KoboDeviceProfile()
        {
            KoboDeviceId = string.Empty,
            KoboModelId =  "unknown",
            Name =  "Kobo",
            Preset = preset.Preset,
            Width = preset.Width,
            Height = preset.Height,
            IsGreyscale = preset.IsGreyscale,
            AppUserId = userId,
        };
    }
}
