using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Kavita.Common.Extensions;
using Kavita.Models.DTOs.Account;
using Kavita.Models.DTOs.KavitaPlus.Scrobble;
using Kavita.Models.DTOs.Reader;
using Kavita.Models.DTOs.Settings;
using Kavita.Models.DTOs.SignalR.Bodies;
using Kavita.Models.DTOs.Update;
using Kavita.Models.Entities.Enums;
using Kavita.Models.Entities.ReadingLists;

namespace Kavita.Models.DTOs.SignalR;

#nullable enable

public static class MessageFactoryEntityTypes
{
    public const string Library = "library";
    public const string Series = "series";
    public const string Volume = "volume";
    public const string Chapter = "chapter";
    public const string Collection = "collection";
    public const string ReadingList = "readingList";
    public const string Person = "person";
    public const string User = "user";
}
public static class MessageFactory
{
    /// <summary>
    /// An update is available for the Kavita instance
    /// </summary>
    public const string UpdateAvailable = "UpdateAvailable";
    /// <summary>
    /// Used to tell when a scan series completes. This also informs UI to update series metadata
    /// </summary>
    public const string ScanSeries = "ScanSeries";
    /// <summary>
    /// Event sent out during Refresh Metadata for progress tracking
    /// </summary>
    private const string CoverUpdateProgress = "CoverUpdateProgress";
    /// <summary>
    /// Series is added to server
    /// </summary>
    public const string SeriesAdded = "SeriesAdded";
    /// <summary>
    /// Series is removed from server
    /// </summary>
    public const string SeriesRemoved = "SeriesRemoved";
    /// <summary>
    /// When a user is connects/disconnects from server
    /// </summary>
    public const string OnlineUsers = "OnlineUsers";
    /// <summary>
    /// When a Collection has been updated
    /// </summary>
    public const string CollectionUpdated = "CollectionUpdated";
    /// <summary>
    /// Event sent out during backing up the database
    /// </summary>
    private const string BackupDatabaseProgress = "BackupDatabaseProgress";
    /// <summary>
    /// Event sent out during cleaning up temp and cache folders
    /// </summary>
    private const string CleanupProgress = "CleanupProgress";
    /// <summary>
    /// Event sent out while a debug export is built
    /// </summary>
    private const string DebugExportProgress = "DebugExportProgress";
    /// <summary>
    /// Event sent out during downloading of files
    /// </summary>
    public const string DownloadProgress = "DownloadProgress";
    /// <summary>
    /// A cover was updated
    /// </summary>
    public const string CoverUpdate = "CoverUpdate";
    /// <summary>
    /// A custom site theme was removed or added
    /// </summary>
    private const string SiteThemeProgress = "SiteThemeProgress";
    /// <summary>
    /// A custom book theme was removed or added
    /// </summary>
    private const string BookThemeProgress = "BookThemeProgress";
    /// <summary>
    /// A type of event that has progress (determinate or indeterminate).
    /// The underlying event will have a name to give details on how to handle.
    /// </summary>
    /// <remarks>This is not an Event Name, it is used as the method only</remarks>
    public const string NotificationProgress = "NotificationProgress";
    /// <summary>
    /// Event sent out when Scan Loop is parsing a file
    /// </summary>
    private const string FileScanProgress = "FileScanProgress";
    /// <summary>
    /// A generic error that can occur in background processing
    /// </summary>
    public const string Error = "Error";
    /// <summary>
    /// When DB updates are occuring during a library/series scan
    /// </summary>
    private const string ScanProgress = "ScanProgress";
    /// <summary>
    /// When a library is created/deleted in the Server
    /// </summary>
    public const string LibraryModified = "LibraryModified";
    /// <summary>
    /// A user's progress was modified
    /// </summary>
    public const string UserProgressUpdate = "UserProgressUpdate";
    /// <summary>
    /// A user's account or preferences were updated and UI needs to refresh to stay in sync
    /// </summary>
    public const string UserUpdate = "UserUpdate";
    /// <summary>
    /// When managed media (covers, bookmarks, favicons, ...) is being converted or cleaned up
    /// </summary>
    private const string ConvertMediaProgress = "ConvertMediaProgress";
    /// <summary>
    /// When files are being scanned to calculate word count
    /// </summary>
    private const string WordCountAnalyzerProgress = "WordCountAnalyzerProgress";
    /// <summary>
    /// A generic message that can occur in background processing to inform user, but no direct action is needed
    /// </summary>
    public const string Info = "Info";
    /// <summary>
    /// When files are being emailed to a device
    /// </summary>
    public const string SendingToDevice = "SendingToDevice";
    /// <summary>
    /// A Scrobbling Key has expired and needs rotation
    /// </summary>
    public const string ScrobblingKeyExpired = "ScrobblingKeyExpired";
    /// <summary>
    /// A scrobbling sync finished and at least one event failed
    /// </summary>
    public const string ScrobbleSyncCompleted = "ScrobbleSyncCompleted";
    /// <summary>
    /// Order, Visibility, etc has changed on the Dashboard. UI will refresh the layout
    /// </summary>
    public const string DashboardUpdate = "DashboardUpdate";
    /// <summary>
    /// Order, Visibility, etc has changed on the Sidenav. UI will refresh the layout
    /// </summary>
    public const string SideNavUpdate = "SideNavUpdate";
    /// <summary>
    /// A Theme was updated and UI should refresh to get the latest version
    /// </summary>
    public const string SiteThemeUpdated = "SiteThemeUpdated";
    /// <summary>
    /// A Progress event when a smart collection is synchronizing
    /// </summary>
    public const string SmartCollectionSync = "SmartCollectionSync";
    /// <summary>
    /// Chapter is removed from server
    /// </summary>
    public const string ChapterRemoved = "ChapterRemoved";
    /// <summary>
    /// Chapter is updated
    /// </summary>
    public const string ChapterUpdated = "ChapterUpdated";
    /// <summary>
    /// Volume is removed from server
    /// </summary>
    public const string VolumeRemoved = "VolumeRemoved";
    /// <summary>
    /// A Person merged has been merged into another
    /// </summary>
    public const string PersonMerged = "PersonMerged";
    /// <summary>
    /// A Rate limit error was hit when matching a series with Kavita+
    /// </summary>
    public const string ExternalMatchRateLimitError = "ExternalMatchRateLimitError";
    /// <summary>
    /// Annotation is updated within the reader
    /// </summary>
    public const string AnnotationUpdate = "AnnotationUpdate";
    /// <summary>
    /// A Reading Session is starting or updating
    /// </summary>
    public const string ReadingSessionUpdate = "ReadingSessionUpdate";
    /// <summary>
    /// A Reading Session is closing
    /// </summary>
    public const string ReadingSessionClose = "ReadingSessionClose";
    /// <summary>
    /// Auth key has been rotated, created
    /// </summary>
    public const string AuthKeyUpdate = nameof(AuthKeyUpdate);
    /// <summary>
    /// An Auth key has been deleted
    /// </summary>
    public const string AuthKeyDeleted = nameof(AuthKeyDeleted);
    /// <summary>
    /// A reading list was updated via a Sync Operation
    /// </summary>
    public const string ReadingListUpdated = nameof(ReadingListUpdated);
    /// <summary>
    /// A series was updated (E.x. K+ match)
    /// </summary>
    public const string SeriesUpdated = nameof(SeriesUpdated);
    /// <summary>
    /// A scrobble provider has had their (authentication) details updated
    /// </summary>
    public const string ScrobbleProviderUpdated = nameof(ScrobbleProviderUpdated);
    /// <summary>
    /// The K+ license info has updated
    /// </summary>
    public const string LicenseInfoUpdate = nameof(LicenseInfoUpdate);
    /// <summary>
    /// The K+ Metadata for a series has been updated
    /// </summary>
    public const string ExternalMetadataUpdate = nameof(ExternalMetadataUpdate);
    /// <summary>
    /// Progress event send after a batch completes
    /// </summary>
    public const string RerunMetadataMappingsProgress = nameof(RerunMetadataMappingsProgress);
    /// <summary>
    /// Delayed scans were moved or removed after a scan ended
    /// </summary>
    public const string ScanRescheduled = nameof(ScanRescheduled);

