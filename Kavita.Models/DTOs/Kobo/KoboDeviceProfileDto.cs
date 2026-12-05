using System.ComponentModel.DataAnnotations;
using Kavita.Models.Entities.Enums;
using Kavita.Models.Entities.Kobo;

namespace Kavita.Models.DTOs.Kobo;
#nullable enable

/// <summary>
/// How books are converted for one of the user's Kobos
/// </summary>
public sealed record KoboDeviceProfileDto
{
    [Required]
    public int Id { get; set; }
    /// <summary>
    /// A Kobo model's screen size and color. Any value but <see cref="KoboDevicePreset.Custom"/> replaces
    /// <see cref="Width"/>, <see cref="Height"/> and <see cref="IsGreyscale"/> with the preset's on update
    /// </summary>
    [Required]
    [EnumDataType(typeof(KoboDevicePreset))]
    public KoboDevicePreset Preset { get; set; }
    /// <summary>
    /// Page order on this Kobo. Null uses each series' reading profile
    /// </summary>
    [EnumDataType(typeof(ReadingDirection))]
    public ReadingDirection? ReadingDirectionOverride { get; set; }
    /// <summary>
    /// Screen width in pixels, pages are fit within it
    /// </summary>
    [Required]
    [Range(1, KoboDeviceProfile.MaxScreenSize)]
    public int Width { get; set; }
    /// <summary>
    /// Screen height in pixels, pages are fit within it
    /// </summary>
    [Required]
    [Range(1, KoboDeviceProfile.MaxScreenSize)]
    public int Height { get; set; }
    /// <summary>
    /// Convert pages to grayscale, for a black and white screen
    /// </summary>
    [Required]
    public bool IsGreyscale { get; set; }
    /// <summary>
    /// The id the Kobo sends in its x-kobo-deviceid header. Ignored on update
    /// </summary>
    public string KoboDeviceId { get; set; } = string.Empty;
    /// <summary>
    /// The model the Kobo reported on its last sync, such as "Kobo Clara Colour". Ignored on update
    /// </summary>
    public string KoboModelId { get; set; } = string.Empty;
    [Required]
    public KoboImageStepDto ImageSteps { get; set; } = new();
}
