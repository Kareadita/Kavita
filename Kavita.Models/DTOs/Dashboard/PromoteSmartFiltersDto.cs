using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;

namespace Kavita.Models.DTOs.Dashboard;
#nullable enable

public sealed record PromoteSmartFiltersDto
{
    [Required]
    public required IList<int> SmartFilterIds { get; init; }
    /// <summary>
    /// False takes the filters back and removes them from other users' dashboard and side nav
    /// </summary>
    public bool Promoted { get; init; }
}
