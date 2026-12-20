using System.Collections.Generic;

namespace Kavita.Models.DTOs.Filtering.v3;
#nullable enable

/// <summary>
/// Every filter field and sort per entity, labelled in the user's locale. Clients cache it by <see cref="Version"/> and <see cref="Locale"/>
/// </summary>
public sealed record FieldCatalogueDto
{
    public required string Version { get; init; }
    public required string Locale { get; init; }
    /// <summary>
    /// In display order. Only categories that hold a field of some entity
    /// </summary>
    public required IList<FilterCategoryOptionDto> Categories { get; init; }
    /// <summary>
    /// Every comparison in display order. A field lists the ones it allows
    /// </summary>
    public required IList<FilterComparisonOptionDto> Comparisons { get; init; }
    public required IList<FilterEntityCatalogueDto> Entities { get; init; }
}
