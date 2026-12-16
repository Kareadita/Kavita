using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Kavita.Common.Constants;
using Kavita.Models.Constants;
using Kavita.Models.Entities;
using Microsoft.EntityFrameworkCore;

namespace Kavita.Database.Extensions;

public static class ChapterQueryExtensions
{
    public static IOrderedQueryable<Chapter> ApplyDefaultChapterOrdering(this IQueryable<Chapter> query)
    {
        return query
            .Include(c => c.Volume)
            .OrderBy(c =>
                // Priority 1: Regular volumes (not loose-leaf, not special)
                c.Volume.MinNumber == ParserConstants.LooseLeafVolumeNumber ||
                c.Volume.MinNumber == ParserConstants.SpecialVolumeNumber ? 1 : 0)
            .ThenBy(c =>
                // Priority 2: Loose leaf over specials
                c.Volume.MinNumber == ParserConstants.SpecialVolumeNumber ? 1 : 0)
            // Priority 3: Non-special chapters
            .ThenBy(c => c.IsSpecial ? 1 : 0)
            .ThenBy(c => c.Volume.MinNumber)
            .ThenBy(c => c.SortOrder)
            // Deterministic tiebreaker
            .ThenBy(c => c.Id);
    }

    /// <summary>
    /// Returns the positions in a series for the given chapters. Same ordering as <see cref="ApplyDefaultChapterOrdering"/>
    /// </summary>
    /// <remarks>Positions are 1 based!</remarks>
    public static async Task<Dictionary<int, int>> GetSeriesPositionsAsync(this IQueryable<Chapter> query,
        IEnumerable<int> chapterIds, CancellationToken ct = default)
    {
        var requestedIds = chapterIds.ToHashSet();
        if (requestedIds.Count == 0) return [];

        var requestedIdList = requestedIds.ToList();
        var seriesIds = await query
            .Where(c => EF.Parameter(requestedIdList).Contains(c.Id))
            .Select(c => c.Volume.SeriesId)
            .Distinct()
            .ToListAsync(ct);

        if (seriesIds.Count == 0) return [];

        return await RankSeriesPositionsAsync(query, [.. seriesIds], requestedIds, ct);
    }

    /// <summary>
    /// Returns the positions in their series for every chapter of the given series.
    /// Same ordering as <see cref="ApplyDefaultChapterOrdering"/>
    /// </summary>
    /// <remarks>Positions are 1 based!</remarks>
    public static async Task<Dictionary<int, int>> GetSeriesChapterPositionsAsync(this IQueryable<Chapter> query,
        IEnumerable<int> seriesIds, CancellationToken ct = default)
    {
        var ids = seriesIds.ToHashSet();
        if (ids.Count == 0) return new Dictionary<int, int>();

        return await RankSeriesPositionsAsync(query, ids, null, ct);
    }

    private static async Task<Dictionary<int, int>> RankSeriesPositionsAsync(IQueryable<Chapter> query,
        HashSet<int> seriesIds, HashSet<int>? requestedIds, CancellationToken ct)
    {
        // The order of chapters in a series is independent of the series
        // I.e. we may order chapters across series and then filter
        var seriesIdList = seriesIds.ToList();
        var orderedChapters = await query
            .Where(c => EF.Parameter(seriesIdList).Contains(c.Volume.SeriesId))
            .ApplyDefaultChapterOrdering()
            .Select(c => new { c.Id, c.Volume.SeriesId })
            .ToListAsync(ct);

        var chapterPositions = new Dictionary<int, int>(requestedIds?.Count ?? orderedChapters.Count);
        var processedSeriesPosition = new Dictionary<int, int>(seriesIds.Count);

        foreach (var chapter in orderedChapters)
        {
            var position = processedSeriesPosition.GetValueOrDefault(chapter.SeriesId) + 1;
            if (requestedIds == null || requestedIds.Contains(chapter.Id))
            {
                chapterPositions[chapter.Id] = position;
            }

            processedSeriesPosition[chapter.SeriesId] = position;
        }

        return chapterPositions;
    }
}
