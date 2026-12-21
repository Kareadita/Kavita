namespace Kavita.Models.DTOs.Filtering.v3;
#nullable enable

public sealed record FilterSortOptionDto
{
    /// <summary>
    /// Entity-qualified sort key, such as <c>series.sortName</c>
    /// </summary>
    public required string Value { get; init; }
    public required string Label { get; init; }
    public bool RequiresKavitaPlus { get; init; }
    /// <summary>
    /// The sort is valid only while the filter names exactly one value of this field, in the scope or as a direct rule
    /// of an And root, such as <c>chapter.readingLists</c> for reading list order
    /// </summary>
    public string? RequiresField { get; init; }
}
