using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using AutoMapper;
using AutoMapper.QueryableExtensions;
using Kavita.API.Repositories;
using Kavita.Common.Helpers;
using Kavita.Database.Extensions;
using Kavita.Models.DTOs.Dashboard;
using Kavita.Models.DTOs.Filtering.v2;
using Kavita.Models.Entities.User;
using Microsoft.EntityFrameworkCore;

namespace Kavita.Database.Repositories;

public class AppUserSmartFilterRepository(DataContext context, IMapper mapper) : IAppUserSmartFilterRepository
{
    public void Update(AppUserSmartFilter filter)
    {
        context.Entry(filter).State = EntityState.Modified;
    }

    public void Attach(AppUserSmartFilter filter)
    {
        context.AppUserSmartFilter.Attach(filter);
    }

    public void Delete(AppUserSmartFilter filter)
    {
        context.AppUserSmartFilter.Remove(filter);
    }

    public async Task<IList<SmartFilterDto>> GetAllDtosByUserId(int userId, CancellationToken ct = default)
    {
        return await context.AppUserSmartFilter
            .WhereOwnedOrPromoted(userId)
            .OrderByOwnFirst(userId)
            .ProjectTo<SmartFilterDto>(mapper.ConfigurationProvider)
            .ToListAsync(ct);
    }

    public Task<PagedList<SmartFilterDto>> GetPagedDtosByUserIdAsync(int userId, IEnumerable<FilterEntityType> filterEntityTypes, UserParams userParams,
        CancellationToken ct = default)
    {
        var filters = context.AppUserSmartFilter
            .WhereOwnedOrPromoted(userId)
            .Where(f => filterEntityTypes.Contains(f.EntityType))
            .OrderByOwnFirst(userId)
            .ProjectTo<SmartFilterDto>(mapper.ConfigurationProvider);

        return PagedList<SmartFilterDto>.CreateAsync(filters, userParams, ct);
    }

    public async Task<AppUserSmartFilter?> GetById(int smartFilterId, CancellationToken ct = default)
    {
        return await context.AppUserSmartFilter
            .FirstOrDefaultAsync(d => d.Id == smartFilterId, ct);
    }

    public async Task<IList<AppUserSmartFilter>> GetByIds(IList<int> smartFilterIds, CancellationToken ct = default)
    {
        return await context.AppUserSmartFilter
            .Where(f => smartFilterIds.Contains(f.Id))
            .ToListAsync(ct);
    }

    public async Task<IList<AppUserSmartFilter>> GetByOwnerIds(IList<int> userIds, CancellationToken ct = default)
    {
        return await context.AppUserSmartFilter
            .Where(f => userIds.Contains(f.AppUserId))
            .ToListAsync(ct);
    }
}
