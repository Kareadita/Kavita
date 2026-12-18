using System.Collections.Generic;

namespace Kavita.Models.DTOs.Filtering.v3;
#nullable enable

/// <summary>
/// Every filter field and sort, labelled in the user's locale. Clients cache it by <see cref="Version"/> and <see cref="Locale"/>
/// </summary>
public sealed record FieldCatalogueDto
{
    public required string Version { get; init; }
    public required string Locale { get; init; }
    /// <summary>
    /// In display order. Only categories that hold a field
    /// </summary>
    public required IList<FilterCategoryOptionDto> Categories { get; init; }
    /// <summary>
    /// Every comparison in display order. A field lists the ones it allows
    /// </summary>
    public required IList<FilterComparisonOptionDto> Comparisons { get; init; }
    /// <summary>
    /// Grouped by category in <see cref="Categories"/> order, by label within one
    /// </summary>
    public required IList<FieldDefinitionDto> Fields { get; init; }
    /// <summary>
    /// By label
    /// </summary>
    public required IList<FilterSortOptionDto> Sorts { get; init; }
}
