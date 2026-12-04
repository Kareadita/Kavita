using System.ComponentModel.DataAnnotations;
using Kavita.Models.Entities.Enums;
using Kavita.Models.Entities.Kobo;

namespace Kavita.Models.DTOs.Kobo;
#nullable enable

/// <summary>
/// Image processing applied to every page when an archive, image or PDF is converted for a Kobo
/// </summary>
public sealed record KoboImageStepDto
{
    /// <summary>
    /// JPEG quality of every page
    /// </summary>
    [Required]
    [Range(KoboImageStep.MinQuality, KoboImageStep.MaxQuality)]
    public int Quality { get; set; } = KoboImageStep.DefaultQuality;
    /// <summary>
    /// Enlarge pages smaller than the screen. When false, they keep their size and the Kobo scales them
    /// </summary>
    [Required]
    public bool AllowUpscale { get; set; }
    /// <summary>
    /// Ignore stray dark specks when finding the black point. Only applied with <see cref="AutoContrast"/>, saved as false without it
    /// </summary>
    [Required]
    public bool BlackLevel { get; set; } = true;
    /// <summary>
    /// Stretch each page so its darkest gray becomes black and its lightest white
    /// </summary>
    [Required]
    public bool AutoContrast { get; set; } = true;
    /// <summary>
    /// Below 1 lightens the mid-grays, above 1 darkens them. Null leaves them as they are
    /// </summary>
    [Range(KoboImageStep.MinGamma, KoboImageStep.MaxGamma)]
    public float? Gamma { get; set; }
    /// <summary>
    /// Trim the empty border around each page, never more than 10% from a side
    /// </summary>
    [Required]
    [EnumDataType(typeof(KoboCropMode))]
    public KoboCropMode CropMargins { get; set; } = KoboCropMode.MarginsAndPageNumbers;
    /// <summary>
    /// What happens to a page whose shape is the opposite of the screen's: cut into halves, turned a quarter turn, or both.
    /// Halves follow the reading direction
    /// </summary>
    [Required]
    [EnumDataType(typeof(KoboSpreadMode))]
    public KoboSpreadMode Spreads { get; set; }
}
