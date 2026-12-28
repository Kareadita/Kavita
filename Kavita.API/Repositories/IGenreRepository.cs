using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Kavita.Common.Helpers;
using Kavita.Models.DTOs.Filtering.v2;
using Kavita.Models.DTOs.Filtering.v3;
using Kavita.Models.DTOs.Metadata;
using Kavita.Models.DTOs.Metadata.Browse;
using Kavita.Models.Entities;

namespace Kavita.API.Repositories;

public interface IGenreRepository
{
    void Attach(Genre genre);
    Task<IList<Genre>> GetAllGenresByNamesAsync(IEnumerable<string> normalizedNames, CancellationToken ct = default);
    Task<int> RemoveAllGenreNoLongerAssociated(CancellationToken ct = default);
    /// <summary>
    /// Genres on series the user can see, or for <see cref="FilterEntityType.Chapter"/> on chapters of those series
    /// </summary>
    /// <param name="ids">When set, only these genres, and <paramref name="query"/> is ignored</param>
    Task<PagedList<FilterOptionDto>> GetFilterOptionsAsync(int userId, FilterEntityType entity, string? query, IList<int>? ids, UserParams userParams, CancellationToken ct = default);
    Task<IList<GenreTagDto>> GetAllGenreDtosForLibrariesAsync(int userId, IList<int>? libraryIds = null, QueryContext context = QueryContext.None, CancellationToken ct = default);
    Task<GenreTagDto?> GetRandomGenre(CancellationToken ct = default);
    Task<List<string>> GetAllGenresNotInListAsync(ICollection<string> genreNames, CancellationToken ct = default);
    Task<PagedList<BrowseGenreDto>> GetBrowseableGenre(int userId, BrowseMetadataRequestDto request,CancellationToken ct = default);
}
