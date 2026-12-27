using System.Collections.Generic;
using Kavita.Models.DTOs.KavitaPlus.ExternalMetadata;

namespace Kavita.Models.DTOs.Collection;

public sealed class SeriesCollectionDto
{
    public required IList<ExternalMetadataIdsDto> Series { get; set; }
    public required string Summary { get; set; }
    public required string Title { get; set; }
    /// <summary>
    /// Total items in the source, not what was matched
    /// </summary>
    public int TotalItems { get; set; }
}
