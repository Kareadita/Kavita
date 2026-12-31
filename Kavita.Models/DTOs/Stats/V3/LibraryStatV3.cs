using System;
using System.Collections.Generic;
using Kavita.Models.Entities.Enums;
using System.ComponentModel.DataAnnotations;
using Kavita.Models.Attributes;

namespace Kavita.Models.DTOs.Stats.V3;

public sealed record LibraryStatV3
{
    public bool IncludeInDashboard { get; set; }
    public bool IncludeInSearch { get; set; }
    [Obsolete("Use FolderWatchMode")]
    public bool UsingFolderWatching { get; set; }
    [EnumDataType(typeof(FolderWatchMode))]
    public FolderWatchMode FolderWatchMode { get; set; }
    /// <summary>
    /// How the library notices changes right now, Off when the server's folder watching switch is off
    /// </summary>
    [EnumDataType(typeof(FolderWatchMethod))]
    public FolderWatchMethod FolderWatchMethod { get; set; }
    /// <summary>
    /// Are any exclude patterns setup
    /// </summary>
    public bool UsingExcludePatterns { get; set; }
    /// <summary>
    /// Will this library create collections from ComicInfo
    /// </summary>
    public bool CreateCollectionsFromMetadata { get; set; }
    /// <summary>
    /// Will this library create reading lists from ComicInfo
    /// </summary>
    public bool CreateReadingListsFromMetadata { get; set; }
    /// <summary>
    /// If the library has metadata turned on
    /// </summary>
    public bool EnabledMetadata { get; set; }
    /// <summary>
    /// Type of the Library
    /// </summary>
    [EnumDataType(typeof(LibraryType))]
    public LibraryType LibraryType { get; set; }
    /// <summary>
    /// The Kavita+ metadata provider set on the library
    /// </summary>
    [EnumDataType(typeof(MetadataProvider))]
    public MetadataProvider MetadataProvider { get; set; }
    [EnumCollection(typeof(FileTypeGroup))]
    public ICollection<FileTypeGroup> FileTypes { get; set; }
    /// <summary>
    /// Last time library was fully scanned
    /// </summary>
    public DateTime LastScanned { get; set; }
    /// <summary>
    /// Number of folders the library has
    /// </summary>
    public int NumberOfFolders { get; set; }
    /// <summary>
    /// Duration of the last non-forced library scan, null when there was none since the upgrade
    /// </summary>
    public long? LastScanDurationMs { get; set; }
    /// <summary>
    /// Folders below the roots walked by the last non-forced library scan
    /// </summary>
    public int? LastScanFolderCount { get; set; }
    public long? LastScanListMs { get; set; }
    public long? LastScanWalkMs { get; set; }
    public long? LastScanParseMs { get; set; }
    /// <summary>
    /// How the last library scan ended, null when there was none since the upgrade
    /// </summary>
    [EnumDataType(typeof(ScanOutcome))]
    public ScanOutcome? LastScanOutcome { get; set; }
    /// <summary>
    /// Any root sits on network storage, null when the library's mounts were never detected (watching off)
    /// </summary>
    public bool? OnNetworkMount { get; set; }
    /// <summary>
    /// Epub chapters made of more than one file
    /// </summary>
    /// <remarks>
    /// Counted to decide on https://github.com/Kareadita/Kavita/issues/5007: a non-forced scan does not recount
    /// words when one file of such a chapter is deleted
    /// </remarks>
    public int? MultiFileEpubChapterCount { get; set; }
    /// <summary>
    /// Series with a Kavita+ match. The four match counts are null when the library does not allow matching
    /// </summary>
    public int? SeriesMatched { get; set; }
    public int? SeriesNotMatched { get; set; }
    /// <summary>
    /// Kavita+ could not find a match
    /// </summary>
    public int? SeriesMatchFailed { get; set; }
    /// <summary>
    /// A user set the series to never match
    /// </summary>
    public int? SeriesMatchOptedOut { get; set; }
    /// <summary>
    /// Series whose chapters all sit in numbered volumes, the trade paperback style. Specials are ignored.
    /// The three shape counts are null for libraries that are not Comic or ComicVine
    /// </summary>
    public int? ComicSeriesVolumesOnly { get; set; }
    /// <summary>
    /// Series whose chapters all sit outside a volume, the single issue style
    /// </summary>
    public int? ComicSeriesIssuesOnly { get; set; }
    public int? ComicSeriesVolumesAndIssues { get; set; }
}
