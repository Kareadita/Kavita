using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Kavita.Models.DTOs;
using Kavita.Common.Helpers;
using Kavita.Models.DTOs.Filtering;
using Kavita.Models.DTOs.Filtering.v2;
using Kavita.Models.DTOs.Filtering.v3;
using Kavita.Models.DTOs.JumpBar;
using Kavita.Models.DTOs.Metadata;
using Kavita.Models.Entities;
using Kavita.Models.Entities.Enums;

namespace Kavita.API.Repositories;

[Flags]
public enum LibraryIncludes
{
    None = 1 << 0,
    Series = 1 << 1,
    AppUser = 1 << 2,
    Folders = 1 << 3,
    FileTypes = 1 << 4,
    ExcludePatterns = 1 << 5,
    CoverImageFile = 1 << 6,
}

public interface ILibraryRepository
{
    void Add(Library library);
    void Update(Library library);
    void Delete(Library? library);
    Task<IEnumerable<LibraryDto>> GetLibraryDtosAsync(CancellationToken ct = default);
    Task<LibraryDto?> GetLibraryDtoByIdAsync(int libraryId, CancellationToken ct = default);
    Task<LiteLibraryDto?> GetLiteLibraryDtoByIdAsync(int libraryId, CancellationToken ct = default);
    Task<bool> LibraryExists(string libraryName, CancellationToken ct = default);
    Task<Library?> GetLibraryForIdAsync(int libraryId, LibraryIncludes includes = LibraryIncludes.None, CancellationToken ct = default);
    Task<IList<LibraryDto>> GetLibraryDtosForUsernameAsync(string userName, CancellationToken ct = default);
    Task<IEnumerable<Library>> GetLibrariesAsync(LibraryIncludes includes = LibraryIncludes.None, bool track = true, CancellationToken ct = default);
    Task<IEnumerable<Library>> GetLibrariesForUserIdAsync(int userId, CancellationToken ct = default);
    Task<IList<int>> GetLibraryIdsForUserIdAsync(int userId, QueryContext queryContext = QueryContext.None, CancellationToken ct = default);
    Task<LibraryType> GetLibraryTypeAsync(int libraryId, CancellationToken ct = default);
    Task<LibraryType> GetLibraryTypeBySeriesIdAsync(int seriesId, CancellationToken ct = default);
    Task<IEnumerable<Library>> GetLibraryForIdsAsync(IEnumerable<int> libraryIds, LibraryIncludes includes = LibraryIncludes.None, CancellationToken ct = default);
    IEnumerable<JumpKeyDto> GetJumpBarAsync(int libraryId, CancellationToken ct = default);
    Task<IList<AgeRatingDto>> GetAllAgeRatingsDtosForLibrariesAsync(List<int> libraryIds, CancellationToken ct = default);
    /// <summary>
    /// The user's libraries
    /// </summary>
    /// <param name="ids">When set, only these libraries, and <paramref name="query"/> is ignored</param>
    Task<PagedList<FilterOptionDto>> GetFilterOptionsAsync(int userId, string? query, IList<int>? ids, UserParams userParams, CancellationToken ct = default);
    /// <summary>
    /// Distinct language codes set on series the user can see, or for <see cref="FilterEntityType.Chapter"/> on chapters of those series
    /// </summary>
    Task<IList<string>> GetLanguageCodesForUserAsync(int userId, FilterEntityType entity, CancellationToken ct = default);
    Task<IList<LanguageDto>> GetAllLanguagesForLibrariesAsync(List<int>? libraryIds, CancellationToken ct = default);
    IEnumerable<PublicationStatusDto> GetAllPublicationStatusesDtosForLibrariesAsync(List<int> libraryIds, CancellationToken ct = default);
    Task<bool> DoAnySeriesFoldersMatch(IEnumerable<string> folders, CancellationToken ct = default);
    Task<bool> HasAnySeriesAsync(int libraryId, CancellationToken ct = default);
    /// <summary>
    /// Writes straight to the row, bypassing the change tracker
    /// </summary>
    Task SaveScanInfoAsync(int libraryId, LibraryScanInfo scanInfo, CancellationToken ct = default);
    Task<string?> GetLibraryCoverImageAsync(int libraryId, CancellationToken ct = default);
    Task<bool> GetAllowsScrobblingBySeriesId(int seriesId, CancellationToken ct = default);

    Task<IDictionary<int, LibraryType>> GetLibraryTypesBySeriesIdsAsync(IList<int> seriesIds, CancellationToken ct = default);
}