    private const string ScanQueuedSubtitle = "Another scan is running. Scans run one at a time, in the order they were asked for.";


    public static SignalRMessageDto DashboardUpdateEvent(int userId)
    {
        return new SignalRMessageDto()
        {
            Name = DashboardUpdate,
            Priority = MessageEventPriority.Silent,
            Title = "Dashboard Update",
            Progress = ProgressType.None,
            EventType = ProgressEventType.Single,
            Body = new DashboardUpdateEventBodyDto(userId)
        };
    }

    public static SignalRMessageDto SideNavUpdateEvent(int userId)
    {
        return new SignalRMessageDto()
        {
            Name = SideNavUpdate,
            Priority = MessageEventPriority.Silent,
            Title = "SideNav Update",
            Progress = ProgressType.None,
            EventType = ProgressEventType.Single,
            Body = new SideNavUpdateEventBodyDto(userId)
        };
    }


    public static SignalRMessageDto ScanSeriesEvent(int libraryId, int seriesId, string seriesName)
    {
        return new SignalRMessageDto()
        {
            Name = ScanSeries,
            Priority = MessageEventPriority.Silent,
            EventType = ProgressEventType.Single,
            Body = new ScanSeriesEventBodyDto(libraryId, seriesId, seriesName)
        };
    }

    public static SignalRMessageDto SeriesAddedEvent(int seriesId, string seriesName, int libraryId)
    {
        return new SignalRMessageDto()
        {
            Name = SeriesAdded,
            Priority = MessageEventPriority.Silent,
            Body = new SeriesAddedEventBodyDto(libraryId, seriesId, seriesName)
        };
    }

    public static SignalRMessageDto SeriesRemovedEvent(int seriesId, int libraryId)
    {
        return new SignalRMessageDto()
        {
            Name = SeriesRemoved,
            Priority = MessageEventPriority.Silent,
            Body = new SeriesRemovedEventBodyDto(libraryId, seriesId)
        };
    }

    public static SignalRMessageDto ChapterRemovedEvent(int chapterId, int seriesId)
    {
        return new SignalRMessageDto()
        {
            Name = ChapterRemoved,
            Priority = MessageEventPriority.Silent,
            Body = new ChapterRemovedEventBodyDto(seriesId, chapterId)
        };
    }

    public static SignalRMessageDto ChapterUpdatedEvent(int chapterId, int seriesId)
    {
        return new SignalRMessageDto
        {
            Name = ChapterUpdated,
            Priority = MessageEventPriority.Silent,
            Body = new ChapterUpdatedEventBodyDto(seriesId, chapterId)
        };
    }

    public static SignalRMessageDto VolumeRemovedEvent(int volumeId, int seriesId)
    {
        return new SignalRMessageDto()
        {
            Name = VolumeRemoved,
            Priority = MessageEventPriority.Silent,
            Body = new VolumeRemovedEventBodyDto(seriesId, volumeId)
        };
    }


    public static SignalRMessageDto WordCountAnalyzerProgressEvent(int libraryId, float progress, string eventType, string subtitle = "")
    {
        return new SignalRMessageDto()
        {
            Name = WordCountAnalyzerProgress,
            Priority = MessageEventPriority.Activity,
            Title = "Analyzing Word count",
            SubTitle = subtitle,
            EventType = eventType,
            Progress = ProgressType.Determinate,
            Body = new WordCountAnalyzerProgressEventBodyDto(libraryId, progress, DateTime.Now)
        };
    }

    public static SignalRMessageDto CoverUpdateProgressEvent(int libraryId, float progress, string eventType, string subtitle = "",
        string? seriesName = null)
    {
        // TODO: Validate if this can be Utc
        return new SignalRMessageDto()
        {
            Name = CoverUpdateProgress,
            Priority = MessageEventPriority.Activity,
            Title = "Refreshing Covers",
            SubTitle = subtitle,
            EventType = eventType,
            Progress = ProgressType.Determinate,
            Body = new CoverUpdateProgressEventBodyDto(libraryId, progress, DateTime.Now, seriesName)
        };
    }

