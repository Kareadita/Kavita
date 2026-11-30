using System.ComponentModel;

namespace Kavita.Models.Entities.Enums;

public enum KoboCropMode
{
    [Description("Off")]
    Off = 0,
    [Description("Margins")]
    Margins = 1,
    [Description("Margins and Page Numbers")]
    MarginsAndPageNumbers = 2,
}
