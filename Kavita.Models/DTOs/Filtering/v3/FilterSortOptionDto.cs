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
}
