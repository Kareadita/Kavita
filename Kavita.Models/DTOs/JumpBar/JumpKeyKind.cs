using System.ComponentModel;

namespace Kavita.Models.DTOs.JumpBar;

/// <summary>
/// What the keys of a Jump Bar stand for
/// </summary>
public enum JumpKeyKind
{
    [Description("Letter")]
    Letter = 0,
    [Description("Year")]
    Year = 1,
    /// <summary>
    /// The key is a year and month: <c>2024-04</c>
    /// </summary>
    [Description("Month")]
    Month = 2,
    /// <summary>
    /// The key is where a step starts: 50 holds everything from 50 up to the next step
    /// </summary>
    [Description("Number")]
    Number = 3,
}
