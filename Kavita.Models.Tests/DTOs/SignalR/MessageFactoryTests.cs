using System.Text.Json;
using Kavita.Models.DTOs.SignalR;
using Kavita.Models.DTOs.SignalR.Bodies;
using Kavita.Models.DTOs.Update;
using Kavita.Models.Entities.Enums;

namespace Kavita.Models.Tests.DTOs.SignalR;

public class MessageFactoryTests
{
    // Same shape SignalR's JSON hub protocol writes: camelCase, enums as numbers, NaN rejected
    private static readonly JsonSerializerOptions HubJson = new(JsonSerializerDefaults.Web);

    private static JsonElement Serialize(SignalRMessageDto message) =>
        JsonSerializer.SerializeToElement(message, HubJson);

    public static TheoryData<SignalRMessageDto, MessageEventPriority> PriorityCases => new()
    {
        { MessageFactory.FileScanProgressEvent("M:/Manga/One Piece", 1, "Manga", ProgressEventType.Updated), MessageEventPriority.Activity },
        { MessageFactory.LibraryScanProgressEvent(1, "Manga", ProgressEventType.Updated, "One Piece", 138, 180), MessageEventPriority.Activity },
        { MessageFactory.BackupDatabaseProgressEvent(0.5f), MessageEventPriority.Activity },
        { MessageFactory.ErrorEvent("Comics scan aborted", "Some root folders are empty"), MessageEventPriority.Error },
        { MessageFactory.ExternalMatchRateLimitErrorEvent(1, "Vinland Saga"), MessageEventPriority.Error },
        { MessageFactory.InfoEvent("Scan library task delayed", "Rescheduled"), MessageEventPriority.Info },
        { MessageFactory.ScrobblingKeyExpiredEvent(ScrobbleProvider.AniList), MessageEventPriority.Action },
        { MessageFactory.FilesOutsideFolderEvent(1, 2, "One Piece"), MessageEventPriority.Action },
        { MessageFactory.ScanSeriesFolderMissingEvent(1, 2, "One Piece"), MessageEventPriority.Action },
        { MessageFactory.ImageMigrationSummaryEvent(1, 0, 0, 0, 0), MessageEventPriority.Info },
        { MessageFactory.ScrobbleSyncCompletedEvent(24, 3), MessageEventPriority.Action },
        { MessageFactory.SeriesAddedEvent(1, "One Piece", 1), MessageEventPriority.Silent },
        { MessageFactory.LibraryModifiedEvent(1, "update"), MessageEventPriority.Silent },
        { MessageFactory.ScanRescheduledEvent([]), MessageEventPriority.Silent },
    };

    [Theory]
    [MemberData(nameof(PriorityCases))]
    public void Factory_SetsPriority(SignalRMessageDto message, MessageEventPriority expected)
    {
        Assert.Equal(expected, message.Priority);
    }

    [Fact]
    public void Serialize_WritesPriorityAsNumber_AndEventTimeUtc()
    {
        var json = Serialize(MessageFactory.FileScanProgressEvent("M:/Manga/One Piece", 1, "Manga", ProgressEventType.Started));

        Assert.Equal(JsonValueKind.Number, json.GetProperty("priority").ValueKind);
        Assert.Equal((int) MessageEventPriority.Activity, json.GetProperty("priority").GetInt32());

        var eventTime = json.GetProperty("eventTimeUtc").GetDateTime();
        Assert.Equal(DateTimeKind.Utc, eventTime.Kind);
        Assert.InRange(eventTime, DateTime.UtcNow.AddMinutes(-1), DateTime.UtcNow.AddMinutes(1));
    }

    [Fact]
    public void Serialize_KeepsExistingEnvelopeFields()
    {
        var json = Serialize(MessageFactory.FileScanProgressEvent("M:/Manga/One Piece", 1, "Manga", ProgressEventType.Started));

        Assert.Equal("FileScanProgress", json.GetProperty("name").GetString());
        Assert.Equal("Scanning Manga", json.GetProperty("title").GetString());
        Assert.Equal("M:/Manga/One Piece", json.GetProperty("subTitle").GetString());
        Assert.Equal("started", json.GetProperty("eventType").GetString());
        Assert.Equal("indeterminate", json.GetProperty("progress").GetString());
    }

