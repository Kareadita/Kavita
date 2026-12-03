using Kavita.Models.Entities.Enums;

namespace Kavita.Models.Entities.Kobo;
#nullable enable

/// <summary>
/// Represents the set of steps for transforming a Kobo Archive. Order is dictated by the pipeline.
/// </summary>
public class KoboImageStep
{
    public const int DefaultQuality = 80;
    public const int MinQuality = 70;
    public const int MaxQuality = 100;
    // KCC's gamma slider range
    public const float MinGamma = 0.1f;
    public const float MaxGamma = 2.5f;

    /// <summary>
    /// JPEG quality of every page, <see cref="MinQuality"/> to <see cref="MaxQuality"/>
    /// </summary>
    public int Quality { get; set; } = DefaultQuality;
    public bool AllowUpscale { get; set; }
    public bool BlackLevel { get; set; } = true;
    public bool AutoContrast { get; set; } = true;
    /// <summary>
    /// <see cref="MinGamma"/> to <see cref="MaxGamma"/>. Null adds no gamma step, the same as KCC's Auto on every Kobo
    /// </summary>
    public float? Gamma { get; set; }
    public KoboCropMode CropMargins { get; set; } = KoboCropMode.MarginsAndPageNumbers;
    public KoboSpreadMode Spreads { get; set; } = KoboSpreadMode.Leave;
}
