using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Kavita.Common.Helpers;
using Kavita.Models.DTOs.Filtering.v2.Requests;
using Kavita.Models.DTOs.Filtering.v3;
using Kavita.Models.DTOs.JumpBar;
using Kavita.Models.DTOs.Person;
using Kavita.Models.DTOs.ReadingLists;
using Kavita.Models.DTOs.Theme;
using Kavita.Models.Entities;
using Kavita.Models.Entities.Enums;
using Kavita.Models.Entities.Enums.ReadingList;
using Kavita.Models.Entities.ReadingLists;

namespace Kavita.API.Repositories;

[Flags]
public enum ReadingListIncludes
{
    None = 1 << 0,
    Items = 1 << 1,
    ItemChapter = 1 << 2,
    Tags = 1 << 3,
    CoverImageFile = 1 << 4,
}

public interface IReadingListRepository
{
    void Remove(ReadingListItem item);
    void Add(ReadingList list);
    void BulkRemove(IEnumerable<ReadingListItem> items);
    void Update(ReadingList list);

    Task<List<ReadingList>> GetReadingListsForUserAsync(int userId, bool includePromoted, ReadingListIncludes includes = ReadingListIncludes.None, CancellationToken ct = default);
    Task<PagedList<ReadingListDto>> GetReadingListDtosForUserAsync(int userId, bool includePromoted, UserParams userParams, bool sortByLastModified = true, CancellationToken ct = default);
    /// <summary>
    /// The user's own reading lists and promoted ones, within their age restriction
    /// </summary>
    /// <param name="ids">When set, only these lists, and <paramref name="query"/> is ignored</param>
    Task<PagedList<FilterOptionDto>> GetFilterOptionsAsync(int userId, string? query, IList<int>? ids, UserParams userParams, CancellationToken ct = default);
    /// <summary>
    /// Tags on the reading lists the user can see: their own and promoted ones, within their age rating
    /// </summary>
    Task<PagedList<FilterOptionDto>> GetTagFilterOptionsAsync(int userId, string? query, IList<int>? ids, UserParams userParams, CancellationToken ct = default);
    /// <summary>
    /// The user, and the owners of the reading lists they can see: promoted ones within their age rating
    /// </summary>
    Task<PagedList<FilterOptionDto>> GetOwnerFilterOptionsAsync(int userId, string? query, IList<int>? ids, UserParams userParams, CancellationToken ct = default);
    Task<ReadingList?> GetReadingListByIdAsync(int readingListId, ReadingListIncludes includes = ReadingListIncludes.None, CancellationToken ct = default);
    Task<IList<ReadingListItemDto>> GetReadingListItemDtosByIdAsync(int readingListId, int userId, UserParams? userParams = null, CancellationToken ct = default);
    Task<ReadingListDto?> GetReadingListDtoByIdAsync(int readingListId, int userId, CancellationToken ct = default);
    Task<ReadingListDto?> GetReadingListDtoByTitleAsync(int userId, string title, CancellationToken ct = default);
    Task<IEnumerable<ReadingListItem>> GetReadingListItemsByIdAsync(int readingListId, CancellationToken ct = default);
    Task<IList<int>> GetReadingListChapterIdsAsync(int readingListId, int userId, CancellationToken ct = default);
    Task<IEnumerable<ReadingListDto>> GetReadingListDtosForSeriesAndUserAsync(int userId, int seriesId,
        bool includePromoted, CancellationToken ct = default);
    Task<IEnumerable<ReadingListDto>> GetReadingListDtosForChapterAndUserAsync(int userId, int chapterId,
        bool includePromoted, CancellationToken ct = default);
    /// <summary>
    /// Cover rows of the list's chapters, untracked. Items with no cover are left out
    /// </summary>
    Task<IList<ImageFile>> GetItemCoverFilesAsync(int readingListId, CancellationToken ct = default);
    /// <summary>
    /// Unlocked reading lists with no cover row and at least one chapter with a cover, plus, unless
    /// <paramref name="onlyMissing"/>, those whose cover Kavita built
    /// </summary>
    Task<IList<int>> GetCompositeCoverIdsAsync(bool onlyMissing, CancellationToken ct = default);
    Task<string?> GetCoverImageAsync(int collectionTagId, CancellationToken ct = default);
    Task<bool> ReadingListExists(string name, int? readingListId = null, CancellationToken ct = default);
    Task<IList<PersonDto>> GetReadingListPeopleAsync(int readingListId, int userId, PersonRole role, CancellationToken ct = default);
    Task<ReadingListCast> GetReadingListAllPeopleAsync(int readingListId, int userId, CancellationToken ct = default);
    Task<int> RemoveReadingListsWithoutSeries(CancellationToken ct = default);
    Task<ReadingList?> GetReadingListByTitleAsync(string name, int userId, ReadingListIncludes includes = ReadingListIncludes.Items, CancellationToken ct = default);
    Task<IEnumerable<ReadingList>> GetReadingListsByIds(IList<int> ids, ReadingListIncludes includes = ReadingListIncludes.Items, CancellationToken ct = default);
    Task<IEnumerable<ReadingList>> GetReadingListsBySeriesId(int seriesId, ReadingListIncludes includes = ReadingListIncludes.Items, CancellationToken ct = default);
    Task<ReadingListInfoDto?> GetReadingListInfoAsync(int readingListId, int userId, CancellationToken ct = default);
    Task<bool> AnyUserReadingProgressAsync(int readingListId, int userId, CancellationToken ct = default);
    Task<ReadingListItemDto?> GetContinueReadingPoint(int readingListId, int userId, CancellationToken ct = default);
    Task<int> GetReadingListItemCountAsync(int readingListId, int userId, CancellationToken ct = default);
    Task<long> GetFilesizeAsync(int readingListId, int userId, CancellationToken ct = default);
    Task<Dictionary<int, long>> GetFilesizesAsync(IList<int> readingListIds, int userId, CancellationToken ct = default);
    /// <summary>
    /// Returns a map of UserId to ReadingListIds for all syncable reading lists that haven't been checked since the given threshold.
    /// </summary>
    Task<Dictionary<int, List<int>>> GetSyncableReadingListsAsync(DateTime lastCheckThreshold, CancellationToken ct = default);

