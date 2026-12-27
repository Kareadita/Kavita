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
    private const string NoValue = "?";
    /// <summary>Fewer years than this split a list too roughly, so it gets months</summary>
    private const int MinYears = 8;

    /// <summary>Half stars</summary>
    internal static readonly float[] RatingSteps = [0, 0.5f, 1, 1.5f, 2, 2.5f, 3, 3.5f, 4, 4.5f, 5];
    /// <summary>Percent</summary>
    internal static readonly float[] ExternalRatingSteps = [0, 10, 20, 30, 40, 50, 60, 70, 80, 90];
    internal static readonly float[] CountSteps = [0, 1, 2, 5, 10, 20, 50, 100, 200, 500, 1_000, 2_000, 5_000];
    internal static readonly float[] WordSteps =
        [0, 1_000, 5_000, 10_000, 25_000, 50_000, 75_000, 100_000, 150_000, 200_000, 300_000, 500_000, 1_000_000];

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
        return ToJumpKeys(groups.Select(g => new KeyCount(ToTitle(g.FirstCharacter), g.Count)), JumpKeyKind.Letter, limit);
    }

    /// <summary>
    /// Counts the dates per year, or per month ("2024-04") when there are few years, for a list sorted by date.
    /// A missing date counts as "?"
    /// </summary>
    /// <param name="dates">The dates the list is sorted by. Their order here does not matter</param>
    /// <param name="limit">Counts only the first results, as <see cref="Filters.FilterQueryBuilder.ApplyLimit{T}"/> does. 0 is no limit</param>
    /// <param name="isMissingLast">The list ends with the missing dates in both directions, instead of sorting them as the earliest</param>
    /// <returns>Years or months in the order they appear in the list</returns>
    public static async Task<List<JumpKeyDto>> ToJumpKeysAsync(this IQueryable<DateTime?> dates, bool isAscending, int limit,
        bool isMissingLast = false, CancellationToken ct = default)
    {
        var groups = await dates
            .GroupBy(date => new { Year = (int?) date!.Value.Year, Month = (int?) date.Value.Month })
            .Select(g => new { g.Key.Year, g.Key.Month, Count = g.Count() })
            .ToListAsync(ct);

        var missing = groups.Where(g => g.Year is null || g.Year == DateTime.MinValue.Year).Sum(g => g.Count);
        var months = groups
            .Where(g => g.Year is not null && g.Year != DateTime.MinValue.Year)
            .OrderBy(g => g.Year)
            .ThenBy(g => g.Month)
            .ToList();

        var kind = months.Select(m => m.Year).Distinct().Count() >= MinYears ? JumpKeyKind.Year : JumpKeyKind.Month;
        var counts = months.Select(m => new KeyCount(kind == JumpKeyKind.Year ? $"{m.Year}" : $"{m.Year:D4}-{m.Month:D2}", m.Count));

        return ToJumpKeys(InListOrder(counts, missing, isAscending, isMissingLast), kind, limit);
    }

    /// <summary>
    /// Counts the years, for a list sorted by a year. 0 counts as "?"
    /// </summary>
    /// <param name="years">The years the list is sorted by. Their order here does not matter</param>
    /// <param name="limit">Counts only the first results, as <see cref="Filters.FilterQueryBuilder.ApplyLimit{T}"/> does. 0 is no limit</param>
    public static async Task<List<JumpKeyDto>> ToJumpKeysAsync(this IQueryable<int> years, bool isAscending, int limit,
        CancellationToken ct = default)
    {
        var groups = await years
            .GroupBy(year => year)
            .Select(g => new { Year = g.Key, Count = g.Count() })
            .OrderByDirection(g => g.Year, isAscending)
            .ToListAsync(ct);

        return ToJumpKeys(groups.Select(g => new KeyCount(g.Year == 0 ? NoValue : $"{g.Year}", g.Count)), JumpKeyKind.Year, limit);
    }

    /// <summary>
    /// Counts the numbers per step, for a list sorted by a number. A missing number counts as "?"
    /// </summary>
    /// <param name="numbers">The numbers the list is sorted by. Their order here does not matter</param>
    /// <param name="steps">Where each step starts, ascending from 0</param>
    /// <param name="limit">Counts only the first results, as <see cref="Filters.FilterQueryBuilder.ApplyLimit{T}"/> does. 0 is no limit</param>
    /// <param name="isMissingLast">The list ends with the missing numbers in both directions, instead of sorting them as the lowest</param>
    /// <returns>Steps in the order they appear in the list, named by where they start</returns>
    public static async Task<List<JumpKeyDto>> ToJumpKeysAsync(this IQueryable<float?> numbers, float[] steps, bool isAscending, int limit,
        bool isMissingLast = false, CancellationToken ct = default)
    {
        var groups = await numbers
            .GroupBy(number => number)
            .Select(g => new { Number = g.Key, Count = g.Count() })
            .ToListAsync(ct);

        var missing = groups.Where(g => g.Number is null).Sum(g => g.Count);
        var counts = groups
            .Where(g => g.Number is not null)
            .OrderBy(g => g.Number)
            .Select(g => new KeyCount(steps.LastOrDefault(step => step <= g.Number).ToString(CultureInfo.InvariantCulture), g.Count));

        return ToJumpKeys(InListOrder(counts, missing, isAscending, isMissingLast), JumpKeyKind.Number, limit);
    }

    /// <param name="ascending">The counts from the lowest value to the highest</param>
    private static IEnumerable<KeyCount> InListOrder(IEnumerable<KeyCount> ascending, int missing, bool isAscending, bool isMissingLast)
    {
        var counts = isAscending ? ascending : ascending.Reverse();
        var missingKey = new KeyCount(NoValue, missing);

        return isAscending && !isMissingLast ? counts.Prepend(missingKey) : counts.Append(missingKey);
    }

    private static List<JumpKeyDto> ToJumpKeys(IEnumerable<KeyCount> counts, JumpKeyKind kind, int limit)
    {
        var keys = new List<JumpKeyDto>();
        var keysByTitle = new Dictionary<string, JumpKeyDto>();
        var position = 0;

        foreach (var (title, count) in counts)
        {
            var size = limit <= 0 ? count : Math.Min(count, limit - position);
            if (size <= 0) continue;

            if (!keysByTitle.TryGetValue(title, out var key))
            {
                key = new JumpKeyDto { Key = title, Title = title, StartIndex = position, Kind = kind };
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

    private readonly record struct KeyCount(string Title, int Count);
}
