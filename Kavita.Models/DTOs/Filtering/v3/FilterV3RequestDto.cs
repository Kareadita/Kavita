using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;

namespace Kavita.Models.DTOs.Filtering.v3;

/// <summary>
/// A filter request from a page. <see cref="Scope"/> holds the page's own rules (Want to Read, a collection),
/// which always apply with And and are never shown to the user
/// </summary>
public sealed record FilterV3RequestDto
{
    public List<FilterRuleDto> Scope { get; set; } = [];

    [Required]
    public FilterV3Dto Filter { get; set; } = new();
}