    public static SignalRMessageDto BackupDatabaseProgressEvent(float progress, string subtitle = "")
    {
        return new SignalRMessageDto()
        {
            Name = BackupDatabaseProgress,
            Priority = MessageEventPriority.Activity,
            Title = "Backing up Database",
            SubTitle = subtitle,
            EventType = progress switch
            {
                0f => "started",
                1f => "ended",
                _ => "updated"
            },
            Progress = ProgressType.Determinate,
            Body = new BackupDatabaseProgressEventBodyDto(progress)
        };
    }
    public static SignalRMessageDto DebugExportProgressEvent(float progress, string subtitle = "")
    {
        return new SignalRMessageDto()
        {
            Name = DebugExportProgress,
            Priority = MessageEventPriority.Activity,
            Title = "Building Debug Export",
            SubTitle = subtitle,
            EventType = progress switch
            {
                0f => "started",
                1f => "ended",
                _ => "updated"
            },
            Progress = ProgressType.Determinate,
            Body = new DebugExportProgressEventBodyDto(progress)
        };
    }

    public static SignalRMessageDto CleanupProgressEvent(float progress, string subtitle = "")
    {
        return new SignalRMessageDto()
        {
            Name = CleanupProgress,
            Priority = MessageEventPriority.Activity,
            Title = "Performing Cleanup",
            SubTitle = subtitle,
            EventType = progress switch
            {
                0f => "started",
                1f => "ended",
                _ => "updated"
            },
            Progress = ProgressType.Determinate,
            Body = new CleanupProgressEventBodyDto(progress)
        };
    }


    public static SignalRMessageDto UpdateVersionEvent(UpdateNotificationDto update)
    {
        // TODO: Refactor so the Dto is part of a body
        return new SignalRMessageDto
        {
            Name = UpdateAvailable,
            Priority = MessageEventPriority.Action,
            Title = "Update Available",
            SubTitle = update.UpdateTitle,
            EventType = ProgressEventType.Single,
            Progress = ProgressType.None,
            Body = update
        };
    }

    public static SignalRMessageDto SendingToDeviceEvent(string subtitle, string eventType)
    {
        return new SignalRMessageDto
        {
            Name = SendingToDevice,
            Priority = MessageEventPriority.Activity,
            Title = "Sending files to Device",
            SubTitle = subtitle,
            EventType = eventType,
            Progress = ProgressType.Indeterminate,
            Body = new SendingToDeviceEventBodyDto()
        };
    }


    public static SignalRMessageDto CollectionUpdatedEvent(int collectionId)
    {
        return new SignalRMessageDto
        {
            Name = CollectionUpdated,
            Priority = MessageEventPriority.Silent,
            Progress = ProgressType.None,
            EventType = ProgressEventType.Single,
            Body = new CollectionUpdatedEventBodyDto(collectionId)
        };
    }


    public static SignalRMessageDto ErrorEvent(string title, string subtitle)
    {
        return new SignalRMessageDto
        {
            Name = Error,
            Priority = MessageEventPriority.Error,
            Title = title,
            SubTitle = subtitle,
            Progress = ProgressType.None,
            EventType = ProgressEventType.Single,
            Body = new ErrorEventBodyDto(Error, title, subtitle)
        };
    }

    public static SignalRMessageDto InfoEvent(string title, string subtitle)
    {
        return new SignalRMessageDto
        {
            Name = Info,
            Priority = MessageEventPriority.Info,
            Title = title,
            SubTitle = subtitle,
            Progress = ProgressType.None,
            EventType = ProgressEventType.Single,
            Body = new InfoEventBodyDto(Info, title, subtitle)
        };
    }

    #region Coded Error and Info

    // Body repeats Name, Title and SubTitle because the current widget reads them from the payload.
    // A LibraryId or SeriesId in Body narrows the audience of an onlyAdmins: false send to users with access
    private static SignalRMessageDto CodedEvent(string name, string code, string title, string subtitle, object body,
        MessageEventPriority? priority = null)
    {
        return new SignalRMessageDto
        {
            Name = name,
            Priority = priority ?? (name == Error ? MessageEventPriority.Error : MessageEventPriority.Info),
            Code = code,
            Title = title,
            SubTitle = subtitle,
            Progress = ProgressType.None,
            EventType = ProgressEventType.Single,
            Body = body
        };
    }

    public static SignalRMessageDto RootFoldersInaccessibleEvent(int libraryId, string libraryName, string[] folders)
    {
        const string title = "Some of the root folders for library are not accessible. Please check that drives are connected and rescan. Scan will be aborted";
        var subtitle = string.Join(", ", folders);

        return CodedEvent(Error, MessageEventCode.RootFoldersInaccessible, title, subtitle, new
        {
            Name = Error,
            Title = title,
            SubTitle = subtitle,
            LibraryId = libraryId,
            LibraryName = libraryName,
            Folders = folders,
        });
    }

    public static SignalRMessageDto RootFoldersUnreadableEvent(int libraryId, string libraryName, IList<string> folders)
    {
        var title = $"Some of the root folders for {libraryName} could not be read. Scan has been aborted";
        var subtitle = string.Join(", ", folders);

        return CodedEvent(Error, MessageEventCode.RootFoldersUnreadable, title, subtitle,
            new RootFoldersUnreadableEventBodyDto(Error, title, subtitle, libraryId, libraryName, folders));
    }

    public static SignalRMessageDto UnreadableFoldersEvent(int libraryId, string libraryName, IReadOnlyList<string> folders)
    {
        var title = $"Some folders in {libraryName} could not be read. Their series were kept as they are";
        var shown = folders.Take(UnreadableFoldersEventBodyDto.MaxFolders).ToList();
        var subtitle = string.Join(", ", shown);

        return CodedEvent(Error, MessageEventCode.UnreadableFolders, title, subtitle,
            new UnreadableFoldersEventBodyDto(Error, title, subtitle, libraryId, libraryName, shown, folders.Count));
    }

