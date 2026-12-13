using System.IO.Abstractions.TestingHelpers;
using Kavita.Database.Tests;
using Kavita.Models.Entities.Enums;
using Kavita.Services.Scanner;
using Microsoft.Extensions.Logging;
using NSubstitute;

namespace Kavita.Services.Tests.Parsers;

public class BasicParserTests : AbstractFsTest
{
    private readonly BasicParser _parser;
    private readonly ILogger<DirectoryService> _dsLogger = Substitute.For<ILogger<DirectoryService>>();
    private readonly string _rootDirectory;

    public BasicParserTests()
    {
        var fileSystem = CreateFileSystem();
        _rootDirectory = Path.Join(DataDirectory, "Books/");
        fileSystem.AddDirectory(_rootDirectory);
        fileSystem.AddFile($"{_rootDirectory}Harry Potter/Harry Potter - Vol 1.epub", new MockFileData(""));

        fileSystem.AddFile($"{_rootDirectory}Accel World/Accel World - Volume 1.cbz", new MockFileData(""));
        fileSystem.AddFile($"{_rootDirectory}Accel World/Accel World - Volume 1 Chapter 2.cbz", new MockFileData(""));
        fileSystem.AddFile($"{_rootDirectory}Accel World/Accel World - Chapter 3.cbz", new MockFileData(""));
        fileSystem.AddFile($"{_rootDirectory}Accel World/Accel World Gaiden SP01.cbz", new MockFileData(""));


        fileSystem.AddFile($"{_rootDirectory}Accel World/cover.png", new MockFileData(""));

        fileSystem.AddFile($"{_rootDirectory}Batman/Batman #1.cbz", new MockFileData(""));

        var ds = new DirectoryService(_dsLogger, fileSystem);
        _parser = new BasicParser(ds, new ImageParser(ds));
    }

    #region Parse_Manga

    /// <summary>
    /// Tests that when there is a loose-leaf cover in the manga library, that it is ignored
    /// </summary>
    [Fact]
    public void Parse_MangaLibrary_JustCover_ShouldReturnNull()
    {
        var result = _parser.Parse($"{_rootDirectory}Accel World/cover.png", $"{_rootDirectory}Accel World/",
            _rootDirectory, LibraryType.Manga);
        Assert.True(result.Success);
        Assert.Null(result.Info);
    }

    /// <summary>
    /// Tests that when there is a loose-leaf cover in the manga library, that it is ignored
    /// </summary>
    [Fact]
    public void Parse_MangaLibrary_OtherImage_ShouldReturnNull()
    {
        var actual = _parser.Parse($"{_rootDirectory}Accel World/page 01.png", $"{_rootDirectory}Accel World/",
            _rootDirectory, LibraryType.Manga).Info;
        Assert.NotNull(actual);
    }

    /// <summary>
    /// Tests that when there is a volume and chapter in filename, it appropriately parses
    /// </summary>
    [Fact]
    public void Parse_MangaLibrary_VolumeAndChapterInFilename()
    {
        var actual = _parser.Parse($"{_rootDirectory}Mujaki no Rakuen/Mujaki no Rakuen Vol12 ch76.cbz", $"{_rootDirectory}Mujaki no Rakuen/",
            _rootDirectory, LibraryType.Manga).Info;
        Assert.NotNull(actual);

        Assert.Equal("Mujaki no Rakuen", actual.Series);
        Assert.Equal("12", actual.Volumes);
        Assert.Equal("76", actual.Chapters);
        Assert.False(actual.IsSpecial);
    }

    [Fact]
    public void Parse_MangaLibrary_ChapterDotOnlyFilename_FallsBackToFolder()
    {
        var actual = _parser.Parse($"{_rootDirectory}Boku no Suki na Hito ga Suki na Hito/Ch. 45.cbz",
            $"{_rootDirectory}Boku no Suki na Hito ga Suki na Hito/",
            _rootDirectory, LibraryType.Manga).Info;
        Assert.NotNull(actual);

        Assert.Equal("Boku no Suki na Hito ga Suki na Hito", actual.Series);
        Assert.Equal(Parser.LooseLeafVolume, actual.Volumes);
        Assert.Equal("45", actual.Chapters);
        Assert.False(actual.IsSpecial);
    }

