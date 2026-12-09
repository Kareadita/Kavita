using System.Threading;
using System.Threading.Tasks;
using Kavita.Models.DTOs.ReadingLists.CBL;
using Kavita.Models.DTOs.ReadingLists.CBL.Import;
using Kavita.Models.Entities.Enums.ReadingList;

namespace Kavita.API.Services.ReadingLists;


public interface ICblImportService
{
    /// <param name="repoPath">Repo path of a list imported from the CBL repo; identifies a renamed Url list</param>
    /// <param name="downloadUrl">Download URL of a list imported from a URL; identifies a renamed Url list without a repo path</param>
    Task<CblImportSummaryDto> ValidateList(int userId, string filePath, ReadingListProvider provider = ReadingListProvider.None,
        string? repoPath = null, string? downloadUrl = null);
    /// <summary>
    /// Creates a new RL or updates an existing
    /// </summary>
    /// <inheritdoc cref="ValidateList" path="/param[@name='repoPath']"/>
    Task<CblImportSummaryDto> UpsertReadingList(int userId, string filePath, CblImportDecisions decisions, bool promote = false,
        ReadingListProvider provider = ReadingListProvider.None, string? repoPath = null, string? downloadUrl = null);
    /// <summary>
    /// Checks for updates against upstream ReadingList files and attempts to Update reading list
    /// </summary>
    /// <remarks>Does not prompt for validation, makes best guess</remarks>
    Task SyncReadingListAsync(int userId, int readingListId, bool force = false);
    /// <summary>
    /// Iterates over all users and reading lists that are sync-applicable and attempts to sync them
    /// </summary>
    /// <returns></returns>
    Task SyncAllReadingLists(CancellationToken cancellationToken = default);
}
