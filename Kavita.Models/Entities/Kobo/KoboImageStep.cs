using Kavita.Models.Entities.Enums;

namespace Kavita.Models.Entities.Kobo;
#nullable enable

/// <summary>
/// Represents the set of steps for transforming a Kobo Archive. Order is dictated by the pipeline.
/// </summary>
public class KoboImageStep
{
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
