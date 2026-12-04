using System.ComponentModel.DataAnnotations;
using Kavita.Models.Entities.Enums;

namespace Kavita.Models.DTOs.Stats.V3;
#nullable enable

/// <summary>
/// KavitaStats - One Kobo a user syncs, with its display settings
/// </summary>
public sealed record KoboDeviceStatV3
{
    /// <summary>
    /// The model the Kobo reports ("Kobo Libra 2"), "Redacted" when it did not look like one, null when none was sent
    /// </summary>
    public string? Model { get; set; }
    [EnumDataType(typeof(KoboDevicePreset))]
    public KoboDevicePreset Preset { get; set; }
    public bool IsGreyscale { get; set; }
    /// <summary>
    /// JPEG quality, 70 to 100
    /// </summary>
    public int Quality { get; set; }
    public bool AutoContrast { get; set; }
    public bool BlackLevel { get; set; }
    [EnumDataType(typeof(KoboCropMode))]
    public KoboCropMode CropMargins { get; set; }
    [EnumDataType(typeof(KoboSpreadMode))]
    public KoboSpreadMode Spreads { get; set; }
    /// <summary>
    /// A gamma value is set
    /// </summary>
    public bool GammaSet { get; set; }
    public bool Upscale { get; set; }
    /// <summary>
    /// Null when the device follows the series' reading profile
    /// </summary>
    [EnumDataType(typeof(ReadingDirection))]
    public ReadingDirection? ReadingDirectionOverride { get; set; }
}