    [Fact]
    public void Parse_MangaLibrary_EpisodeOnlyFilename_FallsBackToFolder()
    {
        var actual = _parser.Parse($"{_rootDirectory}SSS-Class Revival Hunter/Episode 162.cbz",
            $"{_rootDirectory}SSS-Class Revival Hunter/",
            _rootDirectory, LibraryType.Manga).Info;
        Assert.NotNull(actual);

        Assert.Equal("SSS-Class Revival Hunter", actual.Series);
        Assert.Equal(Parser.LooseLeafVolume, actual.Volumes);
        Assert.Equal("162", actual.Chapters);
        Assert.False(actual.IsSpecial);
    }

    [Fact]
    public void Parse_MangaLibrary_TitleStartingWithNumberRange_KeepsWholeTitle()
    {
        var actual = _parser.Parse($"{_rootDirectory}24-7 Magical Maiden Mimi/24-7 Magical Maiden Mimi.pdf",
            $"{_rootDirectory}24-7 Magical Maiden Mimi/",
            _rootDirectory, LibraryType.Manga).Info;
        Assert.NotNull(actual);

        Assert.Equal("24-7 Magical Maiden Mimi", actual.Series);
    }

    /// <summary>
    /// Tests that when there is a volume in filename, it appropriately parses
    /// </summary>
    [Fact]
    public void Parse_MangaLibrary_JustVolumeInFilename()
    {
        var actual = _parser.Parse($"{_rootDirectory}Shimoneta to Iu Gainen ga Sonzai Shinai Taikutsu na Sekai Man-hen/Vol 1.cbz",
            $"{_rootDirectory}Shimoneta to Iu Gainen ga Sonzai Shinai Taikutsu na Sekai Man-hen/",
            _rootDirectory, LibraryType.Manga).Info;
        Assert.NotNull(actual);

        Assert.Equal("Shimoneta to Iu Gainen ga Sonzai Shinai Taikutsu na Sekai Man-hen", actual.Series);
        Assert.Equal("1", actual.Volumes);
        Assert.Equal(Parser.DefaultChapter, actual.Chapters);
        Assert.False(actual.IsSpecial);
    }

    /// <summary>
    /// Tests that when there is a chapter only in filename, it appropriately parses
    /// </summary>
    [Fact]
    public void Parse_MangaLibrary_JustChapterInFilename()
    {
        var actual = _parser.Parse($"{_rootDirectory}Beelzebub/Beelzebub_01_[Noodles].zip",
            $"{_rootDirectory}Beelzebub/",
            _rootDirectory, LibraryType.Manga).Info;
        Assert.NotNull(actual);

        Assert.Equal("Beelzebub", actual.Series);
        Assert.Equal(Parser.LooseLeafVolume, actual.Volumes);
        Assert.Equal("1", actual.Chapters);
        Assert.False(actual.IsSpecial);
    }

    /// <summary>
    /// Tests that when there is a SP Marker in filename, it appropriately parses
    /// </summary>
    [Fact]
    public void Parse_MangaLibrary_SpecialMarkerInFilename()
    {
        var actual = _parser.Parse($"{_rootDirectory}Summer Time Rendering/Specials/Record 014 (between chapter 083 and ch084) SP11.cbr",
            $"{_rootDirectory}Summer Time Rendering/",
            _rootDirectory, LibraryType.Manga).Info;
        Assert.NotNull(actual);

        Assert.Equal("Summer Time Rendering", actual.Series);
        Assert.Equal(Parser.SpecialVolume, actual.Volumes);
        Assert.Equal(Parser.DefaultChapter, actual.Chapters);
        Assert.True(actual.IsSpecial);
    }


    /// <summary>
    /// Tests that when the filename parses as a special, it appropriately parses
    /// </summary>
    [Fact]
    public void Parse_MangaLibrary_SpecialInFilename()
    {
        var actual = _parser.Parse($"{_rootDirectory}Summer Time Rendering/Volume SP01.cbr",
            $"{_rootDirectory}Summer Time Rendering/",
            _rootDirectory, LibraryType.Manga).Info;
        Assert.NotNull(actual);

        Assert.Equal("Summer Time Rendering", actual.Series);
        Assert.Equal("Volume", actual.Title);
        Assert.Equal(Parser.SpecialVolume, actual.Volumes);
        Assert.Equal(Parser.DefaultChapter, actual.Chapters);
        Assert.True(actual.IsSpecial);
    }

