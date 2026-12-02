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

    /// <summary>
    /// JPEG quality of every page, <see cref="MinQuality"/> to <see cref="MaxQuality"/>
    /// </summary>
    public int Quality { get; set; } = DefaultQuality;
    public bool AllowUpscale { get; set; }
    public bool BlackLevel { get; set; }
    public bool AutoContrast { get; set; }
    /// <summary>
    /// Null - Auto
    /// </summary>
    public float? Gamma { get; set; }
    public KoboCropMode CropMargins { get; set; } = KoboCropMode.Off;
    public KoboSpreadMode Spreads { get; set; } = KoboSpreadMode.Leave;
    public bool EraseRainbow { get; set; }
    public bool Quantize { get; set; }
}
