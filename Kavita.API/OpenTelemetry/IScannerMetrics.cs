using System;
using Kavita.Models.Entities.Enums;

namespace Kavita.API.OpenTelemetry;

public enum ScanStep
{
    List,
    Walk,
    Parse,
}

public enum FileOperation
{
    Parse,
    CountPages,
    OpenCover,
    Extract,
}

public interface IScannerMetrics
{
    void StepFinished(ScanStep step, TimeSpan ran, bool libraryScan);
    void SeriesFinished(LibraryType libraryType, bool isNew, TimeSpan ran, bool failed);
    void FileFinished(FileOperation operation, MangaFormat? format, TimeSpan ran, bool failed);
}