    Task<List<ReadingListTagDto>> GetAllReadingListTagDtosAsync(int userId, CancellationToken ct = default);
    Task<PagedList<ReadingListDto>> GetBrowseReadingListDtos(int userId, FilterV3RequestDto request, UserParams userParams, CancellationToken ct = default);
    /// <summary>
    /// The total <see cref="GetBrowseReadingListDtos"/> gives for the same filter, without sorting or loading rows
    /// </summary>
    Task<int> GetFilterCountAsync(int userId, FilterV3RequestDto request, CancellationToken ct = default);
    /// <summary>
    /// Where each letter, year or count starts in the results of <see cref="GetBrowseReadingListDtos"/>
    /// </summary>
    Task<List<JumpKeyDto>> GetFilterJumpKeysAsync(int userId, FilterV3RequestDto request, CancellationToken ct = default);
    Task<ReadingList?> GetReadingListBySourcePathStemAsync(string sourcePathStem, int userId, ReadingListProvider provider, ReadingListIncludes includes = ReadingListIncludes.Items, CancellationToken ct = default);
    /// <summary>
    /// Finds a remote (Url provider) list by its full source: the repo path when given, otherwise the download URL
    /// </summary>
    Task<ReadingList?> GetRemoteReadingListBySourceAsync(string? repoPath, string? downloadUrl, int userId, ReadingListIncludes includes = ReadingListIncludes.Items, CancellationToken ct = default);
    Task<ColorScapeDto?> GetColorScapeAsync(int readingListId, CancellationToken ct = default);
}
