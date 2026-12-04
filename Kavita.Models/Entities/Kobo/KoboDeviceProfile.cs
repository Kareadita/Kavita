using System.ComponentModel.DataAnnotations;
using Kavita.Models.Attributes;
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
    // Every page is rendered at the profile's size; the largest Kobo screen today is 1440x1920 (Sage)
    public const int MaxScreenSize = 4096;

    public int Id { get; set; }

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

    [ExportScrub(ExportScrubKind.Random)]
    public string KoboDeviceId { get; set; }
    public KoboImageStep ImageSteps { get; set; } = new();

    public int AppUserId { get; set; }
    public AppUser AppUser { get; set; }

    /// <param name="imageSteps">The admin's default steps; size and color come from the model's preset</param>
    public static KoboDeviceProfile Create(KoboRequestHeaders headers, int userId, KoboImageStep imageSteps)
    {
        var preset = KoboPresets.FromModel(headers.DeviceModel);
        var profile = FromPreset(preset, userId, imageSteps);

        profile.KoboDeviceId = headers.DeviceId;
        profile.KoboModelId = headers.DeviceModel ?? "unknown";

        return profile;
    }

    public static KoboDeviceProfile FromPreset(KoboPreset preset, int userId, KoboImageStep imageSteps)
    {
        return new KoboDeviceProfile()
        {
            KoboDeviceId = string.Empty,
            KoboModelId =  "unknown",
            Preset = preset.Preset,
            Width = preset.Width,
            Height = preset.Height,
            IsGreyscale = preset.IsGreyscale,
            ImageSteps = imageSteps,
            AppUserId = userId,
        };
    }
}