    public static TheoryData<SignalRMessageDto> SingleCases => new()
    {
        MessageFactory.InfoEvent("Scan library task delayed", "Rescheduled"),
        MessageFactory.ErrorEvent("Comics scan aborted", "Some root folders are empty"),
        MessageFactory.WordCountFailedEvent(2, 42, "Frieren", "B:/Frieren/Frieren v01.epub"),
        MessageFactory.UpdateVersionEvent(new UpdateNotificationDto
        {
            CurrentVersion = "0.9.1.0",
            UpdateVersion = "0.9.2.0",
            UpdateBody = string.Empty,
            UpdateTitle = "v0.9.2",
            UpdateUrl = string.Empty,
            PublishDate = string.Empty,
        }),
    };

    [Theory]
    [MemberData(nameof(SingleCases))]
    public void OneOffEvents_SerializeAsSingle(SignalRMessageDto message)
    {
        Assert.Equal("single", Serialize(message).GetProperty("eventType").GetString());
    }

    [Fact]
    public void LibraryScanProgress_NoneLeft_IsComplete()
    {
        var json = Serialize(MessageFactory.LibraryScanProgressEvent(1, "Manga", ProgressEventType.Updated, string.Empty, 0, 28));

        Assert.Equal("updated", json.GetProperty("eventType").GetString());
        Assert.Equal(1f, json.GetProperty("body").GetProperty("progress").GetSingle());
    }

    [Fact]
    public void SmartCollectionProgress_ZeroTotal_IsZeroAndSerializes()
    {
        var message = MessageFactory.SmartCollectionProgressEvent("Seasonal", string.Empty, 0, 0, ProgressEventType.Started);

        var json = Serialize(message);

        Assert.Equal(0f, json.GetProperty("body").GetProperty("progress").GetSingle());
    }

    [Theory]
    [InlineData(18, 40, 0.45f)]
    [InlineData(40, 40, 1f)]
    [InlineData(45, 40, 1f)]
    public void SmartCollectionProgress_IsRatioClampedToOne(int current, int total, float expected)
    {
        var json = Serialize(MessageFactory.SmartCollectionProgressEvent("Seasonal", "Frieren", current, total, ProgressEventType.Updated));

        Assert.Equal(expected, json.GetProperty("body").GetProperty("progress").GetSingle(), 3);
    }

    [Fact]
    public void FileScanProgress_WithCounts_IsDeterminate()
    {
        var json = Serialize(MessageFactory.FileScanProgressEvent("M:/Half & Half", 1, "Manga", ProgressEventType.Updated,
            MessageEventCode.ScanListingFolders, 812, 1496));
        var body = json.GetProperty("body");

        Assert.Equal("determinate", json.GetProperty("progress").GetString());
        Assert.Equal("scan-listing-folders", json.GetProperty("code").GetString());
        Assert.Equal(812, body.GetProperty("current").GetInt32());
        Assert.Equal(1496, body.GetProperty("total").GetInt32());
        Assert.Equal(812 / 1496f, body.GetProperty("progress").GetSingle(), 4);
    }

    [Fact]
    public void FileScanProgress_WithoutCounts_StaysIndeterminate()
    {
        var json = Serialize(MessageFactory.FileScanProgressEvent("File Scan Starting", 1, "Manga", ProgressEventType.Started));

        Assert.Equal("indeterminate", json.GetProperty("progress").GetString());
        Assert.Equal(JsonValueKind.Null, json.GetProperty("body").GetProperty("progress").ValueKind);
        Assert.Equal(JsonValueKind.Null, json.GetProperty("code").ValueKind);
    }

    [Fact]
    public void LibraryScanProgress_HasProcessingSeriesCode()
    {
        var message = MessageFactory.LibraryScanProgressEvent(1, "Manga", ProgressEventType.Updated, "One Piece", 27, 28);

        Assert.Equal(MessageEventCode.ScanProcessingSeries, message.Code);
    }

    [Fact]
    public void LibraryModified_BodyUsesLibraryId()
    {
        var body = Serialize(MessageFactory.LibraryModifiedEvent(7, "delete")).GetProperty("body");

        Assert.Equal(7, body.GetProperty("libraryId").GetInt32());
        Assert.False(body.TryGetProperty("librayId", out _));
    }

