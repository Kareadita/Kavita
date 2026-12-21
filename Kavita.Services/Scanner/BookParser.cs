using System.IO;
using Kavita.API.Services;
using Kavita.Models.Entities.Enums;
using Kavita.Models.Metadata;
using Kavita.Models.Parser;
using Kavita.Services.Extensions;

namespace Kavita.Services.Scanner;

public class BookParser(IDirectoryService directoryService, IBookService bookService, BasicParser basicParser) : DefaultParser(directoryService)
{
    public override ParseInfoResult Parse(string filePath, string rootPath, string libraryRoot, LibraryType type, bool enableMetadata = true, ComicInfo? comicInfo = null)
    {
        ParserInfo? info;
        if (enableMetadata)
        {
            info = bookService.ParseInfo(filePath);
            if (info == null) return ParseInfoResult.FailedParse();
        }
        else
        {
            var fileName = directoryService.FileSystem.Path.GetFileNameWithoutExtension(filePath);
            info = new ParserInfo
            {
                Filename = Path.GetFileName(filePath),
                Format = MangaFormat.Epub,
                Title = Parser.RemoveExtensionIfSupported(fileName)!,
                FullFilePath = Parser.NormalizePath(filePath),
                Series = Parser.ParseSeries(fileName, type),
                Chapters = Parser.ParseChapter(fileName, type),
                Volumes = Parser.ParseVolume(fileName, type),
                HasEndMarker = Parser.HasEndMarker(fileName)
            };

            // Assume file is not part of a series
            if (string.IsNullOrEmpty(info.Series))
            {
                info.Series = Parser.CleanTitle(fileName, type is LibraryType.Comic);
            }
        }

        info.ComicInfo = comicInfo;

        // We need a special piece of code to override the Series IF there is a special marker in the filename for epub files
        if (info.IsSpecial && info.Volumes is "0" or "0.0" && !string.IsNullOrEmpty(info.ComicInfo?.Series) && info.ComicInfo.Series != info.Series)
        {
            info.Series = info.ComicInfo.Series;
        }

        // This catches when original library type is Manga/Comic and when parsing with non
        if (!Parser.IsLooseLeafVolume(Parser.ParseVolume(info.Series, type)))
        {
            var parsedVolumeFromTitle = Parser.ParseVolume(info.Title, type);
            var parsedVolumeFromSeries = Parser.ParseVolume(info.Series, type);

            var hasVolumeInTitle = !Parser.IsLooseLeafVolume(parsedVolumeFromTitle);
            var hasVolumeInSeries = !Parser.IsLooseLeafVolume(parsedVolumeFromSeries);

            if (string.IsNullOrEmpty(info.ComicInfo?.Volume) && hasVolumeInTitle && (hasVolumeInSeries || string.IsNullOrEmpty(info.Series)))
            {
                // An epub with no series metadata gets its title as the series: "Overlord Vol. 3" becomes series "Overlord", volume 3
                info.Series = Parser.ParseSeries(info.Title, type);
                info.Volumes = parsedVolumeFromTitle;
            }
            else
            {
                var info2 = basicParser.Parse(filePath, rootPath, libraryRoot, LibraryType.Book, enableMetadata, comicInfo).Info;
                info.Merge(info2);

                if (hasVolumeInSeries && info2 != null && Parser.IsLooseLeafVolume(Parser.ParseVolume(info2.Series, type)))
                {
                    // Override the Series name so it groups appropriately
                    info.Series = info2.Series;
                }
            }
        }

        FinalizeNumbers(info);
        ParseExternalIdsFromNotesAndWeblinks(info);

        return ParseInfoResult.FromParserInfo(info);
    }

    /// <summary>
    /// Only applicable for Epub files
    /// </summary>
    /// <param name="filePath"></param>
    /// <param name="type"></param>
    /// <returns></returns>
    public override bool IsApplicable(string filePath, LibraryType type)
    {
        return Parser.IsEpub(filePath);
    }
}
