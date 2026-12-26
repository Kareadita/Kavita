using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using AutoMapper;
using Kavita.API.Database;
using Kavita.API.Repositories;
using Kavita.API.Services;
using Kavita.API.Services.SignalR;
using Kavita.Common;
using Kavita.Database.Extensions.Filters.v3;
using Kavita.Models;
using Kavita.Models.DTOs.Dashboard;
using Kavita.Models.DTOs.Filtering.v2;
using Kavita.Models.DTOs.Filtering.v2.FilterFields;
using Kavita.Models.DTOs.Filtering.v2.Requests;
using Kavita.Models.DTOs.Filtering.v3;
using Kavita.Models.DTOs.SignalR;
using Kavita.Models.Entities.User;
using Kavita.Services.Helpers.SmartFilter;

namespace Kavita.Services;

public class SmartFilterService(IUnitOfWork unitOfWork, IMapper mapper, IEventHub eventHub) : ISmartFilterService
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

        return filters.Select(ToV3Dto).ToList();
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
            ? await ValidateAndEncode(user, existing, FilterV2ToV3Converter.Convert(filter), ct)
            : SmartFilterHelper.Encode(filter);

        await Upsert(user, existing, filter.Name!, encoded, filter.EntityType, ct);
    }

    public async Task<SmartFilterV3Dto> SaveFilter(int userId, FilterV3Dto filter, CancellationToken ct = default)
    {
        var user = await GetUser(userId, filter.Name, ct);

        var existing = FindByName(user, filter.Name!);
        var saved = await Upsert(user, existing, filter.Name!, await ValidateAndEncode(user, existing, filter, ct), filter.Entity, ct);

        return ToV3Dto(mapper.Map<SmartFilterDto>(saved));
    }

    public async Task RenameFilter(int userId, int filterId, string name, CancellationToken ct = default)
    {
        name = name.Trim();
        var user = await GetUser(userId, name, ct);

        var filter = user.SmartFilters.FirstOrDefault(f => f.Id == filterId)
                     ?? throw new KavitaException("smart-filter-doesnt-exist");

        filter.Name = name;
        unitOfWork.AppUserSmartFilterRepository.Update(filter);

        var pins = await GetPins([filter], ct);
        foreach (var stream in pins.Dashboard)
        {
            stream.Name = name;
        }

        foreach (var stream in pins.SideNav)
        {
            stream.Name = name;
        }

        await unitOfWork.CommitAsync(ct);
        await SendStreamUpdates(pins.UserIds, ct);
    }

    public async Task DeleteFilter(int userId, int filterId, CancellationToken ct = default)
    {
        var filter = await unitOfWork.AppUserSmartFilterRepository.GetById(filterId, ct);
        if (filter == null) return;
        if (filter.AppUserId != userId) throw new KavitaNotFoundException();

        var pins = await GetPins([filter], ct);
        unitOfWork.UserRepository.Delete(pins.Dashboard);
        unitOfWork.UserRepository.Delete(pins.SideNav);
        unitOfWork.AppUserSmartFilterRepository.Delete(filter);

        await unitOfWork.CommitAsync(ct);
        await SendStreamUpdates(pins.UserIds, ct);
    }

    public async Task<IList<SmartFilterPrivateListDto>> UpdatePromotion(int userId, bool isAdmin, PromoteSmartFiltersDto dto, CancellationToken ct = default)
    {
        var filters = await unitOfWork.AppUserSmartFilterRepository.GetByIds(dto.SmartFilterIds, ct);
        var canTakeBackOthers = isAdmin && !dto.Promoted;
        if (filters.Any(f => f.AppUserId != userId && !(canTakeBackOthers && f.Promoted)))
        {
            throw new KavitaNotFoundException();
        }

        if (dto.Promoted) return await Promote(userId, filters, ct);

        await UnPromote(filters, ct);
        return [];
    }

    public async Task<IList<int>> HandOverPinnedFilters(int ownerId, CancellationToken ct = default)
    {
        var filters = await unitOfWork.AppUserSmartFilterRepository.GetByOwnerIds([ownerId], ct);
        var pins = (await GetPins(filters, ct)).ExceptOwners();
        var userIds = pins.UserIds;
        if (userIds.Count == 0) return userIds;

        var namesByUser = (await unitOfWork.AppUserSmartFilterRepository.GetByOwnerIds(userIds, ct))
            .ToLookup(f => f.AppUserId, f => f.Name);

        foreach (var userId in userIds)
        {
            var takenNames = namesByUser[userId].ToHashSet(StringComparer.InvariantCultureIgnoreCase);
            foreach (var filter in filters)
            {
                var dashboard = pins.Dashboard.Where(s => s.AppUserId == userId && s.SmartFilter == filter).ToList();
                var sideNav = pins.SideNav.Where(s => s.AppUserId == userId && s.SmartFilter == filter).ToList();
                if (dashboard.Count == 0 && sideNav.Count == 0) continue;

                var copy = new AppUserSmartFilter
                {
                    Name = GetFreeName(filter.Name, takenNames),
                    Filter = filter.Filter,
                    EntityType = filter.EntityType,
                    AppUserId = userId,
                };
                takenNames.Add(copy.Name);

                foreach (var stream in dashboard)
                {
                    stream.SmartFilter = copy;
                    stream.Name = copy.Name;
                    unitOfWork.UserRepository.Update(stream);
                }

                foreach (var stream in sideNav)
                {
                    stream.SmartFilter = copy;
                    stream.Name = copy.Name;
                    unitOfWork.UserRepository.Update(stream);
                }
            }
        }

        return userIds;
    }

    public async Task SendStreamUpdates(IEnumerable<int> userIds, CancellationToken ct = default)
    {
        foreach (var userId in userIds)
        {
            await eventHub.SendMessageToAsync(MessageFactory.SideNavUpdate, MessageFactory.SideNavUpdateEvent(userId), userId, ct);
            await eventHub.SendMessageToAsync(MessageFactory.DashboardUpdate, MessageFactory.DashboardUpdateEvent(userId), userId, ct);
        }
    }

    private async Task<IList<SmartFilterPrivateListDto>> Promote(int userId, IList<AppUserSmartFilter> filters, CancellationToken ct)
    {
        var privateLists = new List<SmartFilterPrivateListDto>();
        foreach (var filter in filters)
        {
            var decoded = SmartFilterV3Encoder.Decode(filter.Filter);
            if (FilterV3Validator.UsesAdminOnly(decoded)) throw new KavitaException("smart-filter-promoted-admin-only");

            filter.Promoted = true;
            unitOfWork.AppUserSmartFilterRepository.Update(filter);

            var names = await GetPrivateListNames(userId, decoded, ct);
            privateLists.AddRange(names.Select(name => new SmartFilterPrivateListDto { SmartFilterId = filter.Id, Name = name }));
        }

        await unitOfWork.CommitAsync(ct);

        return privateLists;
    }

    private async Task UnPromote(IList<AppUserSmartFilter> filters, CancellationToken ct)
    {
        foreach (var filter in filters)
        {
            filter.Promoted = false;
            unitOfWork.AppUserSmartFilterRepository.Update(filter);
        }

        var pins = (await GetPins(filters, ct)).ExceptOwners();
        unitOfWork.UserRepository.Delete(pins.Dashboard);
        unitOfWork.UserRepository.Delete(pins.SideNav);

        await unitOfWork.CommitAsync(ct);
        await SendStreamUpdates(pins.UserIds, ct);
    }

    private async Task<IEnumerable<string>> GetPrivateListNames(int userId, FilterV3Dto filter, CancellationToken ct)
    {
        var rules = FilterV3Validator.Rules(filter.Root).ToList();
        var collectionIds = ReadIds(rules, SeriesFieldKeys.Fields[SeriesFilterField.CollectionTags]);
        var readingListIds = ReadIds(rules, SeriesFieldKeys.Fields[SeriesFilterField.ReadingLists], ChapterFieldKeys.Fields[ChapterFilterField.ReadingLists]);

        var collections = collectionIds.Count == 0 ? [] : await unitOfWork.CollectionTagRepository.GetCollectionsByIds(collectionIds, ct: ct);
        var readingLists = readingListIds.Count == 0 ? [] : await unitOfWork.ReadingListRepository.GetReadingListsByIds(readingListIds, ReadingListIncludes.None, ct);

        // A rule can hold any id, so another user's private list must not be named here
        return collections.Where(c => c.AppUserId == userId && !c.Promoted).Select(c => c.Title)
            .Concat(readingLists.Where(l => l.AppUserId == userId && !l.Promoted).Select(l => l.Title));
    }

    private static List<int> ReadIds(IEnumerable<FilterRuleDto> rules, params string[] fields)
    {
        return rules
            .Where(rule => fields.Contains(rule.Field))
            .SelectMany(rule => FilterV3Validator.SplitList(rule.Value ?? string.Empty))
            .Select(value => int.TryParse(value, out var id) ? id : 0)
            .Where(id => id > 0)
            .Distinct()
            .ToList();
    }

    private static string GetFreeName(string name, HashSet<string> takenNames)
    {
        var candidate = name;
        for (var i = 2; takenNames.Contains(candidate); i++)
        {
            candidate = $"{name} ({i})";
        }

        return candidate;
    }

    private async Task<PinnedStreams> GetPins(IList<AppUserSmartFilter> filters, CancellationToken ct)
    {
        var filterIds = filters.Select(f => f.Id).ToList();

        return new PinnedStreams(
            await unitOfWork.UserRepository.GetDashboardStreamsWithFilters(filterIds, ct),
            await unitOfWork.UserRepository.GetSideNavStreamsWithFilters(filterIds, ct));
    }

    private static SmartFilterV3Dto ToV3Dto(SmartFilterDto filter)
    {
        return new SmartFilterV3Dto
        {
            Id = filter.Id,
            Name = filter.Name,
            Entity = filter.EntityType,
            Filter = StoredSmartFilterHelper.ToV3(filter.Filter, filter.Name),
            Promoted = filter.Promoted,
            Owner = filter.Owner,
        };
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

    private async Task<string> ValidateAndEncode(AppUser user, AppUserSmartFilter? existing, FilterV3Dto filter, CancellationToken ct)
    {
        FilterV3Validator.Validate(filter);
        if (FilterV3Validator.UsesAdminOnly(filter))
        {
            if (!await unitOfWork.UserRepository.IsUserAdminAsync(user, ct)) throw new KavitaException("smart-filter-invalid");
            if (existing is { Promoted: true }) throw new KavitaException("smart-filter-promoted-admin-only");
        }

        return SmartFilterV3Encoder.Encode(filter);
    }

    private async Task<AppUserSmartFilter> Upsert(AppUser user, AppUserSmartFilter? existing, string name, string encoded, FilterEntityType entityType,
        CancellationToken ct)
    {
        if (existing != null)
        {
            existing.Filter = encoded;
            existing.EntityType = entityType;
            unitOfWork.AppUserSmartFilterRepository.Update(existing);
            await unitOfWork.CommitAsync(ct);
            await SendStreamUpdates((await GetPins([existing], ct)).UserIds, ct);

            return existing;
        }

        var created = new AppUserSmartFilter { Name = name, Filter = encoded, EntityType = entityType };
        user.SmartFilters.Add(created);
        unitOfWork.UserRepository.Update(user);
        await unitOfWork.CommitAsync(ct);

        return created;
    }

    private sealed record PinnedStreams(IList<AppUserDashboardStream> Dashboard, IList<AppUserSideNavStream> SideNav)
    {
        public IList<int> UserIds => Dashboard.Select(s => s.AppUserId).Union(SideNav.Select(s => s.AppUserId)).ToList();

        public PinnedStreams ExceptOwners()
        {
            return new PinnedStreams(
                Dashboard.Where(s => s.AppUserId != s.SmartFilter!.AppUserId).ToList(),
                SideNav.Where(s => s.AppUserId != s.SmartFilter!.AppUserId).ToList());
        }
    }
}