    public static SignalRMessageDto RootFoldersEmptyEvent(int libraryId, string libraryName)
    {
        var title = $"Some of the root folders for the library, {libraryName}, are empty.";
        const string subtitle = "Either your mount has been disconnected or you are trying to delete all series in the library. " +
                                "Scan has been aborted. " +
                                "Check that your mount is connected or change the library's root folder and rescan";

        return CodedEvent(Error, MessageEventCode.RootFoldersEmpty, title, subtitle, new
        {
            Name = Error,
            Title = title,
            SubTitle = subtitle,
            LibraryId = libraryId,
            LibraryName = libraryName,
        });
    }

    /// <param name="detailsHtml">Explanation and collision table, rendered as-is in the details dialog</param>
    public static SignalRMessageDto SeriesCollisionEvent(int libraryId, string libraryName, string seriesName, string detailsHtml)
    {
        var title = $"Series collision on \"{seriesName}\" in library {libraryName}";

        return CodedEvent(Error, MessageEventCode.SeriesCollision, title, detailsHtml, new
        {
            Name = Error,
            Title = title,
            SubTitle = detailsHtml,
            LibraryId = libraryId,
            LibraryName = libraryName,
            SeriesName = seriesName,
        });
    }

    /// <param name="seriesId">Null when the series was new and never saved</param>
    public static SignalRMessageDto FilesOutsideFolderEvent(int libraryId, int? seriesId, string seriesName)
    {
        var title = $"{seriesName} has files spread outside a single series folder";
        const string subtitle = "This has negative performance effects. Please ensure all series are under a single folder from library";

        return CodedEvent(Info, MessageEventCode.FilesOutsideFolder, title, subtitle, new
        {
            Name = Info,
            Title = title,
            SubTitle = subtitle,
            LibraryId = libraryId,
            SeriesId = seriesId,
            SeriesName = seriesName,
        }, MessageEventPriority.Action);
    }

    public static SignalRMessageDto ScanSeriesNotNestedEvent(int libraryId, int seriesId, string seriesName)
    {
        var title = $"{seriesName} scan aborted";
        const string subtitle = "Files for series are not in a nested folder under library path. Correct this and rescan.";

        return CodedEvent(Error, MessageEventCode.ScanSeriesNotNested, title, subtitle, new
        {
            Name = Error,
            Title = title,
            SubTitle = subtitle,
            LibraryId = libraryId,
            SeriesId = seriesId,
            SeriesName = seriesName,
        });
    }

    public static SignalRMessageDto ScanSeriesNoRootEvent(int libraryId, int seriesId, string seriesName)
    {
        var title = $"{seriesName} scan aborted";
        const string subtitle = "Scan Series could not find a single, valid folder root for files";

        return CodedEvent(Error, MessageEventCode.ScanSeriesNoRoot, title, subtitle, new
        {
            Name = Error,
            Title = title,
            SubTitle = subtitle,
            LibraryId = libraryId,
            SeriesId = seriesId,
            SeriesName = seriesName,
        });
    }

    public static SignalRMessageDto ScanSeriesNoFilesEvent(int libraryId, int seriesId, string seriesName)
    {
        var title = $"Error scanning {seriesName}";
        const string subtitle = "We weren't able to find any files in the series scan, but there should be. Please correct your naming convention or put Series in a dedicated folder. Aborting scan";

        return CodedEvent(Error, MessageEventCode.ScanSeriesNoFiles, title, subtitle, new
        {
            Name = Error,
            Title = title,
            SubTitle = subtitle,
            LibraryId = libraryId,
            SeriesId = seriesId,
            SeriesName = seriesName,
        });
    }

    public static SignalRMessageDto ScanSeriesFolderMissingEvent(int libraryId, int seriesId, string seriesName)
    {
        var title = $"{seriesName} folder is missing";
        const string subtitle = "The folder the series was in is missing. Delete series manually or perform a library scan.";

        return CodedEvent(Info, MessageEventCode.ScanSeriesFolderMissing, title, subtitle, new
        {
            Name = Info,
            Title = title,
            SubTitle = subtitle,
            LibraryId = libraryId,
            SeriesId = seriesId,
            SeriesName = seriesName,
        }, MessageEventPriority.Action);
    }

    public static SignalRMessageDto ScanSeriesFailedEvent(int libraryId, string libraryName, int seriesId, string seriesName, string error)
    {
        var title = $"Scan of {seriesName} in {libraryName} failed";

        return CodedEvent(Error, MessageEventCode.ScanSeriesFailed, title, error, new
        {
            Name = Error,
            Title = title,
            SubTitle = error,
            LibraryId = libraryId,
            LibraryName = libraryName,
            SeriesId = seriesId,
            SeriesName = seriesName,
        });
    }

    public static SignalRMessageDto ScanNoWorkEvent(int libraryId, int seriesId, string seriesName, DateTime lastFolderScanned)
    {
        var title = $"{seriesName} scan has no work to do";
        var subtitle = $"All folders have not been changed since last scan ({lastFolderScanned.ToString(CultureInfo.CurrentCulture)}). Scan will be aborted.";

        return CodedEvent(Info, MessageEventCode.ScanNoWork, title, subtitle, new
        {
            Name = Info,
            Title = title,
            SubTitle = subtitle,
            LibraryId = libraryId,
            SeriesId = seriesId,
            SeriesName = seriesName,
        });
    }

    /// <param name="seriesId">Null when the series was new and never saved</param>
    public static SignalRMessageDto DbWriteFailedEvent(int libraryId, int? seriesId, string seriesName, string error)
    {
        var title = $"There was an issue writing to the DB for Series {seriesName}";

        return CodedEvent(Error, MessageEventCode.DbWriteFailed, title, error, new
        {
            Name = Error,
            Title = title,
            SubTitle = error,
            LibraryId = libraryId,
            SeriesId = seriesId,
            SeriesName = seriesName,
        });
    }

    /// <param name="seriesId">Null when the series was new and never saved</param>
    /// <param name="reason">A message written for users, shown as is. Null for an unexpected error, never an exception's own message</param>
    public static SignalRMessageDto SeriesUpdateFailedEvent(int libraryId, int? seriesId, string seriesName, string? reason)
    {
        var title = $"Couldn't update {seriesName}";
        var subtitle = reason ?? "An unexpected error stopped this series from updating. Check the logs for details.";

        return CodedEvent(Error, MessageEventCode.SeriesUpdateFailed, title, subtitle, new
        {
            Name = Error,
            Title = title,
            SubTitle = subtitle,
            LibraryId = libraryId,
            SeriesId = seriesId,
            SeriesName = seriesName,
            Message = reason,
        });
    }

