namespace Kavita.Models.Metadata;
#nullable enable

/// <summary>
/// A genre or tag with its counts, before it becomes a DTO
/// </summary>
public sealed record BrowseRow
{
    public int Id { get; init; }
    public string Title { get; init; } = string.Empty;
    public int SeriesCount { get; init; }
    public int ChapterCount { get; init; }
}
