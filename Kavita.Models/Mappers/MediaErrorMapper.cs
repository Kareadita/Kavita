using System;
using AlephMapper;
using Kavita.Models.DTOs.MediaErrors;
using Kavita.Models.Entities;
using Kavita.Models.Entities.Enums;
using Kavita.Models.Parser;

namespace Kavita.Models.Mappers;

public static partial class MediaErrorMapper
{
    [Projectable]
    public static MediaErrorOwner ToOwner(MangaFile source) =>
        new(source.Chapter.Volume.Series.LibraryId, source.Chapter.Volume.SeriesId);

    [Projectable]
    public static MediaErrorDto ToDto(MediaError source) => new()
    {
        Id = source.Id,
        Extension = source.Extension,
        FilePath = source.FilePath,
        Details = source.Details,
        Producer = source.Producer,
        Reason = source.Reason,
        SeriesId = source.SeriesId,
        SeriesName = source.Series == null ? null : source.Series.Name,
        LibraryId = source.LibraryId,
        LibraryName = source.Library == null ? null : source.Library.Name,
        IsDismissed = source.IsDismissed,
        LastSeenUtc = source.LastSeenUtc,
        CreatedUtc = source.CreatedUtc
    };

    [Projectable]
    public static FailedFile ToFailedFile(MediaError source) => new(
        source.FilePath,
        source.Bytes!.Value,
        source.FileLastWriteTimeUtc!.Value);

    [Projectable]
    public static ScanIssueSummaryItemDto ToSummaryItemDto(MediaError source) => new(
        source.FilePath,
        source.Reason,
        source.SeriesId,
        source.Series != null ? source.Series.Name : null);

    [Updatable]
    public static MediaError FromScanIssue(ScanIssue source) => new()
    {
        Details = source.Details,
        Bytes = source.Bytes,
        Reason = source.Reason,
        FilePath = source.Path,
        FileLastWriteTimeUtc = source.LastWriteTimeUtc,
        Extension = System.IO.Path.GetExtension(source.Path).Replace(".", string.Empty).ToUpperInvariant(),
        Producer = MediaErrorProducer.Scanner,
        LastSeenUtc = DateTime.UtcNow
    };
}
