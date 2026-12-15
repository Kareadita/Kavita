using System.IO.Abstractions.TestingHelpers;
using Kavita.Database.Tests;
using Kavita.Models.Entities.Enums;
using Kavita.Services.Scanner;
using Microsoft.Extensions.Logging;
using NSubstitute;

namespace Kavita.Services.Tests.Parsers;

public class ImageParserTests : AbstractFsTest
{
    private readonly ImageParser _parser;
    private readonly ILogger<DirectoryService> _dsLogger = Substitute.For<ILogger<DirectoryService>>();
    private static readonly string RootDirectory = Root + "Comics/";

    public ImageParserTests()
    {
        var fileSystem = new MockFileSystem();
        fileSystem.AddDirectory(RootDirectory);
        fileSystem.AddDirectory(RootDirectory + "Birds of Prey (2002)");
        fileSystem.AddFile(RootDirectory + "Birds of Prey/Chapter 01/01.jpg", new MockFileData(""));
        fileSystem.AddFile(RootDirectory + "DC Comics/Birds of Prey/Chapter 01/01.jpg", new MockFileData(""));
        var ds = new DirectoryService(_dsLogger, fileSystem);
        _parser = new ImageParser(ds);
    }

    #region Parse

    /// <summary>
    /// Tests that if there is a Series Folder then Chapter folder, the code appropriately identifies the Series name and Chapter
    /// </summary>
    [Fact]
    public void Parse_SeriesWithDirectoryName()
    {
        var actual = _parser.Parse(RootDirectory + "Birds of Prey/Chapter 01/01.jpg", RootDirectory + "Birds of Prey/",
            RootDirectory, LibraryType.Image, true, null).Info;

        Assert.NotNull(actual);
        Assert.Equal("Birds of Prey", actual.Series);
        Assert.Equal("1", actual.Chapters);
    }

    /// <summary>
    /// Tests that if there is a Series Folder only, the code appropriately identifies the Series name from folder
    /// </summary>
    [Fact]
    public void Parse_SeriesWithNoNestedChapter()
    {
        var actual = _parser.Parse(RootDirectory + "Birds of Prey/Chapter 01 page 01.jpg", RootDirectory,
            RootDirectory, LibraryType.Image, true, null).Info;

        Assert.NotNull(actual);
        Assert.Equal("Birds of Prey", actual.Series);
        Assert.Equal(Parser.DefaultChapter, actual.Chapters);
    }

    /// <summary>
    /// Tests that if there is a Series Folder only, the code appropriately identifies the Series name from folder and everything else as a
    /// </summary>
    [Fact]
    public void Parse_SeriesWithLooseImages()
    {
        var actual = _parser.Parse(RootDirectory + "Birds of Prey/page 01.jpg", RootDirectory,
            RootDirectory, LibraryType.Image, true, null).Info;

        Assert.NotNull(actual);
        Assert.Equal("Birds of Prey", actual.Series);
        Assert.Equal(Parser.DefaultChapter, actual.Chapters);
        Assert.True(actual.IsSpecial);
    }

    [Theory]
    [InlineData("Series Name/Specials/Artbook/01.jpg")]
    [InlineData("Series Name/Specials/Chapter 1/01.jpg")]
    [InlineData("Series Name/Specials/01.jpg")]
    [InlineData("Series Name/specials/Artbook/01.jpg")]
    [InlineData("Publisher/Series Name/Specials/01.jpg")]
    [InlineData("Publisher/Series Name/Chapter 3/01.jpg")]
    [InlineData("Series Name/SP01/01.jpg")]
    [InlineData("Series Name/sp01/01.jpg")]
    [InlineData("Series Name/SP01/Artbook/01.jpg")]
    [InlineData("Series Name/Series Name SP01/01.jpg")]
    [InlineData("Series Name/Specials/SP01/01.jpg")]
    [InlineData("Publisher/Series Name/SP01/01.jpg")]
    [InlineData("Publisher/Series Name/Specials/SP01/01.jpg")]
    public void Parse_SpecialsFolderIsNeverTheSeries(string relativePath)
    {
        var actual = _parser.Parse(RootDirectory + relativePath, RootDirectory,
            RootDirectory, LibraryType.Image, true, null).Info;

        Assert.NotNull(actual);
        Assert.Equal("Series Name", actual.Series);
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
        Assert.False(_parser.IsApplicable("something.cbz", LibraryType.Image));
        Assert.False(_parser.IsApplicable("something.epub", LibraryType.Image));
    }

    /// <summary>
    /// Tests that this Parser can only be used on images and Image library type
    /// </summary>
    [Fact]
    public void IsApplicable_Success_WhenMatchingLibraryType()
    {
        Assert.True(_parser.IsApplicable("something.png", LibraryType.Image));
    }
    #endregion
}
