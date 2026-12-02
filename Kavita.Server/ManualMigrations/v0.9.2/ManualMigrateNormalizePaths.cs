using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Kavita.API.Services;
using Kavita.Common.Extensions;
using Kavita.Database;
using Kavita.Database.Extensions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Kavita.Server.ManualMigrations.v0._9._2;

/// <summary>
/// Library roots were stored as typed, and on Windows a UNC root lost one leading slash in every path under it, so
/// <c>\\NAS\Manga\a.cbz</c> was stored as <c>/NAS/Manga/a.cbz</c> and Windows opened <c>C:\NAS\Manga\a.cbz</c>
/// </summary>
public class ManualMigrateNormalizePaths(IDirectoryService directoryService) : ManualMigration
{
    private const int BatchSize = 1000;

    protected override string MigrationName => nameof(ManualMigrateNormalizePaths);

    protected override async Task ExecuteAsync(DataContext context, ILogger logger)
    {
        var normalized = await NormalizeAllAsync(context);

        var uncRoots = 0;
        var repaired = 0;
        if (OperatingSystem.IsWindows())
        {
            uncRoots = await RepairStrippedRootsAsync(context, logger);
            repaired = await RepairPathsUnderUncRootsAsync(context);
        }

        var duplicates = await RemoveDuplicateRootsAsync(context);

        logger.LogInformation(
            "Normalized {Normalized} paths, rewrote {UncRoots} roots to UNC, repaired {Repaired} paths under UNC roots, removed {Duplicates} duplicate roots",
            normalized, uncRoots, repaired, duplicates);
    }

    private static async Task<int> NormalizeAllAsync(DataContext context)
    {
        var count = 0;

        count += await NormalizeAsync(context.FolderPath.Select(f => new PathRow { Id = f.Id, Path = f.Path }),
            (id, path) => context.FolderPath.Where(f => f.Id == id).ExecuteUpdateAsync(s => s.SetProperty(f => f.Path, path)));

        count += await NormalizeAsync(context.MangaFile.Select(f => new PathRow { Id = f.Id, Path = f.FilePath }),
            (id, path) => context.MangaFile.Where(f => f.Id == id).ExecuteUpdateAsync(s => s.SetProperty(f => f.FilePath, path)));

        count += await NormalizeAsync(context.MediaError.Select(e => new PathRow { Id = e.Id, Path = e.FilePath }),
            (id, path) => context.MediaError.Where(e => e.Id == id).ExecuteUpdateAsync(s => s.SetProperty(e => e.FilePath, path)));

        count += await NormalizeAsync(context.Series.Where(s => s.FolderPath != null).Select(s => new PathRow { Id = s.Id, Path = s.FolderPath! }),
            (id, path) => context.Series.Where(s => s.Id == id).ExecuteUpdateAsync(s => s.SetProperty(x => x.FolderPath, path)));

        count += await NormalizeAsync(context.Series.Where(s => s.LowestFolderPath != null).Select(s => new PathRow { Id = s.Id, Path = s.LowestFolderPath! }),
            (id, path) => context.Series.Where(s => s.Id == id).ExecuteUpdateAsync(s => s.SetProperty(x => x.LowestFolderPath, path)));

        return count;
    }

    private static async Task<int> NormalizeAsync(IQueryable<PathRow> rows, Func<int, string, Task<int>> update)
    {
        var changes = new List<PathRow>();
        await foreach (var batch in rows.OrderBy(r => r.Id).BatchToAsyncEnumerable(BatchSize))
        {
            foreach (var row in batch)
            {
                var normalized = row.Path.NormalizePath();
                if (normalized != row.Path)
                {
                    changes.Add(new PathRow { Id = row.Id, Path = normalized });
                }
            }
        }

        foreach (var change in changes)
        {
            await update(change.Id, change.Path);
        }

        return changes.Count;
    }