    public static SignalRMessageDto SeriesRemovalFailedEvent(int libraryId, string libraryName)
    {
        var title = $"Couldn't remove deleted series from {libraryName}";
        const string subtitle = "Series whose files are gone are still in the library. The next scan tries again.";

        return CodedEvent(Error, MessageEventCode.SeriesRemovalFailed, title, subtitle, new
        {
            Name = Error,
            Title = title,
            SubTitle = subtitle,
            LibraryId = libraryId,
            LibraryName = libraryName,
        });
    }

    public static SignalRMessageDto LibraryScanFailedEvent(int libraryId, string libraryName, string error)
    {
        var title = $"Scan of {libraryName} failed";

        return CodedEvent(Error, MessageEventCode.LibraryScanFailed, title, error, new
        {
            Name = Error,
            Title = title,
            SubTitle = error,
            LibraryId = libraryId,
            LibraryName = libraryName,
        });
    }

    public static SignalRMessageDto FolderWatchFallbackEvent(int libraryId, string libraryName, string folder, FolderWatchFallbackReason reason)
    {
        const string title = "Library is now using Polling";
        var subtitle = reason == FolderWatchFallbackReason.Errors
            ? $"Too many errors occurred watching {folder}, so {libraryName} was switched to Polling. Use Retry on the library's Folder tab to watch again"
            : $"The watcher missed a change in {folder}, so {libraryName} was switched to Polling. Use Retry on the library's Folder tab to watch again";

        return CodedEvent(Info, MessageEventCode.FolderWatchFallback, title, subtitle,
            new FolderWatchFallbackEventBodyDto(Info, title, subtitle, libraryId, libraryName, folder, reason));
    }

    /// <param name="scheduledForUtc">Pass the same value given to Hangfire. A later retime can move the job, ScanRescheduled carries the new time</param>
    public static SignalRMessageDto ScanLibrariesDelayedEvent(DateTime scheduledForUtc)
    {
        const string title = "Scan all libraries queued";

        return CodedEvent(Info, MessageEventCode.ScanLibrariesDelayed, title, ScanQueuedSubtitle, new
        {
            Name = Info,
            Title = title,
            SubTitle = ScanQueuedSubtitle,
            ScheduledForUtc = scheduledForUtc,
        });
    }

    /// <inheritdoc cref="ScanLibrariesDelayedEvent"/>
    public static SignalRMessageDto ScanLibraryDelayedEvent(int libraryId, string libraryName, DateTime scheduledForUtc)
    {
        var title = $"Scan {libraryName} queued";

        return CodedEvent(Info, MessageEventCode.ScanLibraryDelayed, title, ScanQueuedSubtitle, new
        {
            Name = Info,
            Title = title,
            SubTitle = ScanQueuedSubtitle,
            LibraryId = libraryId,
            LibraryName = libraryName,
            ScheduledForUtc = scheduledForUtc,
        });
    }

    /// <inheritdoc cref="ScanLibrariesDelayedEvent"/>
    public static SignalRMessageDto ScanSeriesDelayedEvent(int libraryId, int seriesId, string seriesName, DateTime scheduledForUtc)
    {
        var title = $"Scan {seriesName} queued";

        return CodedEvent(Info, MessageEventCode.ScanSeriesDelayed, title, ScanQueuedSubtitle, new
        {
            Name = Info,
            Title = title,
            SubTitle = ScanQueuedSubtitle,
            LibraryId = libraryId,
            SeriesId = seriesId,
            SeriesName = seriesName,
            ScheduledForUtc = scheduledForUtc,
        });
    }

    /// <summary>Sent after a retime or when the set of folders waiting for a ScanFolder job changes</summary>
    /// <param name="scans">Every delayed scan, in run order</param>
    public static SignalRMessageDto ScanRescheduledEvent(IList<ScheduledScanDto> scans)
    {
        return new SignalRMessageDto()
        {
            Name = ScanRescheduled,
            Priority = MessageEventPriority.Silent,
            Title = "Scans rescheduled",
            Progress = ProgressType.None,
            EventType = ProgressEventType.Single,
            Body = new ScanRescheduledEventBodyDto(scans)
        };
    }

    public static SignalRMessageDto BackupFolderUnwritableEvent(string folder)
    {
        const string title = "Backup Service Error";
        var subtitle = $"Could not write to {folder}; aborting backup";

        return CodedEvent(Error, MessageEventCode.BackupFolderUnwritable, title, subtitle, new
        {
            Name = Error,
            Title = title,
            SubTitle = subtitle,
            Folder = folder,
        });
    }

    public static SignalRMessageDto BackupExistsEvent(string path)
    {
        const string title = "Backup Service Error";
        var subtitle = $"{path} already exists, aborting";

        return CodedEvent(Error, MessageEventCode.BackupExists, title, subtitle, new
        {
            Name = Error,
            Title = title,
            SubTitle = subtitle,
            Path = path,
        });
    }

    public static SignalRMessageDto CleanupOnHoldEvent()
    {
        const string title = "Cleanup";
        const string subtitle = "Cleanup put on hold as a media conversion in progress";

        return CodedEvent(Info, MessageEventCode.CleanupOnHold, title, subtitle, new
        {
            Name = Info,
            Title = title,
            SubTitle = subtitle,
        });
    }

    public static SignalRMessageDto DebugExportReadyEvent(string exportId, long bytes)
    {
        const string title = "Debug export ready";

        return CodedEvent(Info, MessageEventCode.DebugExportReady, title, exportId,
            new DebugExportReadyEventBodyDto(Info, title, exportId, exportId, bytes));
    }

    /// <summary>
    /// This is a one time event for a ManualMigration to inform of status
    /// </summary>
    public static SignalRMessageDto ImageMigrationSummaryEvent(int corrected, int deleted, long bytesSaved, int missing, int unreadable)
    {
        const string title = "Image migration finished";
        var subtitle = $"Cleaned up {corrected} images, deleted {deleted} and saved {bytesSaved} bytes. {missing} were missing and {unreadable} could not be read";

        return CodedEvent(Info, MessageEventCode.ImageMigrationSummary, title, subtitle,
            new ImageCleanupSummaryEventBodyDto(Info, title, subtitle, corrected, deleted, bytesSaved, missing, unreadable));
    }