    /// <summary>
    /// Tests that when the filename parses as a special, it appropriately parses
    /// </summary>
    [Fact]
    public void Parse_MangaLibrary_SpecialInFilename2()
    {
        var actual = _parser.Parse(Root + "Kimi wa Midara na Boku no Joou/Specials/[Renzokusei] Special 1 SP02.zip",
            Root + "Kimi wa Midara na Boku no Joou/",
            _rootDirectory, LibraryType.Manga).Info;
        Assert.NotNull(actual);

        Assert.Equal("Kimi wa Midara na Boku no Joou", actual.Series);
        Assert.Equal("[Renzokusei] Special 1", actual.Title);
        Assert.Equal(Parser.SpecialVolume, actual.Volumes);
        Assert.Equal(Parser.DefaultChapter, actual.Chapters);
        Assert.True(actual.IsSpecial);
    }

    /// <summary>
    /// Tests that when the filename parses as a special, it appropriately parses
    /// </summary>
    [Fact]
    public void Parse_MangaLibrary_SpecialInFilename_StrangeNaming()
    {
        var actual = _parser.Parse($"{_rootDirectory}My Dress-Up Darling/SP01 1. Special Name.cbz",
            _rootDirectory,
            _rootDirectory, LibraryType.Manga).Info;
        Assert.NotNull(actual);

        Assert.Equal("My Dress-Up Darling", actual.Series);
        Assert.Equal("1. Special Name", actual.Title);
        Assert.Equal(Parser.SpecialVolume, actual.Volumes);
        Assert.Equal(Parser.DefaultChapter, actual.Chapters);
        Assert.True(actual.IsSpecial);
    }

    /// <summary>
    /// Tests that when there is an edition in filename, it appropriately parses
    /// </summary>
    [Fact]
    public void Parse_MangaLibrary_EditionInFilename()
    {
        var actual = _parser.Parse($"{_rootDirectory}Air Gear/Air Gear Omnibus v01 (2016) (Digital) (Shadowcat-Empire).cbz",
            $"{_rootDirectory}Air Gear/",
            _rootDirectory, LibraryType.Manga).Info;
        Assert.NotNull(actual);

        Assert.Equal("Air Gear", actual.Series);
        Assert.Equal("1", actual.Volumes);
        Assert.Equal(Parser.DefaultChapter, actual.Chapters);
        Assert.False(actual.IsSpecial);
        Assert.Equal("Omnibus", actual.Edition);
    }

    #endregion

    #region Parse_Books
    /// <summary>
    /// Tests that when there is a volume in filename, it appropriately parses
    /// </summary>
    [Fact]
    public void Parse_MangaBooks_JustVolumeInFilename()
    {
        var actual = _parser.Parse($"{_rootDirectory}Epubs/Harrison, Kim - The Good, The Bad, and the Undead - Hollows Vol 2.5.epub",
            $"{_rootDirectory}Epubs/",
            _rootDirectory, LibraryType.Manga).Info;
        Assert.NotNull(actual);

        Assert.Equal("Harrison, Kim - The Good, The Bad, and the Undead - Hollows", actual.Series);
        Assert.Equal("2.5", actual.Volumes);
        Assert.Equal(Parser.DefaultChapter, actual.Chapters);
    }

    #endregion

    #region Parse Images