    // The UI stripped a leading slash, so a root typed as \\NAS\Manga was saved as \NAS\Manga, which Windows reads as C:\NAS\Manga
    private async Task<int> RepairStrippedRootsAsync(DataContext context, ILogger logger)
    {
        var roots = await context.FolderPath
            .Select(f => new { f.Id, f.Path, LibraryName = f.Library.Name })
            .ToListAsync();

        var rewritten = 0;
        foreach (var root in roots.Where(r => IsStrippedUncRoot(r.Path)))
        {
            var unc = "/" + root.Path;
            var onCurrentDrive = Path.GetFullPath(root.Path);
            var shareExists = directoryService.Exists(unc);
            var driveFolderExists = directoryService.Exists(onCurrentDrive);

            if (shareExists && !driveFolderExists)
            {
                await context.FolderPath.Where(f => f.Id == root.Id).ExecuteUpdateAsync(s => s.SetProperty(f => f.Path, unc));
                logger.LogWarning("Library {LibraryName}: root {Root} rewritten to {UncRoot}, the share exists and {DriveFolder} does not",
                    root.LibraryName.Sanitize(), root.Path.Sanitize(), unc.Sanitize(), onCurrentDrive.Sanitize());
                rewritten++;
                continue;
            }

            var reason = shareExists ? $"both {unc} and {onCurrentDrive} exist"
                : driveFolderExists ? $"{onCurrentDrive} exists and the share {unc} does not"
                : $"neither the share {unc} nor {onCurrentDrive} can be reached";
            logger.LogWarning("Library {LibraryName}: root {Root} kept as it is, {Reason}. If it is a network share, edit the library folder to {UncRoot}",
                root.LibraryName.Sanitize(), root.Path.Sanitize(), reason.Sanitize(), unc.Sanitize());
        }

        return rewritten;
    }

    // One leading slash and at least /server/share, never a drive letter
    private static bool IsStrippedUncRoot(string root)
    {
        if (root.Length < 2 || root[0] != '/' || root[1] == '/') return false;

        return root.Trim('/').Split('/').Length >= 2;
    }

    private static async Task<int> RepairPathsUnderUncRootsAsync(DataContext context)
    {
        var uncRoots = (await context.FolderPath.Select(f => f.Path).ToListAsync())
            .Where(p => p.StartsWith("//", StringComparison.Ordinal))
            .Select(p => p.TrimEnd('/'))
            .Distinct()
            .ToList();

        var repaired = 0;
        foreach (var root in uncRoots)
        {
            var broken = root[1..];
            var brokenPrefix = broken + "/";

            repaired += await context.MangaFile
                .Where(f => f.FilePath == broken || f.FilePath.StartsWith(brokenPrefix))
                .ExecuteUpdateAsync(s => s.SetProperty(f => f.FilePath, f => "/" + f.FilePath));
            repaired += await context.MediaError
                .Where(e => e.FilePath == broken || e.FilePath.StartsWith(brokenPrefix))
                .ExecuteUpdateAsync(s => s.SetProperty(e => e.FilePath, e => "/" + e.FilePath));
            repaired += await context.Series
                .Where(x => x.FolderPath == broken || x.FolderPath!.StartsWith(brokenPrefix))
                .ExecuteUpdateAsync(s => s.SetProperty(x => x.FolderPath, x => "/" + x.FolderPath));
            repaired += await context.Series
                .Where(x => x.LowestFolderPath == broken || x.LowestFolderPath!.StartsWith(brokenPrefix))
                .ExecuteUpdateAsync(s => s.SetProperty(x => x.LowestFolderPath, x => "/" + x.LowestFolderPath));
        }

        return repaired;
    }

    private static async Task<int> RemoveDuplicateRootsAsync(DataContext context)
    {
        var duplicateIds = (await context.FolderPath.Select(f => new { f.Id, f.LibraryId, f.Path }).ToListAsync())
            .GroupBy(f => new { f.LibraryId, f.Path })
            .SelectMany(g => g.OrderBy(f => f.Id).Skip(1))
            .Select(f => f.Id)
            .ToList();

        if (duplicateIds.Count == 0) return 0;

        return await context.FolderPath.Where(f => duplicateIds.Contains(f.Id)).ExecuteDeleteAsync();
    }

    private sealed class PathRow
    {
        public int Id { get; init; }
        public string Path { get; init; } = string.Empty;
    }
}