    public static SignalRMessageDto MediaConversionSummaryEvent(int corrected, int deleted, long bytesSaved, int missing, int unreadable)
    {
        const string title = "Media conversion finished";
        var subtitle = $"Cleaned up {corrected} images, deleted {deleted} and saved {bytesSaved} bytes. {missing} were missing and {unreadable} could not be read";

        return CodedEvent(Info, MessageEventCode.MediaConversionSummary, title, subtitle,
            new ImageCleanupSummaryEventBodyDto(Info, title, subtitle, corrected, deleted, bytesSaved, missing, unreadable));
    }

    public static SignalRMessageDto BookmarkDirectoryMovedEvent(string path, int moved, int skipped)
    {
        const string title = "Bookmarks moved";
        var subtitle = $"Moved {moved} bookmark files to {path}. {skipped} were left in the old folder because the name was taken";

        var name = skipped > 0 ? Error : Info;

        return CodedEvent(name, MessageEventCode.BookmarkDirectoryMoved, title, subtitle,
            new BookmarkDirectoryMovedEventBodyDto(name, title, subtitle, path, moved, skipped));
    }

    public static SignalRMessageDto DebugExportFailedEvent(string exportId, string error)
    {
        const string title = "Debug export failed";

        return CodedEvent(Error, MessageEventCode.DebugExportFailed, title, error,
            new DebugExportFailedEventBodyDto(Error, title, error, exportId, error));
    }

    public static SignalRMessageDto WordCountFailedEvent(int libraryId, int seriesId, string seriesName, string filePath)
    {
        const string title = "There was an issue counting words on an epub";
        var subtitle = $"{seriesName} - {filePath}";

        return CodedEvent(Error, MessageEventCode.WordCountFailed, title, subtitle, new
        {
            Name = Error,
            Title = title,
            SubTitle = subtitle,
            LibraryId = libraryId,
            SeriesId = seriesId,
            SeriesName = seriesName,
            FilePath = filePath,
        });
    }

    /// <summary>Error when the check failed, so the widget shows it. Silent when kepub works or was unticked on purpose</summary>
    public static SignalRMessageDto KepubifyCheckedEvent(KepubifyStatusDto status)
    {
        var failed = status.Status == KepubifyCheckStatus.NotSupported && status.Reason != KepubifyOffReason.Disabled;
        var name = failed ? Error : Info;
        var title = failed ? "Kepubify is off" : "Kepubify checked";
        var subtitle = status.Reason switch
        {
            KepubifyOffReason.FileMissing => $"{status.Path} does not exist. Books sync to Kobo as plain epub",
            KepubifyOffReason.HashMismatch => $"{status.Path} does not match any known kepubify release, so the kepub setting was turned off. Books sync to Kobo as plain epub",
            KepubifyOffReason.VersionCheckFailed => $"{status.Path} did not report a kepubify version. Books sync to Kobo as plain epub",
            KepubifyOffReason.Disabled => "Kepubify is unticked in settings. Books sync to Kobo as plain epub",
            _ => $"Using {status.Path}",
        };

        return CodedEvent(name, MessageEventCode.KepubifyChecked, title, subtitle,
            new KepubifyCheckedEventBodyDto(name, title, subtitle, status),
            failed ? MessageEventPriority.Error : MessageEventPriority.Silent);
    }

    #endregion

    public static SignalRMessageDto LibraryModifiedEvent(int libraryId, string action)
    {
        return new SignalRMessageDto
        {
            Name = LibraryModified,
            Priority = MessageEventPriority.Silent,
            Title = "Library modified",
            Progress = ProgressType.None,
            EventType = ProgressEventType.Single,
            Body = new LibraryModifiedEventBodyDto(libraryId, action)
        };
    }

    public static SignalRMessageDto DownloadProgressEvent(string username, string downloadName, string subtitle, float progress, string eventType = "updated", string? correlationId = null)
    {
        return new SignalRMessageDto()
        {
            Name = DownloadProgress,
            Priority = MessageEventPriority.Activity,
            CorrelationId = correlationId,
            Title = $"Preparing {username.SentenceCase()} the download of {downloadName}",
            SubTitle = subtitle,
            EventType = eventType,
            Progress = ProgressType.Determinate,
            Body = new DownloadProgressEventBodyDto(username, downloadName, progress, correlationId)
        };
    }

    /// <summary>
    /// Represents a file being scanned by Kavita for processing and grouping
    /// </summary>
    /// <remarks>Determinate only when <paramref name="current"/> and <paramref name="total"/> are known</remarks>
    /// <param name="folderPath"></param>
    /// <param name="libraryId"></param>
    /// <param name="libraryName"></param>
    /// <param name="eventType"></param>
    /// <param name="code">Which scan step this belongs to, see <see cref="MessageEventCode"/></param>
    /// <param name="current">1-based position within the step</param>
    /// <param name="total">Items in the step</param>
    /// <returns></returns>
    public static SignalRMessageDto FileScanProgressEvent(string folderPath, int libraryId, string libraryName, string eventType,
        string? code = null, int? current = null, int? total = null)
    {
        var hasProgress = current.HasValue && total is > 0;

        return new SignalRMessageDto()
        {
            Name = FileScanProgress,
            Priority = MessageEventPriority.Activity,
            Code = code,
            Title = $"Scanning {libraryName}",
            SubTitle = folderPath,
            EventType = eventType,
            Progress = hasProgress ? ProgressType.Determinate : ProgressType.Indeterminate,
            Body = new FileScanProgressEventBodyDto(libraryId, libraryName, current, total,
                hasProgress ? Math.Clamp(current!.Value / (float) total!.Value, 0f, 1f) : null)
        };
    }

