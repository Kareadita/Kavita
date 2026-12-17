using System.ComponentModel.DataAnnotations;

namespace Kavita.Models.DTOs.Filtering.v3;
#nullable enable

public sealed record FilterSortDto
{
    /// <summary>
    /// Entity-qualified sort key, such as <c>series.sortName</c>
    /// </summary>
    [Required]
    public string Field { get; set; } = string.Empty;

    public bool IsAscending { get; set; } = true;
}