    [Fact]
    public void ScanProgressEvents_CarryLibraryId()
    {
        var fileScan = Serialize(MessageFactory.FileScanProgressEvent("M:/One Piece", 4, "Manga", ProgressEventType.Updated)).GetProperty("body");
        var libraryScan = Serialize(MessageFactory.LibraryScanProgressEvent(4, "Manga", ProgressEventType.Updated, "One Piece", 1, 2)).GetProperty("body");

        Assert.Equal(4, fileScan.GetProperty("libraryId").GetInt32());
        Assert.Equal("Manga", fileScan.GetProperty("libraryName").GetString());
        Assert.Equal(4, libraryScan.GetProperty("libraryId").GetInt32());
    }

    [Fact]
    public void LibraryScanProgress_SeriesScan_SerializesForTheWidget()
    {
        var seriesScan = Serialize(MessageFactory.LibraryScanProgressEvent(4, "Manga", ProgressEventType.Updated, "One Piece", 1, 1,
            new SeriesScanTargetDto(21, "One Piece"))).GetProperty("body").GetProperty("seriesScan");
        var libraryScan = Serialize(MessageFactory.LibraryScanProgressEvent(4, "Manga", ProgressEventType.Updated, "One Piece", 1, 2))
            .GetProperty("body").GetProperty("seriesScan");

        Assert.Equal(21, seriesScan.GetProperty("seriesId").GetInt32());
        Assert.Equal("One Piece", seriesScan.GetProperty("seriesName").GetString());
        Assert.Equal(JsonValueKind.Null, libraryScan.ValueKind);
    }


    [Fact]
    public void LibraryScanEnded_IsATrackedScanProgressEnded()
    {
        var message = MessageFactory.LibraryScanEndedEvent(new LibraryScanEndedEventBodyDto(4, "Manga",
            1, 0, 0, 12, 3, 1, 2,
            1, [], true, [], ScanOutcome.Completed));
        var json = Serialize(message);

        Assert.Equal(MessageFactory.LibraryScanProgressEvent(4, "Manga", ProgressEventType.Updated).Name, message.Name);
        Assert.Equal("ended", json.GetProperty("eventType").GetString());
        Assert.Equal(ProgressType.Indeterminate, message.Progress);
        Assert.Equal(12, json.GetProperty("body").GetProperty("chaptersAdded").GetInt32());
    }

    [Fact]
    public void CodedError_HasTypedBodyFields_AndKeepsFallbackText()
    {
        var message = MessageFactory.WordCountFailedEvent(2, 42, "Frieren", "B:/Frieren/Frieren v01.epub");

        var json = Serialize(message);
        var body = json.GetProperty("body");

        Assert.Equal(MessageFactory.Error, message.Name);
        Assert.Equal(MessageEventPriority.Error, message.Priority);
        Assert.Equal("word-count-failed", json.GetProperty("code").GetString());
        Assert.Equal("There was an issue counting words on an epub", json.GetProperty("title").GetString());
        Assert.Equal("Frieren - B:/Frieren/Frieren v01.epub", json.GetProperty("subTitle").GetString());
        Assert.Equal("Error", body.GetProperty("name").GetString());
        Assert.Equal("There was an issue counting words on an epub", body.GetProperty("title").GetString());
        Assert.Equal(2, body.GetProperty("libraryId").GetInt32());
        Assert.Equal(42, body.GetProperty("seriesId").GetInt32());
        Assert.Equal("Frieren", body.GetProperty("seriesName").GetString());
        Assert.Equal("B:/Frieren/Frieren v01.epub", body.GetProperty("filePath").GetString());
        Assert.False(body.TryGetProperty("params", out _));
    }

    [Fact]
    public void RootFoldersInaccessible_SendsFoldersAsArray()
    {
        var message = MessageFactory.RootFoldersInaccessibleEvent(1, "Manga", ["M:/", "N:/"]);
        var body = Serialize(message).GetProperty("body");

        Assert.Equal("M:/, N:/", message.SubTitle);
        Assert.Equal(JsonValueKind.Array, body.GetProperty("folders").ValueKind);
        Assert.Equal(2, body.GetProperty("folders").GetArrayLength());
    }

    [Fact]
    public void RootFoldersUnreadable_SaysTheScanWasAborted()
    {
        var message = MessageFactory.RootFoldersUnreadableEvent(1, "Manga", ["M:/", "N:/"]);
        var body = Assert.IsType<RootFoldersUnreadableEventBodyDto>(message.Body);

        Assert.Equal(MessageEventCode.RootFoldersUnreadable, message.Code);
        Assert.Equal(MessageEventPriority.Error, message.Priority);
        Assert.Contains("aborted", message.Title);
        Assert.Equal("M:/, N:/", message.SubTitle);
        Assert.Equal(["M:/", "N:/"], body.Folders);
    }