    /// <summary>
    /// Represents a file being scanned by Kavita for processing and grouping
    /// </summary>
    /// <remarks>Does not have progress as it's unknown how many files there are. Instead, sends -1 to represent indeterminate</remarks>
    public static SignalRMessageDto SmartCollectionProgressEvent(string collectionName, string seriesName, int currentItems, int totalItems, string eventType)
    {
        var progress = totalItems <= 0 ? 0f : Math.Clamp(currentItems / (float)totalItems, 0f, 1f);

        return new SignalRMessageDto()
        {
            Name = SmartCollectionSync,
            Priority = MessageEventPriority.Activity,
            Title = $"Synchronizing {collectionName}",
            SubTitle = seriesName,
            EventType = eventType,
            Progress = ProgressType.Determinate,
            Body = new SmartCollectionProgressEventBodyDto(collectionName, progress, DateTime.Now)
        };
    }

    /// <summary>
    /// This informs the UI with details about what is being processed by the Scanner
    /// </summary>
    /// <param name="libraryId"></param>
    /// <param name="libraryName"></param>
    /// <param name="eventType"></param>
    /// <param name="seriesName"></param>
    /// <param name="leftToProcess"></param>
    /// <param name="totalToProcess"></param>
    /// <param name="seriesScan">Set when the job is a ScanSeries</param>
    /// <returns></returns>
    public static SignalRMessageDto LibraryScanProgressEvent(int libraryId, string libraryName, string eventType,
        string seriesName = "", int? leftToProcess = null, int? totalToProcess = null, SeriesScanTargetDto? seriesScan = null)
    {
        var hasProgress = totalToProcess.HasValue && leftToProcess.HasValue;
        var progress = hasProgress ? (totalToProcess - leftToProcess) / (float) totalToProcess!.Value : null;

        return new SignalRMessageDto()
        {
            Name = ScanProgress,
            Priority = MessageEventPriority.Activity,
            Code = MessageEventCode.ScanProcessingSeries,
            Title = $"Processing {seriesName}",
            SubTitle = seriesName,
            EventType = eventType,
            Progress = hasProgress ?  ProgressType.Determinate : ProgressType.Indeterminate,
            Body = new LibraryScanProgressEventBodyDto(libraryId, progress, leftToProcess, totalToProcess)
            {
                SeriesName = seriesName,
                LibraryName = libraryName,
                SeriesScan = seriesScan,
            }
        };
    }

    /// <summary>
    /// Covers and word count of a library scan, sent once processing is done. Counts are series, progress is weighted by pages
    /// </summary>
    /// <remarks>This allows for better progress on Event Widget for last phase, whereas WordCount Analysis sends per-page 0-1 progress</remarks>
    public static SignalRMessageDto LibraryScanFinishingEvent(int libraryId, string libraryName, int seriesFinished, int seriesTotal,
        float progress)
    {
        return new SignalRMessageDto()
        {
            Name = ScanProgress,
            Priority = MessageEventPriority.Activity,
            Code = MessageEventCode.ScanFinishing,
            Title = "Finishing up",
            SubTitle = string.Empty,
            EventType = ProgressEventType.Updated,
            Progress = ProgressType.Determinate,
            Body = new LibraryScanProgressEventBodyDto(libraryId, progress, seriesTotal - seriesFinished, seriesTotal)
            {
                SeriesName = string.Empty,
                LibraryName = libraryName,
            }
        };
    }

    /// <summary>
    /// Closes the <see cref="ScanProgress"/> step of a library or series scan with what the scan changed
    /// </summary>
    public static SignalRMessageDto LibraryScanEndedEvent(LibraryScanEndedEventBodyDto summary, string seriesName = "")
    {
        return new SignalRMessageDto()
        {
            Name = ScanProgress,
            Priority = MessageEventPriority.Activity,
            Code = MessageEventCode.ScanProcessingSeries,
            Title = $"Processing {seriesName}",
            SubTitle = seriesName,
            EventType = ProgressEventType.Ended,
            // Must not be None: ActivityTracker skips None progress messages and the UI turns them into standalone entries
            Progress = ProgressType.Indeterminate,
            Body = summary
        };
    }

    public static SignalRMessageDto CoverUpdateEvent(int id, string entityType)
    {
        return new SignalRMessageDto()
        {
            Name = CoverUpdate,
            Priority = MessageEventPriority.Silent,
            Title = "Updating Cover",
            Progress = ProgressType.None,
            Body = new CoverUpdateEventBodyDto(id, entityType)
        };
    }

    public static SignalRMessageDto UserProgressUpdateEvent(int userId, int seriesId, int volumeId, int chapterId, int pagesRead)
    {
        return new SignalRMessageDto()
        {
            Name = UserProgressUpdate,
            Priority = MessageEventPriority.Silent,
            Title = "Updating User Progress",
            Progress = ProgressType.None,
            Body = new UserProgressUpdateEventBodyDto(userId, seriesId, volumeId, chapterId, pagesRead)
        };
    }

    public static SignalRMessageDto SiteThemeProgressEvent(string subtitle, string themeName, string eventType)
    {
        return new SignalRMessageDto()
        {
            Name = SiteThemeProgress,
            Priority = MessageEventPriority.Activity,
            Title = "Processing Site Theme",
            SubTitle = subtitle,
            EventType = eventType,
            Progress = ProgressType.Indeterminate,
            Body = new SiteThemeProgressEventBodyDto(themeName)
        };
    }

    /// <summary>
    /// Sends an event to the UI informing of a SiteTheme update and UI needs to refresh the content
    /// </summary>
    /// <param name="themeName"></param>
    /// <returns></returns>
    public static SignalRMessageDto SiteThemeUpdatedEvent(string themeName)
    {
        return new SignalRMessageDto()
        {
            Name = SiteThemeUpdated,
            Priority = MessageEventPriority.Silent,
            Title = "SiteTheme Update",
            Progress = ProgressType.None,
            Body = new SiteThemeUpdatedEventBodyDto(themeName)
        };
    }

    public static SignalRMessageDto BookThemeProgressEvent(string subtitle, string themeName, string eventType)
    {
        return new SignalRMessageDto()
        {
            Name = BookThemeProgress,
            Priority = MessageEventPriority.Activity,
            Title = "Scanning Book Theme",
            SubTitle = subtitle,
            EventType = eventType,
            Progress = ProgressType.Indeterminate,
            Body = new BookThemeProgressEventBodyDto(themeName)
        };
    }

