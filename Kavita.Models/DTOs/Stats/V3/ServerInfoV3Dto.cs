using System;
using System.Collections.Generic;
using Kavita.Models.DTOs.Settings;
using Kavita.Models.Entities.Enums;
using System.ComponentModel.DataAnnotations;

namespace Kavita.Models.DTOs.Stats.V3;

/// <summary>
/// Represents information about a Kavita Installation for Kavita Stats v3 API
/// </summary>
public sealed record ServerInfoV3Dto
{
    /// <summary>
    /// Unique Id that represents a unique install
    /// </summary>
    public required string InstallId { get; set; }
    public required string Os { get; set; }
    /// <summary>
    /// If the Kavita install is using Docker
    /// </summary>
    public bool IsDocker { get; set; }
    /// <summary>
    /// Version of .NET instance is running
    /// </summary>
    public required string DotnetVersion { get; set; }
    /// <summary>
    /// Version of Kavita
    /// </summary>
    public required string KavitaVersion { get; set; }
    /// <summary>
    /// Version of Kavita on Installation
    /// </summary>
    public required string InitialKavitaVersion { get; set; }
    /// <summary>
    /// Date of first Installation
    /// </summary>
    public DateTime InitialInstallDate { get; set; }
    /// <summary>
    /// Number of Cores on the instance
    /// </summary>
    public int NumOfCores { get; set; }
    /// <summary>
    /// Architecture of the Kavita process, which can differ from the host under emulation
    /// </summary>
    [EnumDataType(typeof(CpuArchitecture))]
    public CpuArchitecture CpuArchitecture { get; set; }
    /// <summary>
    /// Highest x86-64 microarchitecture level the CPU supports. Null when not x86/x64
    /// </summary>
    [EnumDataType(typeof(X64InstructionLevel))]
    public X64InstructionLevel? X64InstructionLevel { get; set; }
    /// <summary>
    /// OS locale on the instance
    /// </summary>
    public string OsLocale { get; set; }
    /// <summary>
    /// Milliseconds to open a random archive (zip/cbz) for reading
    /// </summary>
    public long? TimeToOpeCbzMs { get; set; }
    /// <summary>
    /// Number of pages for said archive (zip/cbz)
    /// </summary>
    public long? TimeToOpenCbzPages { get; set; }
    /// <summary>
    /// Milliseconds to get a response from KavitaStats API
    /// </summary>
    /// <remarks>This pings a health check and does not capture any IP Information</remarks>
    public long TimeToPingKavitaStatsApi { get; set; }
    /// <summary>
    /// If using the downloading metadata feature
    /// </summary>
    /// <remarks>Kavita+ Only</remarks>
    public bool MatchedMetadataEnabled { get; set; }



    #region Media
    /// <summary>
    /// Number of collections on the install
    /// </summary>
    public int NumberOfCollections { get; set; }
    /// <summary>
    /// Number of reading lists on the install (Sum of all users)
    /// </summary>
    public int NumberOfReadingLists { get; set; }
    /// <summary>
    /// Total number of files in the instance
    /// </summary>
    public int TotalFiles { get; set; }
    /// <summary>
    /// Total number of Genres in the instance
    /// </summary>
    public int TotalGenres { get; set; }
    /// <summary>
    /// Total number of Series in the instance
    /// </summary>
    public int TotalSeries { get; set; }
    /// <summary>
    /// Total number of Libraries in the instance
    /// </summary>
    public int TotalLibraries { get; set; }
    /// <summary>
    /// Total number of People in the instance
    /// </summary>
    public int TotalPeople { get; set; }
    /// <summary>
    /// Max number of Series for any library on the instance
    /// </summary>
    public int MaxSeriesInALibrary { get; set; }
    /// <summary>
    /// Max number of Volumes for any library on the instance
    /// </summary>
    public int MaxVolumesInASeries { get; set; }
    /// <summary>
    /// Max number of Chapters for any library on the instance
    /// </summary>
    public int MaxChaptersInASeries { get; set; }
    /// <summary>
    /// Everything about the Libraries on the instance
    /// </summary>
    public IList<LibraryStatV3> Libraries { get; set; }
    /// <summary>
    /// Everything around Series Relationships between series
    /// </summary>
    public IList<RelationshipStatV3> Relationships { get; set; }
    /// <summary>
    /// Media errors by reason, empty when there are none
    /// </summary>
    public IList<MediaErrorStatV3> MediaErrors { get; set; }
    /// <summary>
    /// Stored images (covers, avatars, favicons) by origin
    /// </summary>
    public IList<ImageOriginStat> ImageOrigins { get; set; }
    #endregion

