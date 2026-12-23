using System.Collections.Generic;
using System.Linq;
using AlephMapper;
using Kavita.Models.DTOs;
using Kavita.Models.DTOs.System;
using Kavita.Models.Entities;
using Kavita.Models.Entities.Enums;

namespace Kavita.Models.Mappers;

public static partial class LibraryMapper
{
    public static DirectoryDto ToDirectoryDto(string name, string fullPath) => new()
    {
        Name = name,
        FullPath = fullPath
    };

    public static LibraryFileTypeGroup ToFileTypeGroup(FileTypeGroup source, int libraryId) => new()
    {
        FileTypeGroup = source,
        LibraryId = libraryId
    };

    public static LibraryExcludePattern ToExcludePattern(string source, int libraryId) => new()
    {
        Pattern = source,
        LibraryId = libraryId
    };

    [Projectable]
    public static LiteLibraryDto ToLiteDto(Library source) => new()
    {
        Id = source.Id,
        Name = source.Name,
        Type = source.Type
    };

    [Projectable]
    public static LibraryDto ToDto(Library source) => new()
    {
        LastScanned = source.LastScanned,
        FolderWatchMode = source.FolderWatchMode,
        IncludeInDashboard = source.IncludeInDashboard,
        IncludeInRecommended = source.IncludeInRecommended,
        ManageCollections = source.ManageCollections,
        ManageReadingLists = source.ManageReadingLists,
        IncludeInSearch = source.IncludeInSearch,
        AllowScrobbling = source.AllowScrobbling,
        Folders = source.Folders?.Select(folder => folder.Path).ToList() ?? new List<string>(),
        LibraryFileTypes = source.LibraryFileTypes.Select(type => type.FileTypeGroup).ToList(),
        AllowMetadataMatching = source.AllowMetadataMatching,
        EnableMetadata = source.EnableMetadata,
        RemovePrefixForSortName = source.RemovePrefixForSortName,
        InheritWebLinksFromFirstChapter = source.InheritWebLinksFromFirstChapter,
        DefaultLanguage = source.DefaultLanguage,
        MetadataProvider = source.MetadataProvider,
        Id = source.Id,
        Name = source.Name,
        Type = source.Type,
        ExcludePatterns = source.LibraryExcludePatterns.Select(pattern => pattern.Pattern).ToList(),
        HasCoverImage = source.CoverImageFileId != null
    };
}
