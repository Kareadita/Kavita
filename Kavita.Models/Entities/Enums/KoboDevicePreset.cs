using System.ComponentModel;

namespace Kavita.Models.Entities.Enums;

/// <summary>
/// Model names
/// </summary>
/// <remarks>https://help.kobo.com/hc/en-us/articles/360019676973-Identify-your-Kobo-eReader-or-Kobo-tablet</remarks>
public enum KoboDevicePreset
{
    [Description("Custom")]
    Custom = 0,
    [Description("Libra Colour")]
    LibraColour = 1,
    [Description("Clara Colour")]
    ClaraColour = 2,
    [Description("Libra 2 / Libra H2O")]
    LibraTwo = 3,
    [Description("Clara BW / Clara 2E / Clara HD")]
    ClaraBw = 4,
    [Description("Sage / Forma")]
    Sage = 5,
    [Description("Elipsa / Aura ONE")]
    Elipsa = 6,
}
