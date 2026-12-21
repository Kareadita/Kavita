using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Kavita.API.Database;
using Kavita.API.Repositories;
using Kavita.API.Services;
using Kavita.Common;
using Kavita.Database.Extensions.Filters.v3;
using Kavita.Models;
using Kavita.Models.DTOs.Dashboard;
using Kavita.Models.DTOs.Filtering.v2;
using Kavita.Models.DTOs.Filtering.v2.Requests;
using Kavita.Models.DTOs.Filtering.v3;
using Kavita.Models.Entities.User;
using Kavita.Services.Helpers.SmartFilter;

namespace Kavita.Services;

public class SmartFilterService(IUnitOfWork unitOfWork) : ISmartFilterService
{
    public async Task<IList<SmartFilterDto>> GetFilters(int userId, CancellationToken ct = default)
    {
        var filters = await unitOfWork.AppUserSmartFilterRepository.GetAllDtosByUserId(userId, ct);

        var result = new List<SmartFilterDto>();
        foreach (var filter in filters)
        {
            var encoded = StoredSmartFilterHelper.ToV2(filter.Filter, filter.Name);
            if (encoded == null) continue;

            result.Add(filter with { Filter = encoded });
        }

        return result;
    }

    public async Task<IList<SmartFilterV3Dto>> GetFiltersV3(int userId, CancellationToken ct = default)
    {
        var filters = await unitOfWork.AppUserSmartFilterRepository.GetAllDtosByUserId(userId, ct);

        return filters
            .Select(f => new SmartFilterV3Dto
            {
                Id = f.Id,
                Name = f.Name,
                Entity = f.EntityType,
                Filter = StoredSmartFilterHelper.ToV3(f.Filter, f.Name),
            })
            .ToList();
    }

    public async Task SaveFilter(int userId, IFilterDto filter, CancellationToken ct = default)
    {
        var user = await GetUser(userId, filter.Name, ct);

        var existing = FindByName(user, filter.Name!);
        if (existing != null && StoredSmartFilterHelper.ToV2(existing.Filter, existing.Name) == null)
        {
            throw new KavitaException("smart-filter-not-editable-in-v2");
        }

        var encoded = FilterV2ToV3Converter.IsConvertible(filter)
            ? await ValidateAndEncode(user, FilterV2ToV3Converter.Convert(filter), ct)
            : SmartFilterHelper.Encode(filter);

        await Upsert(user, existing, filter.Name!, encoded, filter.EntityType, ct);
    }

    public async Task SaveFilter(int userId, FilterV3Dto filter, CancellationToken ct = default)
    {
        var user = await GetUser(userId, filter.Name, ct);

        await Upsert(user, FindByName(user, filter.Name!), filter.Name!, await ValidateAndEncode(user, filter, ct), filter.Entity, ct);
    }

    private async Task<AppUser> GetUser(int userId, string? filterName, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(filterName)) throw new KavitaException("smart-filter-name-required");
        if (Defaults.DefaultStreams.Any(s => s.Name.Equals(filterName, StringComparison.InvariantCultureIgnoreCase)))
        {
            // NOTE: This checks against localization keys (on-deck), so this case will almost never happen
            throw new KavitaException("smart-filter-system-name");
        }

        return await unitOfWork.UserRepository.GetUserByIdAsync(userId, AppUserIncludes.SmartFilters, ct)
               ?? throw new KavitaException("no-user");
    }

    private static AppUserSmartFilter? FindByName(AppUser user, string name)
    {
        return user.SmartFilters.FirstOrDefault(s => s.Name.Equals(name, StringComparison.InvariantCultureIgnoreCase));
    }

    private async Task<string> ValidateAndEncode(AppUser user, FilterV3Dto filter, CancellationToken ct)
    {
        FilterV3Validator.Validate(filter);
        if (FilterV3Validator.UsesAdminOnly(filter) && !await unitOfWork.UserRepository.IsUserAdminAsync(user, ct))
        {
            throw new KavitaException("smart-filter-invalid");
        }

        return SmartFilterV3Encoder.Encode(filter);
    }

    private async Task Upsert(AppUser user, AppUserSmartFilter? existing, string name, string encoded, FilterEntityType entityType, CancellationToken ct)
    {
        if (existing != null)
        {
            existing.Filter = encoded;
            existing.EntityType = entityType;
            unitOfWork.AppUserSmartFilterRepository.Update(existing);
        }
        else
        {
            user.SmartFilters.Add(new AppUserSmartFilter { Name = name, Filter = encoded, EntityType = entityType });
            unitOfWork.UserRepository.Update(user);
        }

        await unitOfWork.CommitAsync(ct);
    }
}
