using System;
using System.ComponentModel;
using Kavita.Models.Attributes;
using Kavita.Models.DTOs.Settings;

namespace Kavita.Models.Entities.Enums;

/// <summary>
/// 15 is blocked as it was EnableSwaggerUi, which is no longer used
/// </summary>
public enum ServerSettingKey
{
    /// <summary>
    /// Cron format for how often full library scans are performed.
    /// </summary>
    [Description("TaskScan")]
    TaskScan = 0,
    /// <summary>
    /// Where files are cached. Not currently used.
    /// </summary>
    [Description("CacheDirectory")]
    CacheDirectory = 1,
    /// <summary>
    /// Cron format for how often backups are taken.
    /// </summary>
    [Description("TaskBackup")]
    TaskBackup = 2,
    /// <summary>
    /// Logging level for Server. Not managed in DB. Managed in appsettings.json and synced to DB.
    /// </summary>
    [Description("LoggingLevel")]
    LoggingLevel = 3,
    /// <summary>
    /// Port server listens on. Not managed in DB. Managed in appsettings.json and synced to DB.
    /// </summary>
    [Description("Port")]
    Port = 4,
    /// <summary>
    /// Where the backups are stored.
    /// </summary>
    [Description("BackupDirectory")]
    BackupDirectory = 5,
    /// <summary>
    /// Allow anonymous data to be reported to KavitaStats
    /// </summary>
    [Description("AllowStatCollection")]
    AllowStatCollection = 6,
    /// <summary>
    /// Is OPDS enabled for the server
    /// </summary>
    [Description("EnableOpds")]
    EnableOpds = 7,
    // Removed option on 8 in v0.9.0
    /// <summary>
    /// Base Url for the server. Not Implemented.
    /// </summary>
    [Description("BaseUrl")]
    BaseUrl = 9,
    /// <summary>
    /// Represents this installation of Kavita. Is tied to Stat reporting but has no information about user or files.
    /// </summary>
    [Description("InstallId")]
    InstallId = 10,
    /// <summary>
    /// Represents the version the software is running.
    /// </summary>
    /// <remarks>This will be updated on Startup to the latest release. Provides ability to detect if certain migrations need to be run.</remarks>
    [Description("InstallVersion")]
    InstallVersion = 11,
    /// <summary>
    /// Location of where bookmarks are stored
    /// </summary>
    [Description("BookmarkDirectory")]
    BookmarkDirectory = 12,
    // Removed option on 13 in v0.9.0
    // Removed option on 14 in v0.9.0
    /// <summary>
    /// Total Number of Backups to maintain before cleaning. Default 30, min 1.
    /// </summary>
    [Description("TotalBackups")]
    TotalBackups = 16,
    /// <summary>
    /// If Kavita should watch the library folders and process changes
    /// </summary>
    [Description("EnableFolderWatching")]
    EnableFolderWatching = 17,
    /// <summary>
    /// Total number of days worth of logs to keep
    /// </summary>
    [Description("TotalLogs")]
    TotalLogs = 18,
    // Removed option on 19 in v0.9.0
    /// <summary>
    /// The Host name (ie Reverse proxy domain name) for the server. Used for email link generation
    /// </summary>
    [Description("HostName")]
    [ExportScrub(ExportScrubKind.Host)]
    HostName = 20,
    /// <summary>
    /// Ip addresses the server listens on. Not managed in DB. Managed in appsettings.json and synced to DB.
    /// </summary>
    [Description("IpAddresses")]
    [ExportScrub(ExportScrubKind.IpAddress)]
    IpAddresses = 21,
    /// <summary>
    /// Encode all media as PNG/WebP/AVIF/etc.
    /// </summary>
    /// <remarks>As of v0.7.3 this replaced ConvertCoverToWebP and ConvertBookmarkToWebP</remarks>
    [Description("EncodeMediaAs")]
    EncodeMediaAs = 22,
    /// <summary>
    /// A Kavita+ Subscription license key
    /// </summary>
    [Description("LicenseKey")]
    [ExportScrub(ExportScrubKind.Random)]
    LicenseKey = 23,
    /// <summary>
    /// The size in MB for Caching API data
    /// </summary>
    [Description("Cache")]
    CacheSize = 24,
    /// <summary>
    /// How many Days since today in the past for reading progress, should content be considered for On Deck, before it gets removed automatically
    /// </summary>
    [Obsolete("User preference")]
    [Description("OnDeckProgressDays")]
    OnDeckProgressDays = 25,
    /// <summary>
    /// How many Days since today in the past for chapter updates, should content be considered for On Deck, before it gets removed automatically
    /// </summary>
    [Obsolete("User Preference")]
    [Description("OnDeckUpdateDays")]
    OnDeckUpdateDays = 26,
    /// <summary>
    /// The size of the cover image thumbnail. Defaults to <see cref="CoverImageSize"/>.Default
    /// </summary>
    [Description("CoverImageSize")]
    CoverImageSize = 27,
    #region EmailSettings
    /// <summary>
    /// The address of the emailer host
    /// </summary>
    [Description("EmailSenderAddress")]
    [ExportScrub(ExportScrubKind.Email)]
    EmailSenderAddress = 28,
    /// <summary>
    /// What the email name should be
    /// </summary>
    [Description("EmailSenderDisplayName")]
    EmailSenderDisplayName = 29,
    [Description("EmailAuthUserName")]
    [ExportScrub(ExportScrubKind.Random)]
    EmailAuthUserName = 30,
    [Description("EmailAuthPassword")]
    [ExportScrub(ExportScrubKind.Random)]
    EmailAuthPassword = 31,
    [Description("EmailHost")]
    [ExportScrub(ExportScrubKind.Host)]
    EmailHost = 32,
    [Description("EmailPort")]
    EmailPort = 33,
    [Description("EmailEnableSsl")]
    EmailEnableSsl = 34,
    /// <summary>
    /// Number of bytes that the sender allows to be sent through
    /// </summary>
    [Description("EmailSizeLimit")]
    EmailSizeLimit = 35,
    /// <summary>
    /// Should Kavita use config/templates for Email templates or the default ones
    /// </summary>
    [Description("EmailCustomizedTemplates")]
    EmailCustomizedTemplates = 36,
    #endregion
    /// <summary>
    /// When the cleanup task should run - Critical to keeping Kavita working
    /// </summary>
    [Description("TaskCleanup")]
    TaskCleanup = 37,
    /// <summary>
    /// The Date Kavita was first installed
    /// </summary>
    [Description("FirstInstallDate")]
    FirstInstallDate = 38,
    /// <summary>
    /// The Version of Kavita on the first run
    /// </summary>
    [Description("FirstInstallVersion")]
    FirstInstallVersion = 39,
    /// <summary>
    /// A Json object of type <see cref="Kavita.Models.DTOs.Settings.OidcConfigDto"/>
    /// </summary>
    [Description("OidcConfiguration")]
    [ExportScrub(ExportScrubKind.Json, typeof(OidcConfigDto))]
    OidcConfiguration = 40,
    /// <summary>
    /// The resolution to render PDFs as when delivering them as images.
    /// </summary>
    [Description("PdfRenderResolution")]
    PdfRenderResolution = 41,
    /// <summary>
    /// How many times Kavita has pinged the Stats API
    /// </summary>
    /// <remarks>After a set amount, the Stats API will stop recording some information, like Average I/O time</remarks>
    [Description("StatsApiHits")]
    StatsApiHits = 42,
    /// <summary>
    /// When the CBL Sync task should run
    /// </summary>
    [Description("TaskCblSync")]
    TaskCblSync = 43,
    /// <summary>
    /// Is kepub conversion enabled. Turned off by the server when the shipped kepubify fails its hash check
    /// </summary>
    [Description("EnableKepubify")]
    EnableKepubify = 44,
    /// <summary>
    /// Is KoboSync enabled on this server
    /// </summary>
    [Description("EnableKobo")]
    EnableKobo = 45,
    /// <summary>
    /// When the reading list and collection covers built from their items are refreshed
    /// </summary>
    [Description("TaskCompositeCovers")]
    TaskCompositeCovers = 46,
    /// <summary>
    /// The server-wide default kobo optimization steps (image steps) and a special flag that bars any changes
    /// </summary>
    [Description("DefaultKoboOptimizations")]
    DefaultKoboOptimizations = 47,
}
