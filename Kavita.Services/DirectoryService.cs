using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Diagnostics;
using System.IO;
using System.IO.Abstractions;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using Kavita.API.Services;
using Kavita.Common.Extensions;
using Kavita.Common.Helpers;
using Kavita.Models.DTOs;
using Kavita.Models.DTOs.System;
using Kavita.Models.Entities.Enums;
using Kavita.Models.Parser;
using Kavita.Services.Extensions;
using Kavita.Services.Scanner;
using Microsoft.Extensions.Logging;

namespace Kavita.Services;

public class DirectoryService : IDirectoryService
{
    public IFileSystem FileSystem { get; }
    public string CacheDirectory { get; }
    public string CoverImageDirectory { get; }
    public string LogDirectory { get; }
    public string TempDirectory { get; }
    public string ConfigDirectory { get; }
    public string BookmarkDirectory { get; }
    public string AssetsDirectory { get; }
    public string SiteThemeDirectory { get; }
    public string FaviconDirectory { get; }
    public string LocalizationDirectory { get; }
    public string CustomizedTemplateDirectory { get; }
    public string TemplateDirectory { get; }
    public string PublisherDirectory { get; }
    public string MigrationDirectory { get; }
    public string LongTermCacheDirectory { get; }
    public string EpubFontDirectory { get; }
    public string BackupDirectory { get; }
    public string DebugExportDirectory { get; }

    private readonly ILogger<DirectoryService> _logger;
    private const RegexOptions MatchOptions = RegexOptions.Compiled | RegexOptions.IgnoreCase;

    private static readonly Regex FileCopyAppend = new Regex(@"\(\d+\)",
        MatchOptions, Parser.RegexTimeout);
    private static readonly ConcurrentDictionary<string, Regex> ExtensionPatternCache = new();

    private const int MaxCheckedFiles = 500;
    private static readonly TimeSpan MaxCheckTime = TimeSpan.FromSeconds(2);

    public DirectoryService(ILogger<DirectoryService> logger, IFileSystem fileSystem)
    {
        _logger = logger;
        FileSystem = fileSystem;
        ConfigDirectory = FileSystem.Path.Join(FileSystem.Directory.GetCurrentDirectory(), "config");
        ExistOrCreate(ConfigDirectory);
        CoverImageDirectory = FileSystem.Path.Join(FileSystem.Directory.GetCurrentDirectory(), "config", "covers");
        ExistOrCreate(CoverImageDirectory);
        CacheDirectory = FileSystem.Path.Join(FileSystem.Directory.GetCurrentDirectory(), "config", "cache");
        ExistOrCreate(CacheDirectory);
        LogDirectory = FileSystem.Path.Join(FileSystem.Directory.GetCurrentDirectory(), "config", "logs");
        ExistOrCreate(LogDirectory);
        TempDirectory = FileSystem.Path.Join(FileSystem.Directory.GetCurrentDirectory(), "config", "temp");
        ExistOrCreate(TempDirectory);
        BookmarkDirectory = FileSystem.Path.Join(FileSystem.Directory.GetCurrentDirectory(), "config", "bookmarks");
        ExistOrCreate(BookmarkDirectory);
        AssetsDirectory = FileSystem.Path.Join(FileSystem.Directory.GetCurrentDirectory(), "Assets");
        ExistOrCreate(AssetsDirectory);
        SiteThemeDirectory = FileSystem.Path.Join(FileSystem.Directory.GetCurrentDirectory(), "config", "themes");
        ExistOrCreate(SiteThemeDirectory);
        FaviconDirectory = FileSystem.Path.Join(FileSystem.Directory.GetCurrentDirectory(), "config", "favicons");
        ExistOrCreate(FaviconDirectory);
        LocalizationDirectory = FileSystem.Path.Join(FileSystem.Directory.GetCurrentDirectory(), "I18N");
        CustomizedTemplateDirectory = FileSystem.Path.Join(FileSystem.Directory.GetCurrentDirectory(), "config", "templates");
        ExistOrCreate(CustomizedTemplateDirectory);
        TemplateDirectory = FileSystem.Path.Join(FileSystem.Directory.GetCurrentDirectory(), "EmailTemplates");
        ExistOrCreate(TemplateDirectory);
        PublisherDirectory = FileSystem.Path.Join(FileSystem.Directory.GetCurrentDirectory(), "config", "images", "publishers");
        ExistOrCreate(PublisherDirectory);
        LongTermCacheDirectory = FileSystem.Path.Join(FileSystem.Directory.GetCurrentDirectory(), "config", "cache-long");
        ExistOrCreate(LongTermCacheDirectory);
        EpubFontDirectory = FileSystem.Path.Join(FileSystem.Directory.GetCurrentDirectory(), "config", "fonts");
        ExistOrCreate(EpubFontDirectory);
        BackupDirectory = FileSystem.Path.Join(Directory.GetCurrentDirectory(), "config", "backups");
        ExistOrCreate(BackupDirectory);
        DebugExportDirectory = FileSystem.Path.Join(FileSystem.Directory.GetCurrentDirectory(), "config", "debug-exports");
        ExistOrCreate(DebugExportDirectory);
        MigrationDirectory = FileSystem.Path.Join(FileSystem.Directory.GetCurrentDirectory(), "config", "migrations");
        ExistOrCreate(MigrationDirectory);
    }

    /// <summary>
    /// Given a set of regex search criteria, get files in the given path.
    /// </summary>
    /// <remarks>This will always exclude <see cref="Parser.MacOsMetadataFileStartsWith"/> patterns</remarks>
    /// <param name="path">Directory to search</param>
    /// <param name="searchPatternExpression">Regex version of search pattern (e.g., \.mp3|\.mp4). Defaults to * meaning all files.</param>
    /// <param name="searchOption">SearchOption to use, defaults to TopDirectoryOnly</param>
    /// <returns>List of file paths</returns>
    public IEnumerable<string> GetFilesWithCertainExtensions(string path,
        string searchPatternExpression = "",
        SearchOption searchOption = SearchOption.TopDirectoryOnly)
    {
        // If directory doesn't exist, exit the iterator with no results
        if (!FileSystem.Directory.Exists(path))
            yield break;

        var reSearchPattern = GetExtensionPattern(searchPatternExpression);

        foreach (var file in FileSystem.Directory.EnumerateFiles(path, "*", searchOption))
        {
            if (HasWantedExtension(FileSystem.Path.GetFileName(file), FileSystem.Path.GetExtension(file), reSearchPattern))
            {
                yield return file;
            }
        }
    }

