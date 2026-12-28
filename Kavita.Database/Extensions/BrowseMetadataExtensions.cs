using System.Linq;
using Kavita.Models.DTOs.Metadata.Browse;
using Kavita.Models.Metadata;
using Microsoft.EntityFrameworkCore;

namespace Kavita.Database.Extensions;

/// <summary>
/// What Browse Genres and Browse Tags share
/// </summary>
internal static class BrowseMetadataExtensions
{
    /// <summary>
    /// Adds how often each row's id is in the two lists of links, in the order the request asks for
    /// </summary>
    /// <param name="onlyLinked">Leave out rows that are in neither list</param>
    public static IQueryable<BrowseRow> WithCounts(this IQueryable<BrowseRow> rows, IQueryable<int> seriesLinks, IQueryable<int> chapterLinks,
        bool onlyLinked, BrowseMetadataRequestDto request)
    {
        // One grouped query for all rows. A Count() per row takes seconds on a large library
        var counted = rows
            .LeftJoin(CountEach(seriesLinks), row => row.Id, count => count.Id,
                (row, count) => new {row.Id, row.Title, SeriesCount = (int?) count!.Count ?? 0})
            .LeftJoin(CountEach(chapterLinks), row => row.Id, count => count.Id,
                (row, count) => new BrowseRow
                {
                    Id = row.Id, Title = row.Title, SeriesCount = row.SeriesCount, ChapterCount = (int?) count!.Count ?? 0,
                })
            .WhereIf(onlyLinked, row => row.SeriesCount > 0 || row.ChapterCount > 0);

        var sorted = request.SortBy switch
        {
            BrowseMetadataSort.SeriesCount => counted.OrderByDirection(row => row.SeriesCount, request.IsAscending).ThenBy(row => row.Title.ToUpper()),
            BrowseMetadataSort.ChapterCount => counted.OrderByDirection(row => row.ChapterCount, request.IsAscending).ThenBy(row => row.Title.ToUpper()),
            _ => counted.OrderByDirection(row => row.Title.ToUpper(), request.IsAscending),
        };

        return sorted.ThenBy(row => row.Id);
    }

    public static IQueryable<BrowseRow> WhereNameContains(this IQueryable<BrowseRow> rows, string? name)
    {
        if (string.IsNullOrWhiteSpace(name)) return rows;

        var escaped = name.Trim().Replace(@"\", @"\\").Replace("%", @"\%").Replace("_", @"\_");
        return rows.Where(row => EF.Functions.Like(row.Title, $"%{escaped}%", @"\"));
    }

    private static IQueryable<LinkCount> CountEach(IQueryable<int> ids)
    {
        return ids.GroupBy(id => id).Select(group => new LinkCount {Id = group.Key, Count = group.Count()});
    }

    private sealed class LinkCount
    {
        public int Id { get; init; }
        public int Count { get; init; }
    }
}
