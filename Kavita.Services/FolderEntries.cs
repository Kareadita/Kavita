using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Abstractions;
using System.IO.Enumeration;

namespace Kavita.Services;

/// <summary>
/// QOL helper around FileSystemEnumerable to delay STAT calls on entries. This prevents macOS metadata files created on exFAT drives
/// from throwing when mounted in docker
/// </summary>
public static class FolderEntries
{
    public readonly record struct Entry(string Path, string Name, bool IsDirectory, long Length, DateTime LastWriteTimeUtc);

    public delegate bool Include(string name, bool isDirectory);

    public static IEnumerable<Entry> Enumerate(IFileSystem fileSystem, string folder, Include include, bool stamp,
        EnumerationOptions? options = null)
    {
        var directory = fileSystem.DirectoryInfo.New(folder);

        // Need to branch on the mock file system for tests
        return directory is DirectoryInfoWrapper
            ? EnumerateDisk(folder, include, stamp, options ?? TopDirectoryOnly)
            : EnumerateAbstraction(directory, include, stamp, options);
    }

    private static readonly EnumerationOptions TopDirectoryOnly = new()
    {
        RecurseSubdirectories = false, IgnoreInaccessible = false, AttributesToSkip = 0,
    };

    private static FileSystemEnumerable<Entry> EnumerateDisk(string folder, Include include, bool stamp, EnumerationOptions options)
    {
        return new FileSystemEnumerable<Entry>(folder, (ref entry) =>
        {
            var path = entry.ToFullPath();
            var name = entry.FileName.ToString();
            if (entry.IsDirectory || !stamp) return new Entry(path, name, entry.IsDirectory, 0, default);

            return new Entry(path, name, false, entry.Length, entry.LastWriteTimeUtc.UtcDateTime);
        }, options)
        {
            // IsDirectory does not throw: when the listing does not say, it stats and treats a failed stat as a file
            ShouldIncludePredicate = (ref entry) => include(entry.FileName.ToString(), entry.IsDirectory),
        };
    }

    private static IEnumerable<Entry> EnumerateAbstraction(IDirectoryInfo directory, Include include, bool stamp,
        EnumerationOptions? options)
    {
        var infos = options == null
            ? directory.EnumerateFileSystemInfos("*", SearchOption.TopDirectoryOnly)
            : directory.EnumerateFileSystemInfos("*", options);

        foreach (var info in infos)
        {
            var isDirectory = info is IDirectoryInfo;
            if (!include(info.Name, isDirectory)) continue;

            if (isDirectory || !stamp || info is not IFileInfo file)
            {
                yield return new Entry(info.FullName, info.Name, isDirectory, 0, default);
                continue;
            }

            yield return new Entry(file.FullName, file.Name, false, file.Length, file.LastWriteTimeUtc);
        }
    }
}
