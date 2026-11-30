using System.ComponentModel;

namespace Kavita.Models.Entities.Enums;

public enum KoboSpreadMode
{
    [Description("Leave")]
    Leave = 0,
    [Description("Split")]
    Split = 1,
    [Description("Rotate")]
    Rotate = 2,
    [Description("Split and Rotate")]
    SplitAndRotate = 3,
}
