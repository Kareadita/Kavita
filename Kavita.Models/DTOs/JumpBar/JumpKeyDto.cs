namespace Kavita.Models.DTOs.JumpBar;

/// <summary>
/// Represents an individual button in a Jump Bar
/// </summary>
public sealed record JumpKeyDto
{
    /// <summary>
    /// Number of items in this Key
    /// </summary>
    public int Size { get; set; }

    /// <summary>
    /// Position of the first item in this Key, from 0, in the sorted results
    /// </summary>
    /// <remarks>Not the sum of the sizes before it: "#" holds titles from both ends of the list, "100 Bullets" and "~Title~"</remarks>
    public int StartIndex { get; set; }

    /// <summary>
    /// Code to use in URL (url encoded)
    /// </summary>
    public string Key { get; set; } = default!;
    /// <summary>
    /// What is visible to user
    /// </summary>
    public string Title { get; set; } = default!;
    /// <summary>
    /// What the keys of this list stand for. The same for every key of one list, also for "?"
    /// </summary>
    public JumpKeyKind Kind { get; set; } = JumpKeyKind.Letter;
}
