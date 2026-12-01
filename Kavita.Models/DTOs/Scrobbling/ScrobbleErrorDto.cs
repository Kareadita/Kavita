using System;
using Kavita.Models.Entities.Enums;

namespace Kavita.Models.DTOs.Scrobbling;

public sealed record ScrobbleErrorDto
{
    /// <summary>
    /// Developer defined string
    /// </summary>
    public string Comment { get; set; }
    /// <summary>
    /// List of providers that could not
    /// </summary>
    public string Details { get; set; }
    public ScrobbleProvider Provider { get; set; }
    public int SeriesId { get; set; }
    public int? ChapterId { get; set; }
    public int LibraryId { get; set; }
    public DateTime Created { get; set; }
}