    #region Server
    /// <summary>
    /// Is OPDS enabled
    /// </summary>
    public bool OpdsEnabled { get; set; }
    /// <summary>
    /// Is the server's folder watching switch on
    /// </summary>
    public bool EnableFolderWatching { get; set; }
    /// <summary>
    /// Is kepubify turned on in settings
    /// </summary>
    public bool? KepubifyEnabled { get; set; }
    /// <summary>
    /// The kepubify binary in use: shipped with Kavita or a custom path. Null while the startup check runs
    /// </summary>
    [EnumDataType(typeof(KepubifySource))]
    public KepubifySource? KepubifySource { get; set; }
    /// <summary>
    /// Why kepubify is off. Null when it works, or while the startup check runs
    /// </summary>
    [EnumDataType(typeof(KepubifyOffReason))]
    public KepubifyOffReason? KepubifyOffReason { get; set; }
    /// <summary>
    /// Kobo devices across all users
    /// </summary>
    public int KoboDeviceCount { get; set; }
    /// <summary>
    /// The admin turned off Kobo image processing for every device
    /// </summary>
    public bool KoboImageProcessingDisabled { get; set; }
    /// <summary>
    /// The admin's default Kobo image steps differ from Kavita's built-in ones
    /// </summary>
    public bool KoboDefaultsChanged { get; set; }
    /// <summary>
    /// Active client devices per type, seen in the last 30 days
    /// </summary>
    public IList<ClientDeviceTypeStatV3> ClientDeviceTypes { get; set; }
    /// <summary>
    /// Series with an id per Kavita+ metadata provider
    /// </summary>
    public IList<MatchProviderStatV3> MatchProviders { get; set; }
    /// <summary>
    /// Failed Kavita+ audit log entries per category, last 30 days
    /// </summary>
    public IList<KavitaPlusFailureStatV3> KavitaPlusFailures { get; set; }
    /// <summary>
    /// Unprocessed scrobble events
    /// </summary>
    public int ScrobbleBacklogCount { get; set; }
    /// <summary>
    /// Age in days of the oldest unprocessed scrobble event, null when there is none
    /// </summary>
    public int? ScrobbleBacklogOldestDays { get; set; }
    /// <summary>
    /// The encoding the server is using to save media
    /// </summary>
    [EnumDataType(typeof(EncodeFormat))]
    public EncodeFormat EncodeMediaAs { get; set; }
    /// <summary>
    /// The last user reading progress on the server (in UTC)
    /// </summary>
    public DateTime LastReadTime { get; set; }
    /// <summary>
    /// Is this server using Kavita+
    /// </summary>
    public bool ActiveKavitaPlusSubscription { get; set; }
    /// <summary>
    /// Null when the Kavita version does not send it, in which case <see cref="ActiveKavitaPlusSubscription"/> is used
    /// </summary>
    [EnumDataType(typeof(KavitaPlusState))]
    public KavitaPlusState? KavitaPlusState { get; set; }
    /// <summary>
    /// Kavita+ effective price is 0, after coupons
    /// </summary>
    public bool? KavitaPlusIsFree { get; set; }
    /// <summary>
    ///  Is OIDC enabled
    /// </summary>
    public bool OidcEnabled { get; set; }
    #endregion

    #region Users
    /// <summary>
    /// If there is at least one user that is using an age restricted profile on the instance
    /// </summary>
    /// <remarks>Introduced in v0.6.0</remarks>
    [Obsolete("Not sent since Stats V3; KavitaStats derives it from each user's AgeRestriction")]
    public bool UsingRestrictedProfiles { get; set; }

    public IList<UserStatV3> Users { get; set; }

    #endregion
}
