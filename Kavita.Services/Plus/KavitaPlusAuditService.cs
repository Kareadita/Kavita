using System;
using System.Collections.Generic;
using System.Linq;
using System.Linq.Expressions;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Kavita.API.Database;
using Kavita.API.OpenTelemetry;
using Kavita.API.Services.Plus;
using Kavita.Database.Extensions;
using Kavita.Models.DTOs.KavitaPlus;
using Kavita.Models.DTOs.KavitaPlus.Audit;
using Kavita.Models.Entities.Enums.Audit;
using Kavita.Models.Entities.History;
using Kavita.Models.Entities.Scrobble;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Kavita.Services.Plus;

public class KavitaPlusAuditService(IUnitOfWork unitOfWork, ILogger<KavitaPlusAuditService> logger, IKavitaPlusMetrics kavitaPlusMetrics)
    : IKavitaPlusAuditService
{
    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = false };
    private const int RetentionDays = 90;
    // 24h before we log the audit log again
    private const int TemperedLoggingCoolDownHours = 24;

    public async Task LogAsync(KavitaPlusAuditCategory category,
        KavitaPlusEventType eventType,
        AuditStatus status,
        AuditSubjectType subjectType = AuditSubjectType.Global,
        int? seriesId = null,
        int? subjectId = null,
        object? payload = null,
        string? error = null,
        int? userId = null,
        ScrobbleError? scrobbleError = null,
        CancellationToken ct = default)
    {
        kavitaPlusMetrics.EventLogged(eventType, status);

        try
        {
            if (payload != null && KavitaPlusAuditPayloads.TypesFor(eventType)?.Contains(payload.GetType()) != true)
            {
                logger.LogWarning("[Kavita+ Audit] {PayloadType} is not mapped for {EventType} in KavitaPlusAuditPayloads, so the debug export won't scrub it",
                    payload.GetType().Name, eventType);
            }

            var entry = new KavitaPlusAuditLog
            {
                CreatedUtc = DateTime.UtcNow,
                Category = category,
                EventType = eventType,
                Status = status,
                SubjectType = subjectType,
                SeriesId = seriesId,
                SubjectId = subjectId,
                Payload = payload != null ? JsonSerializer.Serialize(payload, JsonOptions) : null,
                ErrorMessage = error,
                UserId = userId,
                ScrobbleError = scrobbleError
            };
            unitOfWork.KavitaPlusAuditRepository.Add(entry);
            await unitOfWork.CommitAsync(ct);
        }
        catch (Exception ex)
        {
            // Audit failures must never surface to callers
            logger.LogWarning(ex, "[Kavita+ Audit] Failed to write audit entry {EventType}", eventType);
        }
    }

    public async Task LogTemperedAsync(Expression<Func<KavitaPlusAuditLog, bool>> idSelector, KavitaPlusAuditCategory category, KavitaPlusEventType eventType,
        AuditStatus status, AuditSubjectType subjectType = AuditSubjectType.Global, int? seriesId = null,
        int? subjectId = null, object? payload = null, string? error = null, int? userId = null,
        CancellationToken ct = default)
    {
        var timeStart = DateTime.UtcNow.AddHours(-1 * TemperedLoggingCoolDownHours);

        var hasAlreadyLogged = await unitOfWork.DataContext.KavitaPlusAuditLogs
            .Where(al => al.CreatedUtc > timeStart && al.Category == category && al.EventType == eventType && al.Status == status && al.SubjectType == subjectType)
            .Where(idSelector)
            .WhereIf(!string.IsNullOrEmpty(error), al => al.ErrorMessage == error)
            .AnyAsync(ct);

        if (hasAlreadyLogged)
        {
            logger.LogTrace("Skipping logging {Category} - {EventType} - {Status} - {SubjectType} for as a matching event was found.",
                category, eventType, status, subjectType);
            return;
        }

        await LogAsync(category, eventType, status, subjectType, seriesId, subjectId, payload, error, userId, ct: ct);
    }

    public Task LogMatchAsync(KavitaPlusEventType type, int seriesId, object payload,
        AuditStatus status = AuditStatus.Success, string? error = null, CancellationToken ct = default) =>
        LogAsync(KavitaPlusAuditCategory.Match, type, status,
            AuditSubjectType.Series, seriesId: seriesId, payload: payload, error: error, ct: ct);

    public Task LogMetadataAsync(int seriesId, IList<MetadataFieldChangeDto> changes, CancellationToken ct = default) =>
        LogAsync(KavitaPlusAuditCategory.Metadata, KavitaPlusEventType.MetadataUpdated, AuditStatus.Success,
            AuditSubjectType.Series, seriesId: seriesId, payload: new AuditLogMetadataChangesParamsDto { Changes = changes }, ct: ct);

    public Task LogChapterMetadataAsync(int chapterId, int seriesId, IList<MetadataFieldChangeDto> changes,
        CancellationToken ct = default) =>
        LogAsync(KavitaPlusAuditCategory.Metadata, KavitaPlusEventType.ChapterMetadataUpdated, AuditStatus.Success,
            AuditSubjectType.Chapter, seriesId: seriesId, subjectId: chapterId, payload: new AuditLogMetadataChangesParamsDto { Changes = changes }, ct: ct);

    public Task LogPersonAsync(KavitaPlusEventType type, int personId, object payload,
        AuditStatus status = AuditStatus.Success, CancellationToken ct = default) =>
        LogAsync(KavitaPlusAuditCategory.Metadata, type, status,
            AuditSubjectType.Person, subjectId: personId, payload: payload, ct: ct);

    public Task LogCollectionAsync(KavitaPlusEventType type, int collectionId, object payload,
        AuditStatus status = AuditStatus.Success, int? userId = null, CancellationToken ct = default) =>
        LogAsync(KavitaPlusAuditCategory.Sync, type, status,
            AuditSubjectType.Collection, subjectId: collectionId, payload: payload, userId: userId, ct: ct);

    public Task LogScrobbleAsync(KavitaPlusEventType type, int seriesId, AuditLogScrobbleParamsDto details,
        AuditStatus status, string? error = null, int? userId = null, ScrobbleError? scrobbleError = null,
        CancellationToken ct = default) =>
        LogAsync(KavitaPlusAuditCategory.Scrobble, type, status,
            AuditSubjectType.Series, seriesId: seriesId, payload: details, error: error, userId: userId, scrobbleError: scrobbleError, ct: ct);

    public Task LogChapterScrobbleAsync(KavitaPlusEventType type, int seriesId, int chapterId,
        AuditLogScrobbleParamsDto details,
        AuditStatus status, string? error = null, int? userId = null, ScrobbleError? scrobbleError = null,
        CancellationToken ct = default) =>
        LogAsync(KavitaPlusAuditCategory.Scrobble, type, status,
            AuditSubjectType.Chapter, seriesId: seriesId, subjectId: chapterId, payload: details, error: error, userId: userId, scrobbleError: scrobbleError, ct: ct);

    public async Task PurgeOldLogsAsync(CancellationToken ct = default)
    {
        var cutoff = DateTime.UtcNow.AddDays(-RetentionDays);
        await unitOfWork.KavitaPlusAuditRepository.DeleteOlderThanAsync(cutoff, ct);
        logger.LogInformation("[Kavita+ Audit] Purged audit logs older than {Cutoff:yyyy-MM-dd}", cutoff);
    }
}
