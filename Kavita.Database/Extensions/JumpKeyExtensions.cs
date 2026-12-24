using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Kavita.Models.DTOs.JumpBar;
using Microsoft.EntityFrameworkCore;

namespace Kavita.Database.Extensions;

public static class JumpKeyExtensions
{
    private const string NotALetter = "#";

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

        var keys = new List<JumpKeyDto>();
        var keysByTitle = new Dictionary<string, JumpKeyDto>();
        var position = 0;

        foreach (var group in groups)
        {
            var size = limit <= 0 ? group.Count : Math.Min(group.Count, limit - position);
            if (size <= 0) break;

            // SQLite lowercases ASCII only, so "Élan" and "élan" arrive as two groups with others between them
            var title = ToTitle(group.FirstCharacter);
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
}