    private static Regex GetExtensionPattern(string searchPatternExpression)
    {
        return ExtensionPatternCache.GetOrAdd(searchPatternExpression,
            pattern => new Regex(pattern, RegexOptions.IgnoreCase | RegexOptions.Compiled, Parser.RegexTimeout));
    }

    /// <summary>
    /// Check if the file matches the pattern and exclude macOS metadata files
    /// </summary>
    private static bool HasWantedExtension(string fileName, string fileExtension, Regex pattern)
    {
        return pattern.IsMatch(fileExtension) && !fileName.StartsWith(Parser.MacOsMetadataFileStartsWith);
    }



    /// <summary>
    /// Returns a list of folders from end of fullPath to rootPath. If a file is passed at the end of the fullPath, it will be ignored.
    ///
    /// Example) (C:/Manga/, C:/Manga/Love Hina/Specials/Omake/) returns [Omake, Specials, Love Hina]
    /// </summary>
    /// <param name="rootPath"></param>
    /// <param name="fullPath"></param>
    /// <returns></returns>
    public IEnumerable<string> GetFoldersTillRoot(string rootPath, string fullPath)
    {
        var separator = FileSystem.Path.AltDirectorySeparatorChar;
        if (fullPath.Contains(FileSystem.Path.DirectorySeparatorChar))
        {
            fullPath = fullPath.Replace(FileSystem.Path.DirectorySeparatorChar, FileSystem.Path.AltDirectorySeparatorChar);
        }

        if (rootPath.Contains(Path.DirectorySeparatorChar))
        {
            rootPath = rootPath.Replace(FileSystem.Path.DirectorySeparatorChar, FileSystem.Path.AltDirectorySeparatorChar);
        }

        var path = fullPath.EndsWith(separator) ? fullPath.Substring(0, fullPath.Length - 1) : fullPath;
        var root = rootPath.EndsWith(separator) ? rootPath.Substring(0, rootPath.Length - 1) : rootPath;
        var paths = new List<string>();
        // If a file is at the end of the path, remove it before we start processing folders
        if (FileSystem.Path.GetExtension(path) != string.Empty)
        {
            path = path.Substring(0, path.LastIndexOf(separator));
        }

        while (FileSystem.Path.GetDirectoryName(path) != Path.GetDirectoryName(root))
        {
            var folder = FileSystem.DirectoryInfo.New(path).Name;
            paths.Add(folder);
            path = path.Substring(0, path.LastIndexOf(separator));
        }

        return paths;
    }

    /// <summary>
    /// Does Directory Exist
    /// </summary>
    /// <param name="directory"></param>
    /// <returns></returns>
    public bool Exists(string directory)
    {
        var di = FileSystem.DirectoryInfo.New(directory);
        return di.Exists;
    }

    /// <summary>
    /// Get files given a path.
    /// </summary>
    /// <remarks>This will automatically filter out restricted files, like MacOsMetadata files</remarks>
    /// <param name="path"></param>
    /// <param name="fileNameRegex">An optional regex string to search against. Will use file path to match against.</param>
    /// <param name="searchOption">Defaults to top level directory only, can be given all to provide recursive searching</param>
    /// <returns></returns>
    public IEnumerable<string> GetFiles(string path, string fileNameRegex = "", SearchOption searchOption = SearchOption.TopDirectoryOnly)
    {
        if (!FileSystem.Directory.Exists(path))
            yield break; // Use yield break to exit the iterator early

        Regex? reSearchPattern = null;
        if (!string.IsNullOrEmpty(fileNameRegex))
        {
            // Compile the regex for better performance when used frequently
            reSearchPattern = new Regex(fileNameRegex, RegexOptions.IgnoreCase | RegexOptions.Compiled, Parser.RegexTimeout);
        }

        // Enumerate files lazily
        foreach (var file in FileSystem.Directory.EnumerateFiles(path, "*", searchOption))
        {
            var fileName = FileSystem.Path.GetFileName(file);

            // Exclude macOS metadata files
            if (fileName.StartsWith(Parser.MacOsMetadataFileStartsWith))
                continue;

            // If a regex is provided, match the file name against it
            if (reSearchPattern != null && !reSearchPattern.IsMatch(fileName))
                continue;

            yield return file; // Yield each matching file as it's found
        }
    }


