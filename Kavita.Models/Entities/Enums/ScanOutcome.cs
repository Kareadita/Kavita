using System.ComponentModel;

namespace Kavita.Models.Entities.Enums;

/// <summary>
/// How the last library scan ended
/// </summary>
public enum ScanOutcome
{
    [Description("Completed")]
    Completed = 0,
    /// <summary>
    /// The scan finished but the library has no series afterwards
    /// </summary>
    [Description("Completed Empty")]
    CompletedEmpty = 1,
    [Description("Root Empty")]
    RootEmpty = 2,
    [Description("Root Unreadable")]
    RootUnreadable = 3,
    /// <summary>
    /// Every root is missing or the drive of a root is not available
    /// </summary>
    [Description("Root Missing")]
    RootMissing = 4,
    [Description("Failed")]
    Failed = 5,
}