    /// <summary>
    /// https://github.com/Kareadita/Kavita/issues/3410
    /// </summary>
    [Theory]
    [InlineData("Fairy Tail - 100 Years Quest", "Chapter 100", "Fairy Tail - 100 Years Quest")]
    [InlineData("Fairy Tail - 100 Years Quest", "Chapter 1", "Fairy Tail - 100 Years Quest")]
    [InlineData("The Martial God who Regressed Back to Level 2", "Chapter 10", "The Martial God who Regressed Back to Level 2")]
    [InlineData("Persona 3", "Chapter 5", "Persona 3")]
    [InlineData("Persona 3", "Ch. 05 - Title", "Persona 3")]
    [InlineData("Persona 3", "#05", "Persona 3")]
    [InlineData("Absolute Batman (2024-)", "#1", "Absolute Batman")]
    [InlineData("DC Comics/Birds of Prey", "Chapter 01", "Birds of Prey")]
    [InlineData("Publisher/Persona 3", "Chapter 5", "Persona 3")]
    [InlineData("'Tis Time for Torture, Princess", "Torture 1", "'Tis Time for Torture, Princess")]
    [InlineData("Kaguya-sama - Love Is War", "Battle 55", "Kaguya-sama - Love Is War")]
    [InlineData("Yaiba/Volume 1", "Volume 01 Chapter 001 Meeting", "Yaiba")]
    [InlineData("Btooom!/Btooom! Vol.1", "Chapter 1", "Btooom!")]
    [InlineData("Persona 3/Persona 3 v01", "Chapter 1", "Persona 3")]
    [InlineData("Tower of God", "Episode 5", "Tower of God")]
    [InlineData("Tower of God/Season 1", "Episode 5", "Tower of God")]
    [InlineData("Tower of God/Episode 5", "Part 1", "Tower of God")]
    [InlineData("Webtoons/Seasons of Blossom", "Episode 1", "Seasons of Blossom")]
    public void Parse_MangaLibrary_LooseImagesInChapterFolder_UsesSeriesFolder(string seriesFolder, string chapterFolder, string expectedSeries)
    {
        var fileSystem = CreateFileSystem();
        var root = Path.Join(DataDirectory, "Manga/");
        var filePath = $"{root}{seriesFolder}/{chapterFolder}/01.jpg";
        fileSystem.AddFile(filePath, new MockFileData(""));
        var ds = new DirectoryService(_dsLogger, fileSystem);
        var parser = new BasicParser(ds, new ImageParser(ds));

        var actual = parser.Parse(filePath, $"{root}{seriesFolder}/{chapterFolder}/", root, LibraryType.Manga).Info;

        Assert.NotNull(actual);
        Assert.Equal(expectedSeries, actual.Series);
    }

    /// <summary>
    /// Webtoons restart at episode 1 each season, without a volume the seasons merge into the same chapters
    /// </summary>
    [Theory]
    [InlineData("Season 1/Episode 5", "1", "5")]
    [InlineData("Season 02 (Webtoon)/Ep. 5", "2", "5")]
    [InlineData("Season 1/Vol.3/Chapter 5", "3", "5")]
    [InlineData("Episode 5", Parser.LooseLeafVolume, "5")]
    public void Parse_MangaLibrary_LooseImagesInSeasonFolder_UsesSeasonAsVolume(string folders, string expectedVolume, string expectedChapter)
    {
        var fileSystem = CreateFileSystem();
        var root = Path.Join(DataDirectory, "Manga/");
        var filePath = $"{root}Tower of God/{folders}/01.jpg";
        fileSystem.AddFile(filePath, new MockFileData(""));
        var ds = new DirectoryService(_dsLogger, fileSystem);
        var parser = new BasicParser(ds, new ImageParser(ds));

        var actual = parser.Parse(filePath, $"{root}Tower of God/{folders}/", root, LibraryType.Manga).Info;

        Assert.NotNull(actual);
        Assert.Equal("Tower of God", actual.Series);
        Assert.Equal(expectedVolume, actual.Volumes);
        Assert.Equal(expectedChapter, actual.Chapters);
    }

    #endregion

    #region IsApplicable
    /// <summary>
    /// Tests that this Parser can only be used on images and Image library type
    /// </summary>
    [Fact]
    public void IsApplicable_Fails_WhenNonMatchingLibraryType()
    {
        Assert.False(_parser.IsApplicable("something.cbz", LibraryType.Image));
        Assert.False(_parser.IsApplicable("something.cbz", LibraryType.ComicVine));
    }

    /// <summary>
    /// Tests that this Parser can only be used on images and Image library type
    /// </summary>
    [Fact]
    public void IsApplicable_Success_WhenMatchingLibraryType()
    {
        Assert.True(_parser.IsApplicable("something.png", LibraryType.Manga));
        Assert.True(_parser.IsApplicable("something.png", LibraryType.Comic));
        Assert.True(_parser.IsApplicable("something.pdf", LibraryType.Book));
        Assert.True(_parser.IsApplicable("something.epub", LibraryType.LightNovel));
    }


    #endregion
}
