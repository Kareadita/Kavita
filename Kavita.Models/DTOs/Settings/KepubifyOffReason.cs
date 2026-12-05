using System.ComponentModel;

namespace Kavita.Models.DTOs.Settings;

public enum KepubifyOffReason
{
    /// <summary>
    /// EnableKepubify is unticked
    /// </summary>
    [Description("Disabled")]
    Disabled = 0,
    [Description("File Missing")]
    FileMissing = 1,
    /// <summary>
    /// The shipped binary does not match any known release. EnableKepubify is saved off
    /// </summary>
    [Description("Hash Mismatch")]
    HashMismatch = 2,
    /// <summary>
    /// The binary could not be started, timed out, or did not print a kepubify version
    /// </summary>
    [Description("Version Check Failed")]
    VersionCheckFailed = 3,
}
