using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Kavita.Models.DTOs.JumpBar;
using Microsoft.EntityFrameworkCore;

namespace Kavita.Database.Extensions;

public static class JumpKeyExtensions
{
    private const string NotALetter = "#";
    private const string NoDate = "?";

    /// <summary>
    /// Counts the names per first letter, for a list sorted by <c>name.ToLower()</c>. Anything but a letter counts as "#"
    /// </summary>
    /// <param name="names">The names the list is sorted by. Their order here does not matter</param>
    /// <param name="limit">Counts only the first results, as <see cref="Filters.FilterQueryBuilder.ApplyLimit{T}"/> does. 0 is no limit</param>
    /// <returns>Letters in the order they first appear in the list</returns>
    public static async Task<List<JumpKeyDto>> ToJumpKeysAsync(this IQueryable<string> names, bool isAscending, int limit,
        CancellationToken ct = default)
    {
        var groups = await names
            .GroupBy(name => name.ToLower().Substring(0, 1))
            .Select(g => new { FirstCharacter = g.Key, Count = g.Count() })
            .OrderByDirection(g => g.FirstCharacter, isAscending)
            .ToListAsync(ct);

        // SQLite lowercases ASCII only, so "Élan" and "élan" arrive as two groups with others between them
        return ToJumpKeys(groups.Select(g => new KeyCount(ToTitle(g.FirstCharacter), g.Count)), limit);
    }

    /// <summary>
    /// Counts the dates per year, for a list sorted by date. A missing date counts as "?"
    /// </summary>
    /// <param name="dates">The dates the list is sorted by. Their order here does not matter</param>
    /// <param name="limit">Counts only the first results, as <see cref="Filters.FilterQueryBuilder.ApplyLimit{T}"/> does. 0 is no limit</param>
    /// <returns>Years in the order they appear in the list</returns>
    public static async Task<List<JumpKeyDto>> ToJumpKeysAsync(this IQueryable<DateTime> dates, bool isAscending, int limit,
        CancellationToken ct = default)
    {
        var groups = await dates
            .GroupBy(date => date.Year)
            .Select(g => new { Year = g.Key, Count = g.Count() })
            .OrderByDirection(g => g.Year, isAscending)
            .ToListAsync(ct);

        return ToJumpKeys(groups.Select(g => new KeyCount(ToTitle(g.Year), g.Count)), limit);
    }

    private static List<JumpKeyDto> ToJumpKeys(IEnumerable<KeyCount> counts, int limit)
    {
        var keys = new List<JumpKeyDto>();
        var keysByTitle = new Dictionary<string, JumpKeyDto>();
        var position = 0;

        foreach (var (title, count) in counts)
        {
            var size = limit <= 0 ? count : Math.Min(count, limit - position);
            if (size <= 0) break;

            if (!keysByTitle.TryGetValue(title, out var key))
            {
                key = new JumpKeyDto { Key = title, Title = title, StartIndex = position };
                keysByTitle.Add(title, key);
                keys.Add(key);
            }

            key.Size += size;
            position += size;
        }

        return keys;
    }

    private static string ToTitle(string firstCharacter)
    {
        return firstCharacter.Length > 0 && char.IsLetter(firstCharacter, 0) ? firstCharacter.ToUpperInvariant() : NotALetter;
    }

    private static string ToTitle(int year)
    {
        return year == DateTime.MinValue.Year ? NoDate : year.ToString(CultureInfo.InvariantCulture);
    }

    private readonly record struct KeyCount(string Title, int Count);
}