    [Fact]
    public void InfoEvent_WithoutCode_IsUnchanged()
    {
        var json = Serialize(MessageFactory.InfoEvent("Scan library task delayed", "Rescheduled"));
        var body = json.GetProperty("body");

        Assert.Equal(JsonValueKind.Null, json.GetProperty("code").ValueKind);
        Assert.Equal("Info", body.GetProperty("name").GetString());
        Assert.Equal("Rescheduled", body.GetProperty("subTitle").GetString());
    }

    [Fact]
    public void ScanSeriesDelayed_CarriesScheduleAndIds()
    {
        var runAt = new DateTime(2026, 10, 1, 21, 0, 0, DateTimeKind.Utc);

        var message = MessageFactory.ScanSeriesDelayedEvent(1, 42, "Frieren", runAt);
        var json = Serialize(message);
        var body = json.GetProperty("body");

        Assert.Equal(MessageFactory.Info, message.Name);
        Assert.Equal("scan-series-delayed", json.GetProperty("code").GetString());
        Assert.Equal(runAt, body.GetProperty("scheduledForUtc").GetDateTime());
        Assert.Equal(1, body.GetProperty("libraryId").GetInt32());
        Assert.Equal(42, body.GetProperty("seriesId").GetInt32());
        Assert.Equal("Frieren", body.GetProperty("seriesName").GetString());
    }

    [Fact]
    public void ScanRescheduled_CarriesScans()
    {
        var runAt = new DateTime(2026, 10, 9, 10, 31, 0, DateTimeKind.Utc);
        var scans = new List<ScheduledScanDto>
        {
            new() { JobId = "41", LibraryId = 3, RunAtUtc = runAt },
            new() { JobId = "44", LibraryId = 1, SeriesId = 812, RunAtUtc = runAt.AddHours(3) },
        };

        var message = MessageFactory.ScanRescheduledEvent(scans);
        var json = Serialize(message);
        var body = json.GetProperty("body").GetProperty("scans");

        Assert.Equal(MessageFactory.ScanRescheduled, message.Name);
        Assert.Equal(2, body.GetArrayLength());
        Assert.Equal("41", body[0].GetProperty("jobId").GetString());
        Assert.Equal(runAt, body[0].GetProperty("runAtUtc").GetDateTime());
        Assert.Equal(JsonValueKind.Null, body[0].GetProperty("seriesId").ValueKind);
        Assert.Equal(812, body[1].GetProperty("seriesId").GetInt32());
        Assert.DoesNotContain("Name", json.GetProperty("body").GetRawText(), StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void ScrobblingKeyExpired_BodyHasProvider()
    {
        var body = Serialize(MessageFactory.ScrobblingKeyExpiredEvent(ScrobbleProvider.AniList)).GetProperty("body");

        Assert.Equal((int) ScrobbleProvider.AniList, body.GetProperty("provider").GetInt32());
    }

    [Fact]
    public void ScrobbleSyncCompleted_BodyHasCounts()
    {
        var body = Serialize(MessageFactory.ScrobbleSyncCompletedEvent(24, 3)).GetProperty("body");

        Assert.Equal(24, body.GetProperty("sentCount").GetInt32());
        Assert.Equal(3, body.GetProperty("failedCount").GetInt32());
    }

    [Fact]
    public void SmartCollectionProgress_BodyHasCollectionName()
    {
        var body = Serialize(MessageFactory.SmartCollectionProgressEvent("Seasonal", "Frieren", 1, 4, ProgressEventType.Updated)).GetProperty("body");

        Assert.Equal("Seasonal", body.GetProperty("collectionName").GetString());
    }

    [Fact]
    public void UnreadableFoldersEvent_CapsFoldersAndKeepsTheCount()
    {
        var folders = Enumerable.Range(1, 12).Select(i => $"M:/Series {i}").ToList();

        var message = MessageFactory.UnreadableFoldersEvent(1, "Manga", folders);
        var body = Assert.IsType<UnreadableFoldersEventBodyDto>(message.Body);

        Assert.Equal(MessageEventCode.UnreadableFolders, message.Code);
        Assert.Equal(MessageEventPriority.Error, message.Priority);
        Assert.Equal(folders.Take(UnreadableFoldersEventBodyDto.MaxFolders), body.Folders);
        Assert.Equal(12, body.FolderCount);
    }
}
