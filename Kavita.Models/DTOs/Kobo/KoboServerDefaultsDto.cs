using System.ComponentModel.DataAnnotations;

namespace Kavita.Models.DTOs.Kobo;
#nullable enable

/// <summary>
/// The image steps a Kobo's profile starts with, and the server-wide switch that turns image processing off
/// </summary>
public sealed record KoboServerDefaultsDto
{
    /// <summary>
    /// Copied into a Kobo's profile on its first sync. Size and color come from the Kobo's model, not from here
    /// </summary>
    [Required]
    public KoboImageStepDto ImageSteps { get; set; } = new();
    /// <summary>
    /// Builds every Kobo download with only fit, greyscale and quality, whatever each profile holds. Profiles keep
    /// their steps, and users cannot change them while this is on
    /// </summary>
    [Required]
    public bool DisableImageProcessing { get; set; }
}