    /// <summary>
    /// Copies a file into a directory. Does not maintain parent folder of file.
    /// Will create target directory if doesn't exist. Automatically overwrites what is there.
    /// </summary>
    /// <param name="fullFilePath"></param>
    /// <param name="targetDirectory"></param>
    public void CopyFileToDirectory(string fullFilePath, string targetDirectory)
    {
        try
        {
            var fileInfo = FileSystem.FileInfo.New(fullFilePath);
            if (!fileInfo.Exists) return;

            ExistOrCreate(targetDirectory);
            fileInfo.CopyTo(FileSystem.Path.Join(targetDirectory, fileInfo.Name), true);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "There was a critical error when copying {File} to {Directory}", fullFilePath, targetDirectory);
        }
    }

    /// <summary>
    /// Copies all files and subdirectories within a directory to a target location
    /// </summary>
    /// <param name="sourceDirName">Directory to copy from. Does not copy the parent folder</param>
    /// <param name="destDirName">Destination to copy to. Will be created if doesn't exist</param>
    /// <param name="searchPattern">Defaults to all files</param>
    /// <returns>If was successful</returns>
    /// <exception cref="DirectoryNotFoundException">Thrown when source directory does not exist</exception>
    public bool CopyDirectoryToDirectory(string? sourceDirName, string destDirName, string searchPattern = "")
    {
        if (string.IsNullOrEmpty(sourceDirName)) return false;

        // Get the subdirectories for the specified directory.
        var dir = FileSystem.DirectoryInfo.New(sourceDirName);

        if (!dir.Exists)
        {
            throw new DirectoryNotFoundException(
                "Source directory does not exist or could not be found: "
                + sourceDirName);
        }

        var dirs = dir.GetDirectories();

        // If the destination directory doesn't exist, create it.
        ExistOrCreate(destDirName);

        // Get the files in the directory and copy them to the new location.
        var files = GetFilesWithExtension(dir.FullName, searchPattern).Select(n => FileSystem.FileInfo.New(n));
        foreach (var file in files)
        {
            var tempPath = FileSystem.Path.Combine(destDirName, file.Name);
            file.CopyTo(tempPath, false);
        }

        // If copying subdirectories, copy them and their contents to new location.
        foreach (var subDir in dirs)
        {
            var tempPath = FileSystem.Path.Combine(destDirName, subDir.Name);
            CopyDirectoryToDirectory(subDir.FullName, tempPath);
        }

        return true;
    }

    /// <summary>
    /// Checks if the root path of a path exists or not.
    /// </summary>
    /// <param name="path"></param>
    /// <returns></returns>
    public bool IsDriveMounted(string path)
    {
        return FileSystem.DirectoryInfo.New(FileSystem.Path.GetPathRoot(path) ?? string.Empty).Exists;
    }


    /// <summary>
    /// Checks if the root path of a path is empty or not.
    /// </summary>
    /// <param name="path"></param>
    /// <returns></returns>
    public bool IsDirectoryEmpty(string path)
    {
        return FileSystem.Directory.Exists(path) && !FileSystem.Directory.EnumerateFileSystemEntries(path).Any();
    }

    public string[] GetFilesWithExtension(string path, string searchPatternExpression = "")
    {
        if (searchPatternExpression != string.Empty)
        {
            return GetFilesWithCertainExtensions(path, searchPatternExpression).ToArray();
        }

        return !FileSystem.Directory.Exists(path) ? [] : FileSystem.Directory.GetFiles(path);
    }

    /// <summary>
    /// Returns the total number of bytes for a given set of full file paths
    /// </summary>
    /// <param name="paths"></param>
    /// <returns>Total bytes</returns>
    public long GetTotalSize(IEnumerable<string> paths)
    {
        return paths.Sum(path => FileSystem.FileInfo.New(path).Length);
    }

    /// <summary>
    /// Returns true if the path exists and is a directory. If path does not exist, this will create it. Returns false in all fail cases.
    /// </summary>
    /// <param name="directoryPath"></param>
    /// <returns></returns>
    public bool ExistOrCreate(string directoryPath)
    {
        var di = FileSystem.DirectoryInfo.New(directoryPath);
        if (di.Exists) return true;
        try
        {
            FileSystem.Directory.CreateDirectory(directoryPath);
        }
        catch (Exception)
        {
            return false;
        }
        return true;
    }

    /// <summary>
    /// Deletes all files within the directory, then the directory itself.
    /// </summary>
    /// <param name="directoryPath"></param>
    public void ClearAndDeleteDirectory(string directoryPath)
    {
        if (!FileSystem.Directory.Exists(directoryPath)) return;

        var di = FileSystem.DirectoryInfo.New(directoryPath);

        ClearDirectory(directoryPath);

        di.Delete(true);
    }

    /// <summary>
    /// Deletes all files and folders within the directory path
    /// </summary>
    /// <param name="directoryPath"></param>
    /// <returns></returns>
    public void ClearDirectory(string directoryPath)
    {
        directoryPath = directoryPath.Replace(Environment.NewLine, string.Empty);
        var di = FileSystem.DirectoryInfo.New(directoryPath);
        if (!di.Exists) return;
        try
        {
            foreach (var file in di.EnumerateFiles())
            {
                if (!file.Exists) continue;
                try
                {
                    file.Delete();
                }
                catch (Exception)
                {
                    /* Swallow exceptions where file is used by another process. This usually happens in dev */
                }
            }
            foreach (var dir in di.EnumerateDirectories())
            {
                if (!dir.Exists) continue;
                try
                {
                    dir.Delete(true);
                }
                catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException || ex is DirectoryNotFoundException)
                {
                    // A chapter cache can be re-created (or partially removed) by a live reader
                    // between enumeration and delete; skip it and let the next cleanup take it.
                    _logger.LogWarning(ex, "[ClearDirectory] Could not delete {DirectoryPath}, skipping", dir.FullName);
                }
            }
        }
        catch (UnauthorizedAccessException ex)
        {
            _logger.LogError(ex, "[ClearDirectory] Could not delete {DirectoryPath} due to permission issue", directoryPath);
        }

    }

    /// <summary>
    /// Copies files to a destination directory. If the destination directory doesn't exist, this will create it.
    /// </summary>
    /// <remarks>If a file already exists in dest, this will rename as (2). It does not support multiple iterations of this. Overwriting is not supported.</remarks>
    /// <param name="filePaths"></param>
    /// <param name="directoryPath"></param>
    /// <param name="prepend">An optional string to prepend to the target file's name</param>
    /// <returns></returns>
    public bool CopyFilesToDirectory(IEnumerable<string> filePaths, string directoryPath, string prepend = "")
    {
        ExistOrCreate(directoryPath);
        string? currentFile = null;
        try
        {
            foreach (var file in filePaths)
            {
                currentFile = file;

                if (!FileSystem.File.Exists(file))
                {
                    _logger.LogError("Unable to copy {File} to {DirectoryPath} as it doesn't exist", file, directoryPath);
                    continue;
                }
                var fileInfo = FileSystem.FileInfo.New(file);
                var targetFile = FileSystem.FileInfo.New(RenameFileForCopy(file, directoryPath, prepend));

                fileInfo.CopyTo(FileSystem.Path.Join(directoryPath, targetFile.Name));
            }
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Unable to copy {File} to {DirectoryPath}", currentFile, directoryPath);
            return false;
        }

        return true;
    }

    /// <summary>
    /// Copies files to a destination directory. If the destination directory doesn't exist, this will create it.
    /// </summary>
    /// <remarks>If a file already exists in dest, this will rename as (2). It does not support multiple iterations of this. Overwriting is not supported.</remarks>
    /// <param name="filePaths"></param>
    /// <param name="directoryPath"></param>
    /// <param name="newFilenames">A list that matches one to one with filePaths. Each filepath will be renamed to newFilenames</param>
    /// <returns></returns>
    public bool CopyFilesToDirectory(IEnumerable<string> filePaths, string directoryPath, IList<string> newFilenames)
    {
        ExistOrCreate(directoryPath);
        string? currentFile = null;
        var index = 0;
        try
        {
            foreach (var file in filePaths)
            {
                currentFile = file;

                if (!FileSystem.File.Exists(file))
                {
                    _logger.LogError("Unable to copy {File} to {DirectoryPath} as it doesn't exist", file, directoryPath);
                    continue;
                }
                var fileInfo = FileSystem.FileInfo.New(file);
                var targetFile = FileSystem.FileInfo.New(RenameFileForCopy(newFilenames[index] + fileInfo.Extension, directoryPath));

                fileInfo.CopyTo(FileSystem.Path.Join(directoryPath, targetFile.Name));
                index++;
            }
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Unable to copy {File} to {DirectoryPath}", currentFile, directoryPath);
            return false;
        }

        return true;
    }

    /// <summary>
    /// Generates the combined filepath given a prepend (optional), output directory path, and a full input file path.
    /// If the output file already exists, will append (1), (2), etc until it can be written out
    /// </summary>
    /// <param name="fileToCopy"></param>
    /// <param name="directoryPath"></param>
    /// <param name="prepend"></param>
    /// <returns></returns>
    private string RenameFileForCopy(string fileToCopy, string directoryPath, string prepend = "")
    {
        while (true)
        {
            var fileInfo = FileSystem.FileInfo.New(fileToCopy);
            var filename = prepend + fileInfo.Name;

            var targetFile = FileSystem.FileInfo.New(FileSystem.Path.Join(directoryPath, filename));
            if (!targetFile.Exists)
            {
                return targetFile.FullName;
            }

            var noExtension = FileSystem.Path.GetFileNameWithoutExtension(fileInfo.Name);
            if (FileCopyAppend.IsMatch(noExtension))
            {
                var match = FileCopyAppend.Match(noExtension).Value;
                var matchNumber = match.Replace("(", string.Empty).Replace(")", string.Empty);
                noExtension = noExtension.Replace(match, $"({int.Parse(matchNumber) + 1})");
            }
            else
            {
                noExtension += " (1)";
            }

            var newFilename = prepend + noExtension + FileSystem.Path.GetExtension(fileInfo.Name);
            fileToCopy = FileSystem.Path.Join(directoryPath, newFilename);
        }
    }

    /// <summary>
    /// Lists all directories in a root path. Will exclude Hidden or System directories.
    /// </summary>
    /// <param name="rootPath"></param>
    /// <returns></returns>
    public IEnumerable<DirectoryDto> ListDirectory(string rootPath)
    {
        if (!FileSystem.Directory.Exists(rootPath)) return ImmutableList<DirectoryDto>.Empty;

        var di = FileSystem.DirectoryInfo.New(rootPath);
        var dirs = di.GetDirectories()
            .Where(dir => !(dir.Attributes.HasFlag(FileAttributes.Hidden) || dir.Attributes.HasFlag(FileAttributes.System)
                            || Parser.IsExcludedFolderName(dir.Name)))
            .Select(d => new DirectoryDto()
            {
                Name = d.Name,
                FullPath = d.FullName,
            })
            .OrderBy(s => s.Name)
            .ToImmutableList();

        return dirs;
    }

    /// <summary>
    /// Reads a file's into byte[]. Returns empty array if file doesn't exist.
    /// </summary>
    /// <param name="path"></param>
    /// <returns></returns>
    public async Task<byte[]> ReadFileAsync(string path)
    {
        if (!FileSystem.File.Exists(path)) return Array.Empty<byte>();
        return await FileSystem.File.ReadAllBytesAsync(path);
    }


    /// <summary>
    /// Finds the highest directories from a set of file paths. Does not return the root path, will always select the highest non-root path.
    /// </summary>
    /// <remarks>If the file paths do not contain anything from libraryFolders, this returns an empty dictionary back</remarks>
    /// <param name="libraryFolders">List of top level folders which files belong to</param>
    /// <param name="filePaths">List of file paths that belong to libraryFolders</param>
    /// <returns></returns>
    public Dictionary<string, string> FindHighestDirectoriesFromFiles(IEnumerable<string> libraryFolders, IList<string> filePaths)
    {
        var stopLookingForDirectories = false;
        var dirs = new Dictionary<string, string>();
        foreach (var folder in libraryFolders.Select(Parser.NormalizePath))
        {
            if (stopLookingForDirectories) break;
            foreach (var file in filePaths.Select(Parser.NormalizePath))
            {
                if (!file.IsInsideFolder(folder)) continue;

                var parts = GetFoldersTillRoot(folder, file).ToList();
                if (parts.Count == 0)
                {
                    // Break from all loops, we done, just scan folder.Path (library root)
                    dirs.Add(folder, string.Empty);
                    stopLookingForDirectories = true;
                    break;
                }

                var fullPath =Parser.NormalizePath(Path.Join(folder, parts[parts.Count - 1]));
                dirs.TryAdd(fullPath, string.Empty);
            }
        }

        return dirs;
    }

    /// <summary>
    /// Finds the lowest directory from a set of file paths. Does not return the root path, will always select the lowest non-root path.
    /// </summary>
    /// <remarks>If the file paths do not contain anything from libraryFolders, this returns null.</remarks>
    /// <param name="libraryFolders">List of top level folders which files belong to</param>
    /// <param name="filePaths">List of file paths that belong to libraryFolders</param>
    /// <returns>Lowest non-root path, or null if not found</returns>
    public string? FindLowestDirectoriesFromFiles(IList<string> libraryFolders, IList<string> filePaths)
    {
        // Normalize the file paths only once
        var normalizedFilePaths = filePaths.Select(Parser.NormalizePath).ToList();

        // Use a list to store all directories for comparison
        var dirs = new List<string>();

        // Iterate through each library folder and collect matching directories
        foreach (var normalizedFolder in libraryFolders.Select(Parser.NormalizePath))
        {
            foreach (var file in normalizedFilePaths)
            {
                if (!file.IsInsideFolder(normalizedFolder)) continue;

                var lowestPath = Path.GetDirectoryName(file);
                if (!string.IsNullOrEmpty(lowestPath))
                {
                    dirs.Add(Parser.NormalizePath(lowestPath)); // Add to list
                }
            }
        }

        if (dirs.Count == 0)
        {
            return null; // No directories found
        }

        // Now find the deepest common directory among all paths
        var commonPath = dirs.Aggregate(GetDeepestCommonPath); // Use new method to get deepest path

        return libraryFolders.Any(commonPath.IsInsideFolder) ? commonPath : null;
    }

    public static string GetDeepestCommonPath(string path1, string path2)
    {
        var parts1 = path1.Split(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        var parts2 = path2.Split(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);

        // Get the longest matching parts, ensuring that deeper parts in hierarchy are considered
        var commonParts = parts1.Zip(parts2, (p1, p2) => p1 == p2 ? p1 : null)
            .TakeWhile(part => part != null)
            .ToArray();

        return Parser.NormalizePath(string.Join(Path.DirectorySeparatorChar.ToString(), commonParts));
    }


    /// <summary>
    /// Gets a set of directories from the folder path. Automatically excludes directories that shouldn't be in scope.
    /// </summary>
    /// <param name="folderPath"></param>
    /// <returns>List of directory paths, empty if path doesn't exist</returns>
    public IEnumerable<string> GetDirectories(string folderPath)
    {
        if (!FileSystem.Directory.Exists(folderPath)) return ImmutableArray<string>.Empty;
        return FileSystem.Directory.GetDirectories(folderPath)
            .Where(path => !Parser.IsExcludedFolderName(FileSystem.Path.GetFileName(path)));
    }

    /// <summary>
    /// Gets a set of directories from the folder path. Automatically excludes directories that shouldn't be in scope.
    /// </summary>
    /// <param name="folderPath"></param>
    /// <param name="matcher">A set of glob rules that will filter directories out</param>
    /// <returns>List of directory paths, empty if path doesn't exist</returns>
    public IEnumerable<string> GetDirectories(string folderPath, GlobMatcher? matcher)
    {
        if (matcher == null) return GetDirectories(folderPath);

        return GetDirectories(folderPath)
            .Where(folder => !matcher.ExcludeMatches(
                $"{FileSystem.DirectoryInfo.New(folder).Name}{FileSystem.Path.AltDirectorySeparatorChar}"));
    }

    public async Task<FolderTree> ListFolderTreeAsync(string folderPath, string fileTypes, GlobMatcher? matcher,
        Func<string, Task> onFolderListed, bool withRootFiles = false)
    {
        var root = Parser.NormalizePath(folderPath);
        var tree = new FolderTree(root);
        if (!Exists(folderPath))
        {
            if (withRootFiles)
            {
                tree.AddRootFiles([]);
            }
            return tree;
        }

        var pattern = GetExtensionPattern(fileTypes);
        var timings = new ListingTimings();
        var totalWatch = Stopwatch.StartNew();

        var rootListing = ListFolder(folderPath, pattern, matcher, withRootFiles, timings);
        if (withRootFiles)
        {
            tree.AddRootFiles(rootListing.Files);
        }

        // Folders are listed parent first, in listing order, so folders of equal length sort as they always have
        var pending = new Stack<(string Folder, string Parent)>();
        PushSubfolders(pending, rootListing.Subfolders, root);

        while (pending.Count > 0)
        {
            var (folder, parent) = pending.Pop();
            var key = Parser.NormalizePath(folder);
            try
            {
                var listing = ListFolder(folder, pattern, matcher, true, timings);
                tree.Add(key, parent, listing.Files);
                PushSubfolders(pending, listing.Subfolders, key);
            }
            catch (DirectoryNotFoundException)
            {
                tree.Add(key, parent, []);
            }
            catch (Exception ex) when (ex is UnauthorizedAccessException or IOException)
            {
                // Kept in the tree, the scanner needs it to keep the series inside
                _logger.LogWarning(ex, "Could not list {Folder}, skipping everything inside it", folder);
                tree.AddUnreadable(key, parent, ex);
            }

            var eventStart = Stopwatch.GetTimestamp();
            await onFolderListed(key);
            timings.EventTicks += Stopwatch.GetTimestamp() - eventStart;
        }

        LogListing(tree, totalWatch.ElapsedMilliseconds, timings);
        return tree;
    }

    private static void PushSubfolders(Stack<(string Folder, string Parent)> pending, List<string> subfolders, string parent)
    {
        for (var i = subfolders.Count - 1; i >= 0; i--)
        {
            pending.Push((subfolders[i], parent));
        }
    }

    public FolderCheckDto CheckFolder(string path, IEnumerable<string> excludePatterns, LibraryType libraryType,
        CancellationToken ct = default)
    {
        var watch = Stopwatch.StartNew();
        if (string.IsNullOrWhiteSpace(path) || !Exists(path)) return new FolderCheckDto { Path = path };

        var matcher = new GlobMatcher();
        foreach (var pattern in excludePatterns.Where(p => !string.IsNullOrWhiteSpace(p)))
        {
            matcher.AddExclude(pattern);
        }

        var groups = Enum.GetValues<FileTypeGroup>()
            .Select(g => (Group: g, Pattern: GetExtensionPattern(g.GetRegex())))
            .ToList();

        var counts = new Dictionary<FileTypeGroup, (int Count, int Excluded)>();
        var total = 0;
        var capped = false;
        var unreadableFolders = 0;
        var rootHasEntries = false;
        var hasFilesAtRoot = false;

        var pending = new Stack<(string Folder, bool Excluded, bool IsRoot)>();
        pending.Push((path, false, true));

        while (!capped && pending.TryPop(out var item))
        {
            var isRoot = item.IsRoot;
            try
            {
                foreach (var folder in FileSystem.Directory.EnumerateDirectories(item.Folder))
                {
                    if (IsCapped()) break;

                    rootHasEntries |= isRoot;
                    PushFolder(folder, item.Excluded);
                }

                if (capped) continue;

                foreach (var file in FileSystem.Directory.EnumerateFiles(item.Folder))
                {
                    if (IsCapped()) break;

                    rootHasEntries |= isRoot;
                    var name = FileSystem.Path.GetFileName(file);
                    if (GroupOf(name) is not { } group) continue;
                    if (isRoot)
                    {
                        hasFilesAtRoot = true;
                        continue;
                    }

                    var (count, excludedCount) = counts.GetValueOrDefault(group);
                    var isExcluded = item.Excluded || matcher.ExcludeMatches(name);
                    counts[group] = (count + 1, excludedCount + (isExcluded ? 1 : 0));
                    total++;
                }
            }
            catch (Exception ex) when (isRoot && ex is UnauthorizedAccessException or IOException)
            {
                // The exception message carries the path, which comes from the request
#pragma warning disable S6667
                _logger.LogDebug("Could not list a root for the folder check: {Error}", ex.GetType().Name);
#pragma warning restore S6667
                return new FolderCheckDto { Path = path, Exists = true };
            }
            catch (Exception ex) when (ex is UnauthorizedAccessException or IOException)
            {
#pragma warning disable S6667
                _logger.LogDebug("Could not list a folder for the folder check: {Error}", ex.GetType().Name);
#pragma warning restore S6667
                unreadableFolders++;
            }
        }

        if (!rootHasEntries && !capped) return new FolderCheckDto { Path = path, Exists = true, Readable = true, IsEmpty = true };

        return new FolderCheckDto
        {
            Path = path,
            Exists = true,
            Readable = true,
            HasFilesAtRoot = hasFilesAtRoot,
            FileCounts = counts
                .OrderBy(c => c.Key)
                .Select(c => new FolderCheckDto.FileTypeCountDto(c.Key, c.Value.Count, c.Value.Excluded))
                .ToList(),
            CountCapped = capped,
            TimedOut = capped && total < MaxCheckedFiles,
            UnreadableFolderCount = unreadableFolders,
        };

        bool IsCapped()
        {
            if (total < MaxCheckedFiles && watch.Elapsed <= MaxCheckTime && !ct.IsCancellationRequested) return false;
            capped = true;
            return true;
        }

        void PushFolder(string folder, bool parentExcluded)
        {
            var name = FileSystem.Path.GetFileName(folder);
            if (Parser.IsExcludedFolderName(name)) return;

            var excluded = parentExcluded || matcher.ExcludeMatches($"{name}{FileSystem.Path.AltDirectorySeparatorChar}");
            pending.Push((folder, excluded, false));
        }

        // The scanner drops cover.jpg and folder.jpg outside Image libraries, counting them would ask the admin to turn on Images for nothing
        FileTypeGroup? GroupOf(string name) => Parser.IsSkippedCoverImage(name, libraryType)
            ? null
            : groups
                .Where(g => HasWantedExtension(name, FileSystem.Path.GetExtension(name), g.Pattern))
                .Select(g => (FileTypeGroup?) g.Group)
                .FirstOrDefault();
    }

    private FolderListing ListFolder(string folder, Regex pattern, GlobMatcher? matcher, bool withFiles, ListingTimings timings)
    {
        var start = Stopwatch.GetTimestamp();
        long stampTicks = 0;
        var subfolders = new List<string>();
        var files = new List<FileStamp>();


        // We need to list directories instead of file info to prevent UnauthorizedAccessException for
        // macOS metadata exFAT/FAT that can't be read inside a docker container by default
        foreach (var path in FileSystem.Directory.EnumerateDirectories(folder))
        {
            var name = FileSystem.Path.GetFileName(path);
            if (Parser.IsExcludedFolderName(name)) continue;

            if (matcher != null && matcher.ExcludeMatches($"{name}{FileSystem.Path.AltDirectorySeparatorChar}")) continue;

            subfolders.Add(FileSystem.Path.Join(folder, name));
        }

        if (withFiles)
        {
            foreach (var path in FileSystem.Directory.EnumerateFiles(folder))
            {
                var name = FileSystem.Path.GetFileName(path);
                if (!HasWantedExtension(name, FileSystem.Path.GetExtension(name), pattern)) continue;
                if (matcher != null && matcher.ExcludeMatches(name)) continue;

                var stampStart = Stopwatch.GetTimestamp();
                files.Add(StampFile(path));
                stampTicks += Stopwatch.GetTimestamp() - stampStart;
            }
        }

        // Linux file systems list entries in no fixed order and the scanner groups files in the order it meets them
        subfolders.Sort(CompareNames);
        files.Sort((a, b) => CompareNames(a.Path, b.Path));

        var elapsed = Stopwatch.GetTimestamp() - start;
        timings.StampTicks += stampTicks;
        timings.EntryTicks += elapsed - stampTicks;
        if (withFiles)
        {
            timings.FolderMs.Add(Stopwatch.GetElapsedTime(start).TotalMilliseconds);
            if (elapsed > timings.SlowestTicks)
            {
                timings.SlowestTicks = elapsed;
                timings.SlowestFolder = folder;
            }
        }

        return new FolderListing(subfolders, files);
    }

    private FileStamp StampFile(string path)
    {
        var file = FileSystem.FileInfo.New(path);
        return new FileStamp(file.FullName, file.Length, file.LastWriteTimeUtc);
    }

    private static int CompareNames(string a, string b)
    {
        var ignoringCase = StringComparer.OrdinalIgnoreCase.Compare(a, b);
        return ignoringCase != 0 ? ignoringCase : StringComparer.Ordinal.Compare(a, b);
    }

    private void LogListing(FolderTree tree, long elapsedMs, ListingTimings timings)
    {
        if (!_logger.IsEnabled(LogLevel.Debug)) return;

        var folderMs = timings.FolderMs.Order().ToList();
        _logger.LogDebug("[DirectoryService] Listed {Root} in {ElapsedMs} ms: {FolderCount} folders, {FileCount} files, {UnreadableCount} unreadable. " +
                         "entries {EntriesMs} ms, stamps {StampsMs} ms, events {EventsMs} ms. " +
                         "Per folder p50 {P50Ms} ms, p95 {P95Ms} ms, max {MaxMs} ms ({SlowestFolder})",
            tree.Root, elapsedMs, tree.Folders.Count, tree.FileCount, tree.UnreadableFolders.Count,
            TicksToMs(timings.EntryTicks), TicksToMs(timings.StampTicks), TicksToMs(timings.EventTicks),
            Percentile(folderMs, 0.5), Percentile(folderMs, 0.95), folderMs.Count == 0 ? 0 : Math.Round(folderMs[^1], 1),
            Parser.NormalizePath(timings.SlowestFolder));
    }

    private static long TicksToMs(long ticks) => (long) Stopwatch.GetElapsedTime(0, ticks).TotalMilliseconds;

    private static double Percentile(List<double> sorted, double percentile)
    {
        if (sorted.Count == 0) return 0;
        return Math.Round(sorted[(int) Math.Ceiling(percentile * sorted.Count) - 1], 1);
    }

    /// <summary>
    /// Returns the parent directories name for a file or folder. Empty string is path is not valid.
    /// </summary>
    /// <param name="fileOrFolder"></param>
    /// <returns></returns>
    public string GetParentDirectoryName(string fileOrFolder)
    {
        try
        {
            return Parser.NormalizePath(Directory.GetParent(fileOrFolder)?.FullName);
        }
        catch (Exception)
        {
            return string.Empty;
        }
    }

    /// <summary>
    /// Lists the library files in a folder, with the size and write time the directory listing returned
    /// </summary>
    /// <param name="searchOption">AllDirectories also lists subfolders, skipping excluded ones</param>
    public IList<FileStamp> ScanFiles(string folderPath, string fileTypes, GlobMatcher? matcher = null,
        SearchOption searchOption = SearchOption.AllDirectories)
    {
        var files = new List<FileStamp>();
        if (!Exists(folderPath)) return files;

        var pattern = GetExtensionPattern(fileTypes);
        var directoriesToProcess = new Stack<string>();
        directoriesToProcess.Push(folderPath);

        while (directoriesToProcess.Count > 0)
        {
            var currentDirectory = directoriesToProcess.Pop();

            // Lookup file info only after filtering
            files.AddRange(FileSystem.Directory.EnumerateFiles(currentDirectory)
                .Where(file => HasWantedExtension(FileSystem.Path.GetFileName(file), FileSystem.Path.GetExtension(file), pattern))
                .Where(file => matcher == null || !matcher.ExcludeMatches(FileSystem.Path.GetFileName(file)))
                .Select(StampFile));

            if (searchOption == SearchOption.TopDirectoryOnly) continue;

            foreach (var subdirectory in GetDirectories(currentDirectory, matcher))
            {
                directoriesToProcess.Push(subdirectory);
            }
        }

        return files;
    }



    /// <summary>
    /// Recursively scans files and applies an action on them. This uses as many cores the underlying PC has to speed
    /// up processing.
    /// NOTE: This is no longer parallel due to user's machines locking up
    /// </summary>
    /// <param name="root">Directory to scan</param>
    /// <param name="action">Action to apply on file path</param>
    /// <param name="searchPattern">Regex pattern to search against</param>
    /// <param name="logger"></param>
    /// <exception cref="ArgumentException"></exception>
    public int TraverseTreeParallelForEach(string root, Action<string> action, string searchPattern, ILogger logger)
    {
        //Count of files traversed and timer for diagnostic output
        var fileCount = 0;


        // Data structure to hold names of subfolders to be examined for files.
        var dirs = new Stack<string>();

        if (!FileSystem.Directory.Exists(root)) {
            throw new ArgumentException("The directory doesn't exist");
        }

        dirs.Push(root);

        while (dirs.Count > 0) {
            var currentDir = dirs.Pop();
            IEnumerable<string> subDirs;
            string[] files;

            try {
                subDirs = GetDirectories(currentDir);
            }
            // Thrown if we do not have discovery permission on the directory.
            catch (UnauthorizedAccessException e) {
                logger.LogCritical(e, "Unauthorized access on {Directory}", currentDir);
                continue;
            }
            // Thrown if another process has deleted the directory after we retrieved its name.
            catch (DirectoryNotFoundException e) {
                logger.LogCritical(e, "Directory not found on {Directory}", currentDir);
                continue;
            }

            try {
                files = GetFilesWithCertainExtensions(currentDir, searchPattern)
                    .ToArray();
            }
            catch (UnauthorizedAccessException e) {
                logger.LogCritical(e, "Unauthorized access on a file in {Directory}", currentDir);
                continue;
            }
            catch (DirectoryNotFoundException e) {
                logger.LogCritical(e, "Directory not found on a file in {Directory}", currentDir);
                continue;
            }
            catch (IOException e) {
                logger.LogCritical(e, "IO exception on a file in {Directory}", currentDir);
                continue;
            }

            // Execute in parallel if there are enough files in the directory.
            // Otherwise, execute sequentially. Files are opened and processed
            // synchronously but this could be modified to perform async I/O.
            try {
                foreach (var file in files) {
                    action(file);
                    fileCount++;
                }
            }
            catch (AggregateException ae) {
                ae.Handle((ex) => {
                    if (ex is not UnauthorizedAccessException) return false;
                    // Here we just output a message and go on.
                    _logger.LogError(ex, "Unauthorized access on file");
                    return true;
                    // Handle other exceptions here if necessary...

                });
            }

            // Push the subdirectories onto the stack for traversal.
            // This could also be done before handing the files.
            foreach (var str in subDirs)
                dirs.Push(str);
        }

        return fileCount;
    }

    /// <summary>
    /// Attempts to delete the files passed to it. Swallows exceptions.
    /// </summary>
    /// <param name="files">Full path of files to delete</param>
    public void DeleteFiles(IEnumerable<string> files)
    {
        foreach (var file in files)
        {
            try
            {
                FileSystem.FileInfo.New(file).Delete();
            }
            catch (Exception)
            {
                /* Swallow exception */
            }
        }
    }

    public bool DeleteFileQuietly(string path)
    {
        try
        {
            FileSystem.File.Delete(path);
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _logger.LogWarning(ex, "Could not delete {File}", path);
            return false;
        }
    }

    public void CopyFile(string sourcePath, string destinationPath, bool overwrite = true)
    {
        if (!File.Exists(sourcePath))
        {
            throw new FileNotFoundException("Source file not found", sourcePath);
        }

        var destinationDirectory = Path.GetDirectoryName(destinationPath);
        if (string.IsNullOrEmpty(destinationDirectory))
        {
            throw new ArgumentException("Destination path does not contain a directory", nameof(destinationPath));
        }

        if (!Directory.Exists(destinationDirectory))
        {
            FileSystem.Directory.CreateDirectory(destinationDirectory);
        }

        FileSystem.File.Copy(sourcePath, destinationPath, overwrite);
    }

    /// <summary>
    /// Returns the human-readable file size for an arbitrary, 64-bit file size
    /// <remarks>The default format is "0.## XB", e.g. "4.2 KB" or "1.43 GB"</remarks>
    /// </summary>
    /// https://www.somacon.com/p576.php
    /// <param name="bytes"></param>
    /// <returns></returns>
    public static string GetHumanReadableBytes(long bytes)
    {
        // Get absolute value
        var absoluteBytes = (bytes < 0 ? -bytes : bytes);
        // Determine the suffix and readable value
        string suffix;
        double readable;
        switch (absoluteBytes)
        {
            // Exabyte
            case >= 0x1000000000000000:
                suffix = "EB";
                readable = (bytes >> 50);
                break;
            // Petabyte
            case >= 0x4000000000000:
                suffix = "PB";
                readable = (bytes >> 40);
                break;
            // Terabyte
            case >= 0x10000000000:
                suffix = "TB";
                readable = (bytes >> 30);
                break;
            // Gigabyte
            case >= 0x40000000:
                suffix = "GB";
                readable = (bytes >> 20);
                break;
            // Megabyte
            case >= 0x100000:
                suffix = "MB";
                readable = (bytes >> 10);
                break;
            // Kilobyte
            case >= 0x400:
                suffix = "KB";
                readable = bytes;
                break;
            default:
                return bytes.ToString("0 B"); // Byte
        }
        // Divide by 1024 to get fractional value
        readable = (readable / 1024);
        // Return formatted number with suffix
        return readable.ToString("0.## ") + suffix;
    }

    /// <summary>
    /// Removes all files except images from the directory. Includes sub directories.
    /// </summary>
    /// <param name="directoryName">Fully qualified directory</param>
    public void RemoveNonImages(string directoryName)
    {
        DeleteFiles(GetFiles(directoryName, searchOption:SearchOption.AllDirectories).Where(file => !Parser.IsImage(file)));
    }


    /// <summary>
    /// Flattens all files in subfolders to the passed directory recursively.
    ///
    ///
    /// foo<para />
    /// ├── 1.txt<para />
    /// ├── 2.txt<para />
    /// ├── 3.txt<para />
    /// ├── 4.txt<para />
    /// └── bar<para />
    ///     ├── 1.txt<para />
    ///     ├── 2.txt<para />
    ///     └── 5.txt<para />
    ///
    /// becomes:<para />
    /// foo<para />
    /// ├── 1.txt<para />
    /// ├── 2.txt<para />
    /// ├── 3.txt<para />
    /// ├── 4.txt<para />
    ///     ├── bar_1.txt<para />
    ///     ├── bar_2.txt<para />
    ///     └── bar_5.txt<para />
    /// </summary>
    /// <param name="directoryName">Fully qualified Directory name</param>
    public void Flatten(string directoryName)
    {
        if (string.IsNullOrEmpty(directoryName) || !FileSystem.Directory.Exists(directoryName)) return;

        var directory = FileSystem.DirectoryInfo.New(directoryName);

        var index = 0;
        FlattenDirectory(directory, directory, ref index);
    }

    /// <summary>
    /// Checks whether a directory has write permissions
    /// </summary>
    /// <param name="directoryName">Fully qualified path</param>
    /// <returns></returns>
    public async Task<bool> CheckWriteAccess(string directoryName)
    {
        try
        {
            ExistOrCreate(directoryName);
            await FileSystem.File.WriteAllTextAsync(
                FileSystem.Path.Join(directoryName, "test.txt"),
                string.Empty);
        }
        catch (Exception)
        {
            ClearAndDeleteDirectory(directoryName);
            return false;
        }

        ClearAndDeleteDirectory(directoryName);
        return true;
    }


    private static void FlattenDirectory(IFileSystemInfo root, IDirectoryInfo directory, ref int directoryIndex)
    {
        if (!root.FullName.Equals(directory.FullName))
        {
            var fileIndex = 1;

            foreach (var file in directory.EnumerateFiles().OrderByNatural(file => file.FullName))
            {
                if (file.Directory == null) continue;
                var paddedIndex =Parser.PadZeros(directoryIndex + string.Empty);
                // We need to rename the files so that after flattening, they are in the order we found them
                var newName = $"{paddedIndex}_{Parser.PadZeros(fileIndex + string.Empty)}{file.Extension}";
                var newPath = Path.Join(root.FullName, newName);
                if (!File.Exists(newPath)) file.MoveTo(newPath);
                fileIndex++;
            }

            directoryIndex++;
        }

        foreach (var subDirectory in directory.EnumerateDirectories().OrderByNatural(d => d.FullName))
        {
            // We need to check if the directory is not a blacklisted (ie __MACOSX)
            if (Parser.HasBlacklistedFolderInPath(subDirectory.FullName)) continue;

            FlattenDirectory(root, subDirectory, ref directoryIndex);
        }
    }

    /// <summary>
    /// If the file is locked or not existing
    /// </summary>
    /// <param name="filePath"></param>
    /// <returns></returns>
    public static bool IsFileLocked(string filePath)
    {
        try
        {
            if (!File.Exists(filePath)) return false;
            using var stream = new FileStream(filePath, FileMode.Open, FileAccess.Read, FileShare.None);
            return false; // If this works, the file is not locked
        }
        catch (IOException)
        {
            return true; // File is locked by another process
        }
    }
}
