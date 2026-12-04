using System;
using Kavita.Models.Attributes;
using Kavita.Models.Entities.Enums;
using Kavita.Models.Entities.Interfaces;

namespace Kavita.Models.Entities.Scrobble;

/// <summary>
/// When a series is not found, we report it here
/// </summary>
public class ScrobbleError : IEntityDate
{
    public int Id { get; set; }

    /// <summary>
    /// Developer defined string
    /// </summary>
    [ExportScrub(ExportScrubKind.TextScrub)]
    public string Comment { get; set; }
    /// <summary>
    /// List of providers that could not
    /// </summary>
    [ExportScrub(ExportScrubKind.TextScrub)]
    public string Details { get; set; }

    public ScrobbleProvider Provider { get; set; }

    public int SeriesId { get; set; }
    public Series Series { get; set; }

    /// <summary>
    /// An optional chapter. Only valid for chapter-based providers
    /// </summary>
    public int? ChapterId { get; set; }
    public Chapter? Chapter { get; set; }

    public int LibraryId { get; set; }

    public int ScrobbleEventId { get; set; }
    public ScrobbleEvent ScrobbleEvent { get; set; }


    public DateTime Created { get; set; }
    public DateTime LastModified { get; set; }
    public DateTime CreatedUtc { get; set; }
    public DateTime LastModifiedUtc { get; set; }
}
