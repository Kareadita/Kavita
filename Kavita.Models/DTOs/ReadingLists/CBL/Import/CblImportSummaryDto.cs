using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;

namespace Kavita.Models.DTOs.ReadingLists.CBL.Import;

/// <summary>
/// Represents the summary from the Import of a given CBL
/// </summary>
public sealed record CblImportSummaryDto
{
    public string CblName { get; set; }
    /// <summary>
    /// Used only for Kavita's UI, the filename of the cbl
    /// </summary>
    public string FileName { get; set; }
    public ICollection<CblBookResult> Results { get; set; }
    [EnumDataType(typeof(CblImportResult))]
    public CblImportResult Success { get; set; }
    public ICollection<CblBookResult> SuccessfulInserts { get; set; }
    /// <summary>
    /// Are we updating a pre-existing list or not
    /// </summary>
    public bool IsUpdate { get; set; }
    /// <summary>
    /// Whether the pre-existing list is promoted. Only meaningful when <see cref="IsUpdate"/> is true; an update never changes it
    /// </summary>
    public bool IsPromoted { get; set; }
    /// <summary>
    /// Id of the reading list
    /// </summary>
    public int ReadingListId { get; set; }

}