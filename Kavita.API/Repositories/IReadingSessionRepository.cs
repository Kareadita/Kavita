using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Kavita.Models.DTOs.Progress;

namespace Kavita.API.Repositories;

public interface IReadingSessionRepository
{
    Task<IList<ReadingSessionDto>> GetAllReadingSessionAsync(bool isActiveOnly = true, CancellationToken ct = default);
    /// <summary>
    /// When the user last read each chapter of the series, from their reading sessions. Mark as read without a session leaves no entry
    /// </summary>
    Task<Dictionary<int, DateTime>> GetLastReadByChapterAsync(int seriesId, int userId, CancellationToken ct = default);
}
