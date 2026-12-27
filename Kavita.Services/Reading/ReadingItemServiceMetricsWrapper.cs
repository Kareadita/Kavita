using System;
using System.Diagnostics;
using Kavita.API.OpenTelemetry;
using Kavita.API.Services;
using Kavita.Models.Entities.Enums;
using Kavita.Models.Images;
using Kavita.Models.Parser;
using Kavita.Services.Scanner;

namespace Kavita.Services.Reading;

public class ReadingItemServiceMetricsWrapper(IScannerMetrics scannerMetrics, ReadingItemService readingItemService): IReadingItemService
{
    public int GetNumberOfPages(string filePath, MangaFormat format) =>
        Measure(FileOperation.CountPages, format, () => readingItemService.GetNumberOfPages(filePath, format), pages => pages == 0);

    public OpenedCover? OpenCover(string filePath, MangaFormat format) =>
        Measure(FileOperation.OpenCover, format, () => readingItemService.OpenCover(filePath, format));

    public void Extract(string fileFilePath, string targetDirectory, MangaFormat format, int imageCount = 1) =>
        Measure(FileOperation.Extract, format, () =>
        {
            readingItemService.Extract(fileFilePath, targetDirectory, format, imageCount);
            return true;
        });

    public ParseFileResult ParseFile(string path, string rootPath, string libraryRoot, LibraryType type, bool enableMetadata) =>
        Measure(FileOperation.Parse, Parser.ParseFormat(path),
            () => readingItemService.ParseFile(path, rootPath, libraryRoot, type, enableMetadata), result => result.IsFailed);

    private T Measure<T>(FileOperation operation, MangaFormat? format, Func<T> action, Func<T, bool>? isFailed = null)
    {
        var sw = Stopwatch.StartNew();
        var failed = true;
        try
        {
            var result = action();
            failed = isFailed?.Invoke(result) ?? false;
            return result;
        }
        finally
        {
            scannerMetrics.FileFinished(operation, format, sw.Elapsed, failed);
        }
    }
}
