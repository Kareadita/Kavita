using System.IO.Abstractions.TestingHelpers;
using Kavita.API.Services;
using Kavita.Database.Tests;
using Kavita.Models.Entities.Enums;
using Kavita.Services.Scanner;
using Microsoft.Extensions.Logging;
using NSubstitute;

namespace Kavita.Services.Tests.Parsers;

public class BookParserTests : AbstractFsTest
{
    private readonly BookParser _parser;
    private readonly ILogger<DirectoryService> _dsLogger = Substitute.For<ILogger<DirectoryService>>();
    private static readonly string RootDirectory = Root + "Books/";

    public BookParserTests()
    {
        var fileSystem = new MockFileSystem();
        fileSystem.AddDirectory(RootDirectory);
        fileSystem.AddFile(RootDirectory + "Harry Potter/Harry Potter - Vol 1.epub", new MockFileData(""));
        fileSystem.AddFile(RootDirectory + "Adam Freeman - Pro ASP.NET Core 6.epub", new MockFileData(""));
        fileSystem.AddFile(RootDirectory + "My Fav Book SP01.epub", new MockFileData(""));
        fileSystem.AddFile(RootDirectory + "Lila and the Winds of War/Lila and the Winds of War.epub", new MockFileData(""));
        fileSystem.AddFile(RootDirectory + "Some Author/Book One.epub", new MockFileData(""));
        fileSystem.AddFile(RootDirectory + "Some Author/Another Book.epub", new MockFileData(""));
        var ds = new DirectoryService(_dsLogger, fileSystem);
        _parser = new BookParser(ds, Substitute.For<IBookService>(), new BasicParser(ds, new ImageParser(ds)));
    }

    #region Parse

    // TODO: I'm not sure how to actually test this as it relies on an epub parser to actually do anything

    /// <summary>
    /// Tests that if there is a Series Folder then Chapter folder, the code appropriately identifies the Series name and Chapter
    /// </summary>
    // [Fact]
    // public void Parse_SeriesWithDirectoryName()
    // {
    //     var actual = _parser.Parse(RootDirectory + "Harry Potter/Harry Potter - Vol 1.epub", RootDirectory + "Birds of Prey/",
    //         RootDirectory, LibraryType.Book, new ComicInfo()
    //         {
    //             Series = "Harry Potter",
    //             Volume = "1"
    //         });
    //
    //     Assert.NotNull(actual);
    //     Assert.Equal("Harry Potter", actual.Series);
    //     Assert.Equal("1", actual.Volumes);
    // }

    /// #5118
    [Theory]
    [InlineData(LibraryType.LightNovel)]
    [InlineData(LibraryType.Book)]
    public void Parse_MetadataDisabled_NoVolumeInFilename_StillParses(LibraryType type)
    {
        const string seriesFolder = "Lila and the Winds of War/";
        var result = _parser.Parse(RootDirectory + seriesFolder + "Lila and the Winds of War.epub",
            RootDirectory + seriesFolder, RootDirectory, type, enableMetadata: false);

        Assert.True(result.Success);
        Assert.NotNull(result.Info);
        Assert.Equal("Lila and the Winds of War", result.Info.Series);
        Assert.Equal(MangaFormat.Epub, result.Info.Format);
    }

    #endregion

    #region IsApplicable
    /// <summary>
    /// Tests that this Parser can only be used on images and Image library type
    /// </summary>
    [Fact]
    public void IsApplicable_Fails_WhenNonMatchingLibraryType()
    {
        Assert.False(_parser.IsApplicable("something.cbz", LibraryType.Manga));
        Assert.False(_parser.IsApplicable("something.cbz", LibraryType.Book));

    }

    /// <summary>
    /// Tests that this Parser can only be used on images and Image library type
    /// </summary>
    [Fact]
    public void IsApplicable_Success_WhenMatchingLibraryType()
    {
        Assert.True(_parser.IsApplicable("something.epub", LibraryType.Image));
    }
    #endregion
}
