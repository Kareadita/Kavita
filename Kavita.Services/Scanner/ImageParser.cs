using System;
using System.IO;
using System.Linq;
using Kavita.API.Services;
using Kavita.Models.Entities.Enums;
using Kavita.Models.Metadata;
using Kavita.Models.Parser;

namespace Kavita.Services.Scanner;
#nullable enable

public class ImageParser(IDirectoryService directoryService) : DefaultParser(directoryService)
{
    public override ParseInfoResult Parse(string filePath, string rootPath, string libraryRoot, LibraryType type, bool enableMetadata = true, ComicInfo? comicInfo = null)
    {
        if (!IsApplicable(filePath, type)) return ParseInfoResult.SkippedParse();

        var directoryName = directoryService.FileSystem.DirectoryInfo.New(rootPath).Name;
        var fileName = directoryService.FileSystem.Path.GetFileNameWithoutExtension(filePath);
        var ret = new ParserInfo
        {
            Series = string.Empty,
            Volumes = Parser.LooseLeafVolume,
            Chapters = Parser.DefaultChapter,
            ComicInfo = comicInfo,
            Format = MangaFormat.Image,
            Filename = Path.GetFileName(filePath),
            FullFilePath = Parser.NormalizePath(filePath),
            Title = fileName,
            HasEndMarker = Parser.HasEndMarker(fileName)
        };

        ParseFromFallbackFolders(filePath, libraryRoot, LibraryType.Image, ref ret);

        if (IsEmptyOrDefault(ret.Volumes, ret.Chapters))
        {
            ret.IsSpecial = true;
            ret.Volumes = Parser.SpecialVolume;
        }

        // Note that series not directly under library root cannot have images in series root
        // /manga/publisher/series/file 001.jpg doesn't work. Parses to series publisher
        var folders = directoryService.GetFoldersTillRoot(libraryRoot, filePath)
            .Where(f => !Parser.IsSpecial(f, LibraryType.Image))
            .ToList();
        var candidates = folders.Count > 1 ? [.. folders.Skip(1)] : folders;

        // Take the first directory we believe is a series. Or the one closest to library root
        var seriesFolder = candidates.FirstOrDefault(IsSeriesFolder) ?? candidates.LastOrDefault();
        ret.Series = GetSeriesName(seriesFolder ?? directoryName);

        FinalizeNumbers(ret);

        return ParseInfoResult.FromParserInfo(ret);
    }

    /// <summary>
    /// A folder represents the series if it parses a series name or contains no chapter and volume markers
    /// </summary>
    /// <param name="folder"></param>
    /// <returns></returns>
    private static bool IsSeriesFolder(string folder)
    {
        if (Parser.IsSeasonFolder(folder)) return false;
        if (folder.Equals("Specials", StringComparison.OrdinalIgnoreCase)) return false;
        if (!string.IsNullOrEmpty(Parser.ParseSeries(folder, LibraryType.Image))) return true;

        return Parser.IsDefaultChapter(Parser.ParseChapter(folder, LibraryType.Image))
                 && Parser.IsLooseLeafVolume(Parser.ParseVolume(folder, LibraryType.Image));
    }

    private static string GetSeriesName(string folder)
    {
        // Only a volume marker is safe to strip (Btooom! Vol.1), a bare number can be part of the name (Persona 3)
        if (Parser.IsLooseLeafVolume(Parser.ParseVolume(folder, LibraryType.Image))) return Parser.CleanTitle(folder);

        var series = Parser.ParseSeries(folder, LibraryType.Image);
        return string.IsNullOrEmpty(series) ? Parser.CleanTitle(folder) : series;
    }

    /// <summary>
    /// Only applicable for Image files and Image library type
    /// </summary>
    /// <param name="filePath"></param>
    /// <param name="type"></param>
    /// <returns></returns>
    public override bool IsApplicable(string filePath, LibraryType type)
    {
        return type == LibraryType.Image && Parser.IsImage(filePath);
    }
}
