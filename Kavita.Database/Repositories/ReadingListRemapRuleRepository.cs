using Kavita.API.Repositories;
using Kavita.Models.DTOs.ReadingLists.CBL.RemapRules;
using Kavita.Models.Entities.ReadingLists;
using Kavita.Models.Mappers;
using Microsoft.EntityFrameworkCore;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace Kavita.Database.Repositories;

public class ReadingListRemapRuleRepository(DataContext context) : IReadingListRemapRuleRepository
{
    public async Task<IList<ReadingListRemapRule>> GetRulesForNamesAsync(IList<string> normalizedNames, int userId, CancellationToken ct = default)
    {
        return await context.ReadingListRemapRule
            .Where(r => normalizedNames.Contains(r.NormalizedCblSeriesName)
                        && (r.AppUserId == userId || r.IsGlobal))
            .OrderByDescending(r => r.AppUserId == userId) // user-specific first
            .ToListAsync(ct);
    }

    public async Task<IList<RemapRuleDto>> GetRuleDtosForUserAsync(int userId, CancellationToken ct = default)
    {
        return await context.ReadingListRemapRule
            .Where(r => r.AppUserId == userId || r.IsGlobal)
            .OrderByDescending(r => r.AppUserId == userId)
            .ThenByDescending(r => r.CreatedUtc)
            .Select(ReadingListMapper.ToRemapRuleDtoExpression())
            .ToListAsync(ct);
    }

    public async Task<ReadingListRemapRule?> GetByIdAsync(int id, CancellationToken ct = default)
    {
        return await context.ReadingListRemapRule
            .Include(r => r.AppUser)
            .FirstOrDefaultAsync(r => r.Id == id, ct);
    }

    public async Task<RemapRuleDto?> GetDtoByIdAsync(int id, CancellationToken ct = default)
    {
        return await context.ReadingListRemapRule
            .Where(r => r.Id == id)
            .Select(ReadingListMapper.ToRemapRuleDtoExpression())
            .FirstOrDefaultAsync(ct);
    }

    public async Task<IList<RemapRuleDto>> GetAllRuleDtosAsync(CancellationToken ct = default)
    {
        return await context.ReadingListRemapRule
            .OrderByDescending(r => r.IsGlobal)
            .ThenBy(r => r.NormalizedCblSeriesName)
            .Select(ReadingListMapper.ToRemapRuleDtoExpression())
            .ToListAsync(ct);
    }

    public async Task<ReadingListRemapRule?> GetExactRuleAsync(string normalizedCblSeriesName, string? cblVolume, string? cblNumber, int userId, CancellationToken ct = default)
    {
        return await context.ReadingListRemapRule
            .FirstOrDefaultAsync(r =>
                r.NormalizedCblSeriesName == normalizedCblSeriesName
                && r.CblVolume == cblVolume
                && r.CblNumber == cblNumber
                && r.AppUserId == userId, ct);
    }

    public void Add(ReadingListRemapRule rule)
    {
        context.ReadingListRemapRule.Add(rule);
    }

    public void Remove(ReadingListRemapRule rule)
    {
        context.ReadingListRemapRule.Remove(rule);
    }
}
