using Kavita.API.Repositories;
using Kavita.Database.Extensions;
using Kavita.Models.DTOs.Progress;
using Kavita.Models.Mappers;
using Microsoft.EntityFrameworkCore;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace Kavita.Database.Repositories;


public class ReadingSessionRepository(DataContext context) : IReadingSessionRepository
{
    public async Task<Dictionary<int, DateTime>> GetLastReadByChapterAsync(int seriesId, int userId, CancellationToken ct = default)
    {
        return await context.AppUserReadingSessionActivityData
            .Where(a => a.SeriesId == seriesId && a.ReadingSession.AppUserId == userId)
            .GroupBy(a => a.ChapterId)
            .Select(g => new { ChapterId = g.Key, LastReadUtc = g.Max(a => a.EndTimeUtc ?? a.StartTimeUtc) })
            .ToDictionaryAsync(r => r.ChapterId, r => r.LastReadUtc, ct);
    }

    public async Task<IList<ReadingSessionDto>> GetAllReadingSessionAsync(bool isActiveOnly = true,
        CancellationToken ct = default)
    {
        var query = context.AppUserReadingSession
            .WhereIf(isActiveOnly, s => s.IsActive);

        return await query
            .Select(ReadingMapper.ToSessionDtoExpression())
            .ToListAsync(ct);
    }
}