    public static SignalRMessageDto UserUpdateEvent(int userId, string userName)
    {
        return new SignalRMessageDto()
        {
            Name = UserUpdate,
            Priority = MessageEventPriority.Silent,
            Title = "User Update",
            Progress = ProgressType.None,
            Body = new UserUpdateEventBodyDto(userId, userName)
        };
    }

    public static SignalRMessageDto ConvertMediaProgressEvent(float progress, string eventType, string subtitle = "",
        int? current = null, int? total = null)
    {
        return new SignalRMessageDto()
        {
            Name = ConvertMediaProgress,
            Priority = MessageEventPriority.Activity,
            Title = "Converting Media",
            SubTitle = subtitle,
            EventType = eventType,
            Progress = ProgressType.Determinate,
            Body = new ConvertMediaProgressEventBodyDto(progress, DateTime.Now, current, total)
        };
    }

    public static SignalRMessageDto ScrobblingKeyExpiredEvent(ScrobbleProvider provider)
    {
        return new SignalRMessageDto
        {
            Name = ScrobblingKeyExpired,
            Priority = MessageEventPriority.Action,
            Title = "Scrobbling Key Expired",
            SubTitle = provider + " expired. Please re-generate on User Account page.",
            Progress = ProgressType.None,
            EventType = ProgressEventType.Single,
            Body = new ScrobblingKeyExpiredEventBodyDto(provider)
        };
    }

    public static SignalRMessageDto ScrobbleSyncCompletedEvent(int sentCount, int failedCount)
    {
        return new SignalRMessageDto
        {
            Name = ScrobbleSyncCompleted,
            Priority = MessageEventPriority.Action,
            Title = "Scrobbling finished",
            SubTitle = $"{sentCount} sent, {failedCount} failed",
            Progress = ProgressType.None,
            EventType = ProgressEventType.Single,
            Body = new ScrobbleSyncCompletedEventBodyDto(sentCount, failedCount)
        };
    }

    public static SignalRMessageDto PersonMergedEvent(Entities.Person.Person dst, Entities.Person.Person src)
    {
        return new SignalRMessageDto()
        {
            Name = PersonMerged,
            Priority = MessageEventPriority.Silent,
            Body = new PersonMergedEventBodyDto(src.Id, dst.Name)
        };
    }

    public static SignalRMessageDto ExternalMatchRateLimitErrorEvent(int seriesId, string seriesName)
    {
        return new SignalRMessageDto()
        {
            Name = ExternalMatchRateLimitError,
            Priority = MessageEventPriority.Error,
            Body = new ExternalMatchRateLimitErrorEventBodyDto(seriesId, seriesName)
        };
    }

    public static SignalRMessageDto AnnotationUpdateEvent(AnnotationDto dto)
    {
        return new SignalRMessageDto()
        {
            Name = AnnotationUpdate,
            Priority = MessageEventPriority.Silent,
            Body = new AnnotationUpdateEventBodyDto(dto)
        };
    }

    public static SignalRMessageDto ReadingSessionUpdateEvent(int userId, int sessionId)
    {
        return new SignalRMessageDto()
        {
            Name = ReadingSessionUpdate,
            Priority = MessageEventPriority.Silent,
            Body = new ReadingSessionUpdateEventBodyDto(userId, sessionId)
        };
    }

    public static SignalRMessageDto ReadingSessionCloseEvent(int userId, int sessionId)
    {
        return new SignalRMessageDto()
        {
            Name = ReadingSessionClose,
            Priority = MessageEventPriority.Silent,
            Body = new ReadingSessionCloseEventBodyDto(userId, sessionId)
        };
    }

    public static SignalRMessageDto AuthKeyUpdatedEvent(AuthKeyDto authKey)
    {
        return new SignalRMessageDto
        {
            Name = AuthKeyUpdate,
            Priority = MessageEventPriority.Silent,
            Body = new AuthKeyUpdatedEventBodyDto(authKey)
        };
    }

    public static SignalRMessageDto AuthKeyDeletedEvent(int id)
    {
        return new SignalRMessageDto
        {
            Name = AuthKeyDeleted,
            Priority = MessageEventPriority.Silent,
            Body = new AuthKeyDeletedEventBodyDto(id)
        };
    }

    public static SignalRMessageDto ReadingListUpdatedEvent(int id)
    {
        return new SignalRMessageDto
        {
            Name = ReadingListUpdated,
            Priority = MessageEventPriority.Silent,
            Body = new ReadingListUpdatedEventBodyDto(id)
        };
    }

    public static SignalRMessageDto SeriesUpdatedEvent(int seriesId)
    {
        return new SignalRMessageDto
        {
            Name = SeriesUpdated,
            Priority = MessageEventPriority.Silent,
            Body = new SeriesUpdatedEventBodyDto(seriesId)
        };
    }

    public static SignalRMessageDto ScrobbleProviderUpdatedEvent(ScrobbleProvider provider)
    {
        return new SignalRMessageDto
        {
            Name = ScrobbleProviderUpdated,
            Priority = MessageEventPriority.Silent,
            Body = new ScrobbleProviderUpdatedEventBodyDto(provider)
        };
    }

    public static SignalRMessageDto LicenseInfoUpdateEvent()
    {
        return new SignalRMessageDto
        {
            Name = LicenseInfoUpdate,
            Priority = MessageEventPriority.Silent,
        };
    }

    public static SignalRMessageDto ExternalMetadataUpdateEvent(int seriesId)
    {
        return new SignalRMessageDto
        {
            Name = ExternalMetadataUpdate,
            Priority = MessageEventPriority.Silent,
            Body = new ExternalMetadataUpdateEventBodyDto(seriesId)
        };
    }

    public static SignalRMessageDto ReRunMappingsProgressEvent(string progressEventType, float progress)
    {
        return new SignalRMessageDto()
        {
            Name = RerunMetadataMappingsProgress,
            Priority = MessageEventPriority.Activity,
            Title = "Rerun Metadata Mappings",
            Progress = ProgressType.Determinate,
            EventType = progressEventType,
            Body = new ReRunMappingsProgressEventBodyDto(progress)
        };
    }
}
