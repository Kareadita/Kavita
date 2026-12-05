using System.Collections;
using System.Globalization;
using System.IO.Abstractions.TestingHelpers;
using System.Runtime.InteropServices;
using System.Text;
using Kavita.Common.Helpers;
using Kavita.Database.Tests;
using Kavita.Models.DTOs;
using Kavita.Models.Entities.Enums;
using Kavita.Models.Parser;
using Kavita.Services.Scanner;
using Kavita.Services.Tests.Helpers;
using Microsoft.Extensions.Logging;
using NSubstitute;
using Xunit.Abstractions;

namespace Kavita.Services.Tests;

public class DirectoryServiceTests: AbstractFsTest
{
    private readonly ILogger<DirectoryService> _logger = Substitute.For<ILogger<DirectoryService>>();
    private readonly ITestOutputHelper _testOutputHelper;

    public DirectoryServiceTests(ITestOutputHelper testOutputHelper)
    {
        _testOutputHelper = testOutputHelper;
    }


    #region TraverseTreeParallelForEach
    [Fact]
    public void TraverseTreeParallelForEach_JustArchives_ShouldBe28()
    {
        var testDirectory = "/manga/";
        var fileSystem = new MockFileSystem();
        for (var i = 0; i < 28; i++)
        {
            fileSystem.AddFile($"{testDirectory}file_{i}.zip", new MockFileData(""));
        }

        fileSystem.AddFile($"{testDirectory}file_{29}.jpg", new MockFileData(""));

        var ds = new DirectoryService(Substitute.For<ILogger<DirectoryService>>(), fileSystem);
        var files = new List<string>();
        var fileCount = ds.TraverseTreeParallelForEach(testDirectory, s => files.Add(s),
            Parser.ArchiveFileExtensions, _logger);

        Assert.Equal(28, fileCount);
        Assert.Equal(28, files.Count);
    }

    [Fact]
    public void TraverseTreeParallelForEach_LongDirectory_ShouldBe1()
    {
        var fileSystem = new MockFileSystem();
        // Create a super long path
        var testDirectory = "/manga/";
        for (var i = 0; i < 200; i++)
        {
            testDirectory = fileSystem.FileSystem.Path.Join(testDirectory, "supercalifragilisticexpialidocious");
        }


        fileSystem.AddFile(fileSystem.FileSystem.Path.Join(testDirectory, "file_29.jpg"), new MockFileData(""));

        var ds = new DirectoryService(Substitute.For<ILogger<DirectoryService>>(), fileSystem);
        var files = new List<string>();
        try
        {
            var fileCount = ds.TraverseTreeParallelForEach("/manga/", s => files.Add(s),
                Parser.ImageFileExtensions, _logger);
            Assert.Equal(1, fileCount);
        }
        catch
        {
            Assert.False(true);
        }


        Assert.Single(files);
    }



    [Fact]
    public void TraverseTreeParallelForEach_DontCountExcludedDirectories_ShouldBe28()
    {
        const string testDirectory = "/manga/";
        var fileSystem = new MockFileSystem();
        for (var i = 0; i < 28; i++)
        {
            fileSystem.AddFile($"{testDirectory}file_{i}.zip", new MockFileData(""));
        }

        fileSystem.AddFile($"{Path.Join(testDirectory, "@eaDir")}file_{29}.jpg", new MockFileData(""));
        fileSystem.AddFile($"{Path.Join(testDirectory, ".DS_Store")}file_{30}.jpg", new MockFileData(""));
        fileSystem.AddFile($"{Path.Join(testDirectory, ".qpkg")}file_{30}.jpg", new MockFileData(""));
        fileSystem.AddFile($"{Path.Join(testDirectory, ".@_thumb")}file_{30}.jpg", new MockFileData(""));

        var ds = new DirectoryService(Substitute.For<ILogger<DirectoryService>>(), fileSystem);
        var files = new List<string>();
        var fileCount = ds.TraverseTreeParallelForEach(testDirectory, s => files.Add(s),
            Parser.ArchiveFileExtensions, _logger);

        Assert.Equal(28, fileCount);
        Assert.Equal(28, files.Count);
    }
    #endregion

    #region GetFilesWithCertainExtensions
    [Fact]
    public void GetFilesWithCertainExtensions_ShouldBe10()
    {
        const string testDirectory = "/manga/";
        var fileSystem = new MockFileSystem();
        for (var i = 0; i < 10; i++)
        {
            fileSystem.AddFile($"{testDirectory}file_{i}.zip", new MockFileData(""));
        }

        fileSystem.AddFile($"{testDirectory}file_{29}.jpg", new MockFileData(""));

        var ds = new DirectoryService(Substitute.For<ILogger<DirectoryService>>(), fileSystem);
        var files = ds.GetFilesWithExtension(testDirectory, Parser.ArchiveFileExtensions);

        Assert.Equal(10, files.Length);
        Assert.All(files, s => fileSystem.Path.GetExtension(s).Equals(".zip"));
    }

    [Fact]
    public void GetFilesWithCertainExtensions_OnlyArchives()
    {
        const string testDirectory = "/manga/";
        var fileSystem = new MockFileSystem();
        for (var i = 0; i < 10; i++)
        {
            fileSystem.AddFile($"{testDirectory}file_{i}.zip", new MockFileData(""));
        }

        fileSystem.AddFile($"{testDirectory}file_{29}.rar", new MockFileData(""));

        var ds = new DirectoryService(Substitute.For<ILogger<DirectoryService>>(), fileSystem);
        var files = ds.GetFilesWithExtension(testDirectory, ".zip|.rar");

        Assert.Equal(11, files.Length);
    }

    [Fact]
    public void GetFilesWithCertainExtensions_DifferentPatternsOnSameFolder_EachUsesItsOwn()
    {
        const string testDirectory = "/manga/";
        var fileSystem = new MockFileSystem();
        fileSystem.AddFile($"{testDirectory}Vol 01.cbz", new MockFileData(""));
        fileSystem.AddFile($"{testDirectory}Vol 02.CBZ", new MockFileData(""));
        fileSystem.AddFile($"{testDirectory}cover.jpg", new MockFileData(""));
        fileSystem.AddFile($"{testDirectory}book.epub", new MockFileData(""));

        var ds = new DirectoryService(Substitute.For<ILogger<DirectoryService>>(), fileSystem);

        for (var round = 0; round < 2; round++)
        {
            Assert.Equal(2, ds.GetFilesWithCertainExtensions(testDirectory, Parser.ArchiveFileExtensions).Count());
            Assert.Single(ds.GetFilesWithCertainExtensions(testDirectory, Parser.ImageFileExtensions));
            Assert.Single(ds.GetFilesWithCertainExtensions(testDirectory, Parser.EpubFileExtension));
            Assert.Equal(4, ds.GetFilesWithCertainExtensions(testDirectory).Count());
        }
    }
    #endregion

    #region GetFiles
    [Fact]
    public void GetFiles_ArchiveOnly_ShouldBe10()
    {
        const string testDirectory = "/manga/";
        var fileSystem = new MockFileSystem();
        for (var i = 0; i < 10; i++)
        {
            fileSystem.AddFile($"{testDirectory}file_{i}.zip", new MockFileData(""));
        }

        fileSystem.AddFile($"{testDirectory}file_{29}.jpg", new MockFileData(""));

        var ds = new DirectoryService(Substitute.For<ILogger<DirectoryService>>(), fileSystem);
        var files = ds.GetFiles(testDirectory, Parser.ArchiveFileExtensions).ToList();

        Assert.Equal(10, files.Count);
        Assert.All(files, s => fileSystem.Path.GetExtension(s).Equals(".zip"));
    }

    [Fact]
    public void GetFiles_All_ShouldBe11()
    {
        const string testDirectory = "/manga/";
        var fileSystem = new MockFileSystem();
        for (var i = 0; i < 10; i++)
        {
            fileSystem.AddFile($"{testDirectory}file_{i}.zip", new MockFileData(""));
        }

        fileSystem.AddFile($"{testDirectory}file_{29}.jpg", new MockFileData(""));

        var ds = new DirectoryService(Substitute.For<ILogger<DirectoryService>>(), fileSystem);
        var files = ds.GetFiles(testDirectory).ToList();

        Assert.Equal(11, files.Count);
    }

    [Fact]
    public void GetFiles_All_MixedPathSeparators()
    {
        if (!RuntimeInformation.IsOSPlatform(OSPlatform.Windows))
        {
            _testOutputHelper.WriteLine("Skipping test on non Windows platform");
            return;
        }

        const string testDirectory = "/manga/";
        var fileSystem = new MockFileSystem();
        for (var i = 0; i < 10; i++)
        {
            fileSystem.AddFile($"{testDirectory}file_{i}.zip", new MockFileData(""));
        }

        fileSystem.AddFile($"/manga\\file_{29}.jpg", new MockFileData(""));

        var ds = new DirectoryService(Substitute.For<ILogger<DirectoryService>>(), fileSystem);
        var files = ds.GetFiles(testDirectory).ToList();

        Assert.Equal(11, files.Count);
    }

    [Fact]
    public void GetFiles_All_TopDirectoryOnly_ShouldBe10()
    {
        const string testDirectory = "/manga/";
        var fileSystem = new MockFileSystem();
        for (var i = 0; i < 10; i++)
        {
            fileSystem.AddFile($"{testDirectory}file_{i}.zip", new MockFileData(""));
        }

        fileSystem.AddFile($"{testDirectory}/SubDir/file_{29}.jpg", new MockFileData(""));

        var ds = new DirectoryService(Substitute.For<ILogger<DirectoryService>>(), fileSystem);
        var files = ds.GetFiles(testDirectory).ToList();

        Assert.Equal(10, files.Count);
    }

    [Fact]
    public void GetFiles_WithSubDirectories_ShouldCountOnlyTopLevel()
    {
        const string testDirectory = "/manga/";
        var fileSystem = new MockFileSystem();
        for (var i = 0; i < 10; i++)
        {
            fileSystem.AddFile($"{testDirectory}file_{i}.zip", new MockFileData(""));
        }

        fileSystem.AddFile($"{testDirectory}/SubDir/file_{29}.jpg", new MockFileData(""));

        var ds = new DirectoryService(Substitute.For<ILogger<DirectoryService>>(), fileSystem);
        var files = ds.GetFiles(testDirectory).ToList();

        Assert.Equal(10, files.Count);
    }

    [Fact]
    public void GetFiles_ShouldNotReturnFilesThatAreExcluded()
    {
        const string testDirectory = "/manga/";
        var fileSystem = new MockFileSystem();
        for (var i = 0; i < 10; i++)
        {
            fileSystem.AddFile($"{testDirectory}file_{i}.zip", new MockFileData(""));
        }

        fileSystem.AddFile($"{testDirectory}/._file_{29}.jpg", new MockFileData(""));

        var ds = new DirectoryService(Substitute.For<ILogger<DirectoryService>>(), fileSystem);
        var files = ds.GetFiles(testDirectory).ToList();

        Assert.Equal(10, files.Count);
    }

    [Fact]
    public void GetFiles_WithCustomRegex_ShouldBe10()
    {
        const string testDirectory = "/manga/";
        var fileSystem = new MockFileSystem();
        for (var i = 0; i < 10; i++)
        {
            fileSystem.AddFile($"{testDirectory}data-{i}.txt", new MockFileData(""));
        }
        fileSystem.AddFile($"{testDirectory}joe.txt", new MockFileData(""));
        fileSystem.AddFile($"{testDirectory}0d.txt", new MockFileData(""));

        var ds = new DirectoryService(Substitute.For<ILogger<DirectoryService>>(), fileSystem);
        var files = ds.GetFiles(testDirectory, @".*d.*\.txt");
        Assert.Equal(11, files.Count());
    }

    [Fact]
    public void GetFiles_WithCustomRegexThatContainsFolder_ShouldBe10()
    {
        const string testDirectory = "/manga/";
        var fileSystem = new MockFileSystem();
        for (var i = 0; i < 10; i++)
        {
            fileSystem.AddFile($"{testDirectory}file/data-{i}.txt", new MockFileData(""));
        }
        fileSystem.AddFile($"{testDirectory}joe.txt", new MockFileData(""));
        fileSystem.AddFile($"{testDirectory}0d.txt", new MockFileData(""));

        var ds = new DirectoryService(Substitute.For<ILogger<DirectoryService>>(), fileSystem);
        var files = ds.GetFiles(testDirectory, @".*d.*\.txt", SearchOption.AllDirectories);
        Assert.Equal(11, files.Count());
    }
    #endregion

    #region GetTotalSize
    [Fact]
    public void GetTotalSize_ShouldBeGreaterThan0()
    {
        const string testDirectory = "/manga/";
        var fileSystem = new MockFileSystem();
        for (var i = 0; i < 10; i++)
        {
            fileSystem.AddFile($"{testDirectory}file/data-{i}.txt", new MockFileData("abc"));
        }
        fileSystem.AddFile($"{testDirectory}joe.txt", new MockFileData(""));


        var ds = new DirectoryService(Substitute.For<ILogger<DirectoryService>>(), fileSystem);
        var fileSize = ds.GetTotalSize(fileSystem.AllFiles);
        Assert.True(fileSize > 0);
    }
    #endregion

    #region CopyFileToDirectory
    [Fact]
    public void CopyFileToDirectory_ShouldCopyFileToNonExistentDirectory()
    {
        const string testDirectory = "/manga/";
        var fileSystem = new MockFileSystem();
        fileSystem.AddFile($"{testDirectory}file/data-0.txt", new MockFileData("abc"));

        var ds = new DirectoryService(Substitute.For<ILogger<DirectoryService>>(), fileSystem);
        ds.CopyFileToDirectory($"{testDirectory}file/data-0.txt", "/manga/output/");
        Assert.True(fileSystem.FileExists("manga/output/data-0.txt"));
        Assert.True(fileSystem.FileExists("manga/file/data-0.txt"));
    }
    [Fact]
    public void CopyFileToDirectory_ShouldCopyFileToExistingDirectoryAndOverwrite()
    {
        const string testDirectory = "/manga/";
        var fileSystem = new MockFileSystem();
        fileSystem.AddFile($"{testDirectory}file/data-0.txt", new MockFileData("abc"));
        fileSystem.AddFile($"{testDirectory}output/data-0.txt", new MockFileData(""));

        var ds = new DirectoryService(Substitute.For<ILogger<DirectoryService>>(), fileSystem);
        ds.CopyFileToDirectory($"{testDirectory}file/data-0.txt", "/manga/output/");
        Assert.True(fileSystem.FileExists("/manga/output/data-0.txt"));
        Assert.True(fileSystem.FileExists("/manga/file/data-0.txt"));
        Assert.True(fileSystem.FileInfo.New("/manga/file/data-0.txt").Length == fileSystem.FileInfo.New("/manga/output/data-0.txt").Length);
    }
    #endregion

    #region CopyDirectoryToDirectory
    [Fact]
    public void CopyDirectoryToDirectory_ShouldThrowWhenSourceDestinationDoesntExist()
    {
        const string testDirectory = "/manga/";
        var fileSystem = new MockFileSystem();
        fileSystem.AddFile($"{testDirectory}file/data-0.txt", new MockFileData("abc"));
        fileSystem.AddFile($"{testDirectory}output/data-0.txt", new MockFileData(""));

        var ds = new DirectoryService(Substitute.For<ILogger<DirectoryService>>(), fileSystem);
        var ex = Assert.Throws<DirectoryNotFoundException>(() => ds.CopyDirectoryToDirectory("/comics/", "/manga/output/"));
        Assert.Equal("Source directory does not exist or could not be found: " + "/comics/", ex.Message);
    }

    [Fact]
    public void CopyDirectoryToDirectory_ShouldCopyEmptyDirectory()
    {
        const string testDirectory = "/manga/";
        var fileSystem = new MockFileSystem();
        fileSystem.AddFile($"{testDirectory}file/data-0.txt", new MockFileData("abc"));
        fileSystem.AddDirectory($"{testDirectory}empty/");

        var ds = new DirectoryService(Substitute.For<ILogger<DirectoryService>>(), fileSystem);
        ds.CopyDirectoryToDirectory($"{testDirectory}empty/", "/manga/output/");
        Assert.Empty(fileSystem.DirectoryInfo.New("/manga/output/").GetFiles());
    }

    [Fact]
    public void CopyDirectoryToDirectory_ShouldCopyAllFileAndNestedDirectoriesOver()
    {
        const string testDirectory = "/manga/";
        var fileSystem = new MockFileSystem();
        fileSystem.AddFile($"{testDirectory}file/data-0.txt", new MockFileData("abc"));
        fileSystem.AddFile($"{testDirectory}data-1.txt", new MockFileData("abc"));
        fileSystem.AddDirectory($"{testDirectory}empty/");

        var ds = new DirectoryService(Substitute.For<ILogger<DirectoryService>>(), fileSystem);
        ds.CopyDirectoryToDirectory($"{testDirectory}", "/manga/output/");
        Assert.Equal(2, ds.GetFiles("/manga/output/", searchOption: SearchOption.AllDirectories).Count());
    }
    #endregion

    #region IsDriveMounted
    // The root directory (/) is always mounted on non windows
    [Fact]
    public void IsDriveMounted_DriveIsNotMounted()
    {
        if (!RuntimeInformation.IsOSPlatform(OSPlatform.Windows))
        {
            _testOutputHelper.WriteLine("Skipping test on non Windows platform");
            return;
        }

        const string testDirectory = "c:/manga/";
        var fileSystem = new MockFileSystem();
        fileSystem.AddFile($"{testDirectory}data-0.txt", new MockFileData("abc"));
        var ds = new DirectoryService(Substitute.For<ILogger<DirectoryService>>(), fileSystem);

        // Windows GA runners mount on D drive, so we use E to ensure this test passes
        Assert.False(ds.IsDriveMounted("e:/manga/"));
    }

    [Fact]
    public void IsDriveMounted_DriveIsMounted()
    {
        if (!RuntimeInformation.IsOSPlatform(OSPlatform.Windows))
        {
            _testOutputHelper.WriteLine("Skipping test on non Windows platform");
            return;
        }

        const string testDirectory = "c:/manga/";
        var fileSystem = new MockFileSystem();
        fileSystem.AddFile($"{testDirectory}data-0.txt", new MockFileData("abc"));
        var ds = new DirectoryService(Substitute.For<ILogger<DirectoryService>>(), fileSystem);

        Assert.True(ds.IsDriveMounted("c:/manga/file"));
    }
    #endregion

    #region IsDirectoryEmpty
    [Fact]
    public void IsDirectoryEmpty_DirectoryIsEmpty()
    {
        var testDirectory = Root + "manga/";
        var fileSystem = new MockFileSystem();
        fileSystem.AddDirectory(testDirectory);
        var ds = new DirectoryService(Substitute.For<ILogger<DirectoryService>>(), fileSystem);

        Assert.True(ds.IsDirectoryEmpty(testDirectory));
    }

    [Fact]
    public void IsDirectoryEmpty_DirectoryIsNotEmpty()
    {
        var testDirectory = Root + "manga/";
        var fileSystem = new MockFileSystem();
        fileSystem.AddFile($"{testDirectory}data-0.txt", new MockFileData("abc"));
        var ds = new DirectoryService(Substitute.For<ILogger<DirectoryService>>(), fileSystem);

        Assert.False(ds.IsDirectoryEmpty(testDirectory));
    }
    #endregion

    #region ExistOrCreate
    [Fact]
    public void ExistOrCreate_ShouldCreate()
    {
        var fileSystem = new MockFileSystem();
        var ds = new DirectoryService(Substitute.For<ILogger<DirectoryService>>(), fileSystem);
        ds.ExistOrCreate(Root + "manga/output/");

        Assert.True(ds.FileSystem.DirectoryInfo.New(Root + "manga/output/").Exists);
    }
    #endregion

    #region ClearAndDeleteDirectory
    [Fact]
    public void ClearAndDeleteDirectory_ShouldDeleteSelfAndAllFilesAndFolders()
    {
        const string testDirectory = "/manga/base/";
        var fileSystem = new MockFileSystem();
        for (var i = 0; i < 10; i++)
        {
            fileSystem.AddFile($"{testDirectory}file/data-{i}.txt", new MockFileData("abc"));
        }
        fileSystem.AddFile($"{testDirectory}data-a.txt", new MockFileData("abc"));
        fileSystem.AddFile($"{testDirectory}data-b.txt", new MockFileData("abc"));
        fileSystem.AddDirectory($"{testDirectory}empty/");

        var ds = new DirectoryService(Substitute.For<ILogger<DirectoryService>>(), fileSystem);
        ds.ClearAndDeleteDirectory($"{testDirectory}");
        Assert.Empty(ds.GetFiles("/manga/", searchOption: SearchOption.AllDirectories));
        Assert.Empty(ds.FileSystem.DirectoryInfo.New("/manga/").GetDirectories());
        Assert.True(ds.FileSystem.DirectoryInfo.New("/manga/").Exists);
        Assert.False(ds.FileSystem.DirectoryInfo.New("/manga/base").Exists);
    }
    #endregion

    #region ClearDirectory
    [Fact]
    public void ClearDirectory_ShouldDeleteAllFilesAndFolders_LeaveSelf()
    {
        const string testDirectory = "/manga/base/";
        var fileSystem = new MockFileSystem();
        for (var i = 0; i < 10; i++)
        {
            fileSystem.AddFile($"{testDirectory}file/data-{i}.txt", new MockFileData("abc"));
        }
        fileSystem.AddFile($"{testDirectory}data-a.txt", new MockFileData("abc"));
        fileSystem.AddFile($"{testDirectory}data-b.txt", new MockFileData("abc"));
        fileSystem.AddDirectory($"{testDirectory}file/empty/");

        var ds = new DirectoryService(Substitute.For<ILogger<DirectoryService>>(), fileSystem);
        ds.ClearDirectory($"{testDirectory}file/");
        Assert.Empty(ds.FileSystem.DirectoryInfo.New($"{testDirectory}file/").GetDirectories());
        Assert.True(ds.FileSystem.DirectoryInfo.New("/manga/").Exists);
        Assert.True(ds.FileSystem.DirectoryInfo.New($"{testDirectory}file/").Exists);
    }

    [Fact]
    public void ClearDirectory_ShouldDeleteFoldersWithOneFileInside()
    {
        const string testDirectory = "/manga/base/";
        var fileSystem = new MockFileSystem();
        for (var i = 0; i < 10; i++)
        {
            fileSystem.AddFile($"{testDirectory}file/data-{i}.txt", new MockFileData("abc"));
        }

        var ds = new DirectoryService(Substitute.For<ILogger<DirectoryService>>(), fileSystem);
        ds.ClearDirectory($"{testDirectory}");
        Assert.Empty(ds.FileSystem.DirectoryInfo.New($"{testDirectory}").GetDirectories());
        Assert.True(ds.FileSystem.DirectoryInfo.New(testDirectory).Exists);
        Assert.False(ds.FileSystem.DirectoryInfo.New($"{testDirectory}file/").Exists);
    }
    #endregion

    #region CopyFilesToDirectory
    [Fact]
    public void CopyFilesToDirectory_ShouldMoveAllFiles()
    {
        const string testDirectory = "/manga/";
        var fileSystem = new MockFileSystem();
        for (var i = 0; i < 10; i++)
        {
            fileSystem.AddFile($"{testDirectory}file_{i}.zip", new MockFileData(""));
        }

        var ds = new DirectoryService(Substitute.For<ILogger<DirectoryService>>(), fileSystem);
        ds.CopyFilesToDirectory(new []{$"{testDirectory}file_{0}.zip", $"{testDirectory}file_{1}.zip"}, "/manga/output/");
        Assert.Equal(2, ds.GetFiles("/manga/output/").Count());
    }

    [Fact]
    public void CopyFilesToDirectory_ShouldMoveAllFilesAndNotFailOnNonExistentFiles()
    {
        const string testDirectory = "/manga/";
        var fileSystem = new MockFileSystem();
        for (var i = 0; i < 10; i++)
        {
            fileSystem.AddFile($"{testDirectory}file_{i}.zip", new MockFileData(""));
        }

        var ds = new DirectoryService(Substitute.For<ILogger<DirectoryService>>(), fileSystem);
        ds.CopyFilesToDirectory(new []{$"{testDirectory}file_{0}.zip", $"{testDirectory}file_{200}.zip", $"{testDirectory}file_{1}.zip"}, "/manga/output/");
        Assert.Equal(2, ds.GetFiles("/manga/output/").Count());
    }

    [Fact]
    public void CopyFilesToDirectory_ShouldMoveAllFiles_InclFilesInNestedFolders()
    {
        const string testDirectory = "/manga/";
        var fileSystem = new MockFileSystem();
        for (var i = 0; i < 10; i++)
        {
            fileSystem.AddFile($"{testDirectory}file_{i}.zip", new MockFileData(""));
        }
        fileSystem.AddFile($"{testDirectory}nested/file_11.zip", new MockFileData(""));

        var ds = new DirectoryService(Substitute.For<ILogger<DirectoryService>>(), fileSystem);
        ds.CopyFilesToDirectory(new []{$"{testDirectory}file_{0}.zip", $"{testDirectory}file_{1}.zip", $"{testDirectory}nested/file_11.zip"}, "/manga/output/");
        Assert.Equal(3, ds.GetFiles("/manga/output/").Count());
    }

    [Fact]
    public void CopyFilesToDirectory_ShouldMoveAllFiles_WithPrepend()
    {
        const string testDirectory = "/manga/";
        var fileSystem = new MockFileSystem();
        for (var i = 0; i < 10; i++)
        {
            fileSystem.AddFile($"{testDirectory}file_{i}.zip", new MockFileData(""));
        }

        var ds = new DirectoryService(Substitute.For<ILogger<DirectoryService>>(), fileSystem);
        ds.CopyFilesToDirectory(new []{$"{testDirectory}file_{0}.zip", $"{testDirectory}file_{1}.zip", $"{testDirectory}nested/file_11.zip"},
            "/manga/output/", "mangarocks_");
        Assert.Equal(2, ds.GetFiles("/manga/output/").Count());
        Assert.All(ds.GetFiles("/manga/output/"), filepath => ds.FileSystem.Path.GetFileName(filepath).StartsWith("mangarocks_"));
    }

    [Fact]
    public void CopyFilesToDirectory_ShouldMoveOnlyFilesThatExist()
    {
        const string testDirectory = "/manga/";
        var fileSystem = new MockFileSystem();
        for (var i = 0; i < 10; i++)
        {
            fileSystem.AddFile($"{testDirectory}file_{i}.zip", new MockFileData(""));
        }

        var ds = new DirectoryService(Substitute.For<ILogger<DirectoryService>>(), fileSystem);
        ds.CopyFilesToDirectory(new []{$"{testDirectory}file_{0}.zip", $"{testDirectory}file_{1}.zip", $"{testDirectory}nested/file_11.zip"},
            "/manga/output/");
        Assert.Equal(2, ds.GetFiles("/manga/output/").Count());
    }

    [Fact]
    public void CopyFilesToDirectory_ShouldAppendWhenTargetFileExists()
    {

        var testDirectory = Root + "manga/";
        var outputDirectory = testDirectory + "output/";
        var fileSystem = new MockFileSystem();
        fileSystem.AddFile($"{testDirectory}file.zip", new MockFileData(""));
        fileSystem.AddFile($"{outputDirectory}file (1).zip", new MockFileData(""));
        fileSystem.AddFile($"{outputDirectory}file (2).zip", new MockFileData(""));

        var ds = new DirectoryService(Substitute.For<ILogger<DirectoryService>>(), fileSystem);
        ds.CopyFilesToDirectory(new []{$"{testDirectory}file.zip"}, outputDirectory);
        ds.CopyFilesToDirectory(new []{$"{testDirectory}file.zip"}, outputDirectory);
        var outputFiles = ds.GetFiles(outputDirectory).Select(Parser.NormalizePath).ToList();
        Assert.Equal(4, outputFiles.Count); // we have 2 already there and 2 copies
        Assert.Contains($"{outputDirectory}file (3).zip", outputFiles);
    }

    [Fact]
    public void CopyFilesToDirectory_ShouldRenameFilesToPassedNames()
    {
        var testDirectory = Root + "manga/";
        var outputDirectory = testDirectory + "output/";
        var fileSystem = new MockFileSystem();
        fileSystem.AddFile($"{testDirectory}file.zip", new MockFileData(""));

        var ds = new DirectoryService(Substitute.For<ILogger<DirectoryService>>(), fileSystem);
        ds.CopyFilesToDirectory(new []{$"{testDirectory}file.zip"}, outputDirectory, new [] {"01"});
        var outputFiles = ds.GetFiles(outputDirectory).Select(Parser.NormalizePath).ToList();
        Assert.Equal([$"{outputDirectory}01.zip"], outputFiles);
    }

    #endregion

    #region ListDirectory
    [Fact]
    public void ListDirectory_EmptyForNonExistent()
    {
        const string testDirectory = "/manga/";
        var fileSystem = new MockFileSystem();
        fileSystem.AddFile($"{testDirectory}file_0.zip", new MockFileData(""));

        var ds = new DirectoryService(Substitute.For<ILogger<DirectoryService>>(), fileSystem);
        Assert.Empty(ds.ListDirectory("/comics/"));
    }

    [Fact]
    public void ListDirectory_ListsAllDirectories()
    {
        const string testDirectory = "/manga/";
        var fileSystem = new MockFileSystem();
        fileSystem.AddDirectory($"{testDirectory}dir1");
        fileSystem.AddDirectory($"{testDirectory}dir2");
        fileSystem.AddDirectory($"{testDirectory}dir3");
        fileSystem.AddFile($"{testDirectory}file_0.zip", new MockFileData(""));

        var ds = new DirectoryService(Substitute.For<ILogger<DirectoryService>>(), fileSystem);
        Assert.Equal(3, ds.ListDirectory(testDirectory).Count());
    }

    [Fact]
    public void ListDirectory_ListsOnlyNonSystemAndHiddenOnly()
    {
        const string testDirectory = "/manga/";
        var fileSystem = new MockFileSystem();
        fileSystem.AddDirectory($"{testDirectory}dir1");
        var di = fileSystem.DirectoryInfo.New($"{testDirectory}dir1");
        di.Attributes |= FileAttributes.System;
        fileSystem.AddDirectory($"{testDirectory}dir2");
        di = fileSystem.DirectoryInfo.New($"{testDirectory}dir2");
        di.Attributes |= FileAttributes.Hidden;
        fileSystem.AddDirectory($"{testDirectory}dir3");
        fileSystem.AddFile($"{testDirectory}file_0.zip", new MockFileData(""));

        var ds = new DirectoryService(Substitute.For<ILogger<DirectoryService>>(), fileSystem);
        Assert.Single((IEnumerable)ds.ListDirectory(testDirectory));
    }

    [Fact]
    public void ListDirectory_HidesExcludedFolders()
    {
        const string testDirectory = "/volume1/Manga/";
        var fileSystem = new MockFileSystem();
        fileSystem.AddDirectory($"{testDirectory}@eaDir");
        fileSystem.AddDirectory($"{testDirectory}#recycle");
        fileSystem.AddDirectory($"{testDirectory}Love Hina");

        var ds = new DirectoryService(Substitute.For<ILogger<DirectoryService>>(), fileSystem);
        Assert.Equal(["Love Hina"], ds.ListDirectory(testDirectory).Select(d => d.Name));
    }

    #endregion

    #region ReadFileAsync

    [Fact]
    public async Task ReadFileAsync_ShouldGetBytes()
    {
        const string testDirectory = "/manga/";
        var fileSystem = new MockFileSystem();
        fileSystem.AddFile($"{testDirectory}file_1.zip", new MockFileData("Hello"));

        var ds = new DirectoryService(Substitute.For<ILogger<DirectoryService>>(), fileSystem);
        var bytes = await ds.ReadFileAsync($"{testDirectory}file_1.zip");
        Assert.Equal(Encoding.UTF8.GetBytes("Hello"), bytes);
    }

    [Fact]
    public async Task ReadFileAsync_ShouldReadNothingFromNonExistent()
    {
        const string testDirectory = "/manga/";
        var fileSystem = new MockFileSystem();
        fileSystem.AddFile($"{testDirectory}file_1.zip", new MockFileData("Hello"));

        var ds = new DirectoryService(Substitute.For<ILogger<DirectoryService>>(), fileSystem);
        var bytes = await ds.ReadFileAsync($"{testDirectory}file_32123.zip");
        Assert.Empty(bytes);
    }


    #endregion

    #region FindHighestDirectoriesFromFiles

    public static TheoryData<string[], string[], string> FindHighestDirectoriesCases => new()
    {
        { [Root + "Manga/"], [Root + "Manga/Love Hina/Vol. 01.cbz"], Root + "Manga/Love Hina" },
        { ["C:/Manga/Dir 1/", "c://Manga/Dir 2/"], ["C:/Manga/Dir 1/Love Hina/Vol. 01.cbz"], "C:/Manga/Dir 1/Love Hina" },
        { ["C:/Manga/Dir 1/", "c://Manga/"], ["D:/Manga/Love Hina/Vol. 01.cbz", "D:/Manga/Vol. 01.cbz"], "" },
        { [Root + "Manga/"], [Root + "Manga//Love Hina/Vol. 01.cbz"], Root + "Manga/Love Hina" },
        { ["C:/mount/drive/Library/Test Library/Comics/"], ["C:/mount/drive/Library/Test Library/Comics/Bruce Lee (1994)/Bruce Lee #001 (1994).cbz"], "C:/mount/drive/Library/Test Library/Comics/Bruce Lee (1994)" },
    };

    [Theory]
    [MemberData(nameof(FindHighestDirectoriesCases))]
    public void FindHighestDirectoriesFromFilesTest(string[] rootDirectories, string[] files, string expectedDirectory)
    {
        var fileSystem = new MockFileSystem();
        foreach (var directory in rootDirectories)
        {
            fileSystem.AddDirectory(directory);
        }
        foreach (var f in files)
        {
            fileSystem.AddFile(f, new MockFileData(""));
        }
        var ds = new DirectoryService(Substitute.For<ILogger<DirectoryService>>(), fileSystem);

        var actual = ds.FindHighestDirectoriesFromFiles(rootDirectories, files);
        var expected = new Dictionary<string, string>();
        if (!string.IsNullOrEmpty(expectedDirectory))
        {
            expected = new Dictionary<string, string> {{expectedDirectory, ""}};
        }

        Assert.Equal(expected, actual);
    }

    [Fact]
    public void FindHighestDirectoriesFromFiles_SiblingOfLibraryRoot_ReturnsEmpty()
    {
        var ds = new DirectoryService(Substitute.For<ILogger<DirectoryService>>(), new MockFileSystem());

        Assert.Empty(ds.FindHighestDirectoriesFromFiles([Root + "Fiction"], [Root + "Fiction2/Author/Book.epub"]));
    }

    #endregion

    #region FindLowestDirectoriesFromFiles

    public static TheoryData<string[], string[], string?> FindLowestDirectoriesCases => new()
    {
        { [Root + "Manga/"], [Root + "Manga/Love Hina/Vol. 01.cbz"], Root + "Manga/Love Hina" },
        { [Root + "Manga/"], [Root + "Manga/Romance/Love Hina/Vol. 01.cbz"], Root + "Manga/Romance/Love Hina" },
        { ["C:/Manga/Dir 1/", "c://Manga/Dir 2/"], ["C:/Manga/Dir 1/Love Hina/Vol. 01.cbz"], "C:/Manga/Dir 1/Love Hina" },
        { ["C:/Manga/Dir 1/", "c://Manga/"], ["D:/Manga/Love Hina/Vol. 01.cbz", "D:/Manga/Vol. 01.cbz"], null },
        { ["C:/mount/drive/Library/Test Library/Comics/"], ["C:/mount/drive/Library/Test Library/Comics/Bruce Lee (1994)/Bruce Lee #001 (1994).cbz"], "C:/mount/drive/Library/Test Library/Comics/Bruce Lee (1994)" },
        { [Root + "Manga/"], [Root + "Manga/Love Hina/Vol. 01.cbz", Root + "Manga/Love Hina/Specials/Sp01.cbz"], Root + "Manga/Love Hina" },
        { ["/manga"], ["/manga/Love Hina/Vol. 01.cbz", "/manga/Love Hina/Specials/Sp01.cbz"], "/manga/Love Hina" },
        { ["/manga"], ["/manga/Love Hina/Hina/Vol. 01.cbz", "/manga/Love Hina/Specials/Sp01.cbz"], "/manga/Love Hina" },
        { ["/manga"], ["/manga/Dress Up Darling/Dress Up Darling Ch 01.cbz", "/manga/Dress Up Darling/Dress Up Darling/Dress Up Darling Vol 01.cbz"], "/manga/Dress Up Darling" },
        { ["M:/"], ["M:/Higurashi When They Cry/Vol 01.cbz"], "M:/Higurashi When They Cry" },
    };

    [Theory]
    [MemberData(nameof(FindLowestDirectoriesCases))]
    public void FindLowestDirectoriesFromFilesTest(string[] rootDirectories, string[] files, string? expectedDirectory)
    {
        var fileSystem = new MockFileSystem();
        foreach (var directory in rootDirectories)
        {
            fileSystem.AddDirectory(directory);
        }
        foreach (var f in files)
        {
            fileSystem.AddFile(f, new MockFileData(""));
        }
        var ds = new DirectoryService(Substitute.For<ILogger<DirectoryService>>(), fileSystem);

        var actual = ds.FindLowestDirectoriesFromFiles(rootDirectories, files);
        Assert.Equal(expectedDirectory, actual);
    }

    public static TheoryData<string[], string[]> RootOrOutsideLibraryCases => new()
    {
        { ["M:/"], ["M:/Higurashi When They Cry/Vol 01.cbz", "M:/Higurashi Yen Press/Vol 02.cbz"] },
        { ["/"], ["/Higurashi When They Cry/Vol 01.cbz", "/Higurashi Yen Press/Vol 02.cbz"] },
        { [Root + "Fiction"], [Root + "Fiction2/Author/Book.epub"] },
    };

    [Theory]
    [MemberData(nameof(RootOrOutsideLibraryCases))]
    public void FindLowestDirectoriesFromFiles_RootOrOutsideLibrary_ReturnsNull(string[] rootDirectories, string[] files)
    {
        var ds = new DirectoryService(Substitute.For<ILogger<DirectoryService>>(), new MockFileSystem());

        Assert.Null(ds.FindLowestDirectoriesFromFiles(rootDirectories, files));
    }

    #endregion
    #region GetFoldersTillRoot

    [Theory]
    [InlineData("C:/Manga/", "C:/Manga/Love Hina/Specials/Omake/", "Omake,Specials,Love Hina")]
    [InlineData("C:/Manga/", "C:/Manga/Love Hina/Specials/Omake", "Omake,Specials,Love Hina")]
    [InlineData("C:/Manga", "C:/Manga/Love Hina/Specials/Omake/", "Omake,Specials,Love Hina")]
    [InlineData("C:/Manga", @"C:\Manga\Love Hina\Specials\Omake\", "Omake,Specials,Love Hina")]
    [InlineData(@"/manga/", @"/manga/Love Hina/Specials/Omake/", "Omake,Specials,Love Hina")]
    [InlineData(@"/manga/", @"/manga/", "")]
    [InlineData(@"E:\test", @"E:\test\Sweet X Trouble\Sweet X Trouble - Chapter 001.cbz", "Sweet X Trouble")]
    [InlineData(@"C:\/mount/gdrive/Library/Test Library/Comics/", @"C:\/mount/gdrive/Library/Test Library/Comics\godzilla rivals vs hedorah\vol 1\", "vol 1,godzilla rivals vs hedorah")]
    [InlineData(@"/manga/", @"/manga/Btooom!/Vol.1 Chapter 2/1.cbz", "Vol.1 Chapter 2,Btooom!")]
    [InlineData(@"C:/", @"C://Btooom!/Vol.1 Chapter 2/1.cbz", "Vol.1 Chapter 2,Btooom!")]
    [InlineData(@"C:\\", @"C://Btooom!/Vol.1 Chapter 2/1.cbz", "Vol.1 Chapter 2,Btooom!")]
    [InlineData(@"C://mount/gdrive/Library/Test Library/Comics", @"C://mount/gdrive/Library/Test Library/Comics/Dragon Age/Test", "Test,Dragon Age")]
    [InlineData(@"M:\", @"M:\Toukyou Akazukin\Vol. 01 Ch. 005.cbz", @"Toukyou Akazukin")]
    public void GetFoldersTillRoot_Test(string rootPath, string fullpath, string expectedArray)
    {
        if (!RuntimeInformation.IsOSPlatform(OSPlatform.Windows))
        {
            _testOutputHelper.WriteLine("Skipping test on non Windows platform");
            return;
        }

        var fileSystem = new MockFileSystem();
        fileSystem.AddDirectory(rootPath);
        fileSystem.AddFile(fullpath, new MockFileData(""));

        var ds = new DirectoryService(Substitute.For<ILogger<DirectoryService>>(), fileSystem);

        var expected = expectedArray.Split(",");
        if (expectedArray.Equals(string.Empty))
        {
            expected = Array.Empty<string>();
        }
        Assert.Equal(expected, ds.GetFoldersTillRoot(rootPath, fullpath));
    }

    #endregion

    #region RemoveNonImages

    [Fact]
    public void RemoveNonImages()
    {
        const string testDirectory = "/manga/";
        var fileSystem = new MockFileSystem();
        fileSystem.AddDirectory(testDirectory);
        fileSystem.AddFile($"{testDirectory}file/data-0.txt", new MockFileData("abc"));
        fileSystem.AddFile($"{testDirectory}data-1.jpg", new MockFileData("abc"));
        fileSystem.AddFile($"{testDirectory}data-2.png", new MockFileData("abc"));
        fileSystem.AddFile($"{testDirectory}data-3.webp", new MockFileData("abc"));

        var ds = new DirectoryService(Substitute.For<ILogger<DirectoryService>>(), fileSystem);
        ds.RemoveNonImages($"{testDirectory}");
        Assert.False(fileSystem.FileExists($"{testDirectory}file/data-0.txt"));
        Assert.Equal(3, ds.GetFiles($"{testDirectory}", searchOption:SearchOption.AllDirectories).Count());
    }

    #endregion

    #region Flatten

    [Fact]
    public void Flatten_ShouldDoNothing()
    {
        const string testDirectory = "/manga/";
        var fileSystem = new MockFileSystem();
        fileSystem.AddDirectory(testDirectory);
        fileSystem.AddFile($"{testDirectory}data-1.jpg", new MockFileData("abc"));
        fileSystem.AddFile($"{testDirectory}data-2.png", new MockFileData("abc"));
        fileSystem.AddFile($"{testDirectory}data-3.webp", new MockFileData("abc"));

        var ds = new DirectoryService(Substitute.For<ILogger<DirectoryService>>(), fileSystem);
        ds.Flatten($"{testDirectory}");
        Assert.True(fileSystem.FileExists($"{testDirectory}data-1.jpg"));
        Assert.True(fileSystem.FileExists($"{testDirectory}data-2.png"));
        Assert.True(fileSystem.FileExists($"{testDirectory}data-3.webp"));
    }

    [Fact]
    public void Flatten_ShouldFlatten()
    {
        const string testDirectory = "/manga/";
        var fileSystem = new MockFileSystem();
        fileSystem.AddDirectory(testDirectory);
        fileSystem.AddFile($"{testDirectory}data-1.jpg", new MockFileData("abc"));
        fileSystem.AddFile($"{testDirectory}subdir/data-3.webp", new MockFileData("abc"));

        var ds = new DirectoryService(Substitute.For<ILogger<DirectoryService>>(), fileSystem);
        ds.Flatten($"{testDirectory}");
        Assert.Equal(2, ds.GetFiles(testDirectory).Count());
        Assert.False(fileSystem.FileExists($"{testDirectory}subdir/data-3.webp"));
        Assert.True(fileSystem.Directory.Exists($"{testDirectory}subdir/"));
    }

    [Fact]
    public void Flatten_ShouldFlatten_WithoutMacosx()
    {
        const string testDirectory = "/manga/";
        var fileSystem = new MockFileSystem();
        fileSystem.AddDirectory(testDirectory);
        fileSystem.AddFile($"{testDirectory}data-1.jpg", new MockFileData("abc"));
        fileSystem.AddFile($"{testDirectory}subdir/data-3.webp", new MockFileData("abc"));
        fileSystem.AddFile($"{testDirectory}__MACOSX/data-4.webp", new MockFileData("abc"));

        var ds = new DirectoryService(Substitute.For<ILogger<DirectoryService>>(), fileSystem);
        ds.Flatten($"{testDirectory}");
        Assert.Equal(2, ds.GetFiles(testDirectory).Count());
        Assert.False(fileSystem.FileExists($"{testDirectory}data-4.webp"));
    }

    #endregion

    #region CheckWriteAccess

    [Fact]
    public async Task CheckWriteAccess_ShouldHaveAccess()
    {
        const string testDirectory = "/manga/";
        var fileSystem = new MockFileSystem();

        var ds = new DirectoryService(Substitute.For<ILogger<DirectoryService>>(), fileSystem);
        var hasAccess = await ds.CheckWriteAccess(ds.FileSystem.Path.Join(testDirectory, "bookmarks"));
        Assert.True(hasAccess);

        Assert.False(ds.FileSystem.Directory.Exists(ds.FileSystem.Path.Join(testDirectory, "bookmarks")));
        Assert.False(ds.FileSystem.File.Exists(ds.FileSystem.Path.Join(testDirectory, "bookmarks", "test.txt")));
    }


    #endregion

    #region GetHumanReadableBytes

    [Theory]
    [InlineData(1200, 1.17, " KB")]
    [InlineData(1, 1, " B")]
    [InlineData(10000000, 9.54, " MB")]
    [InlineData(10000000000, 9.31, " GB")]
    public void GetHumanReadableBytesTest(long bytes, float number, string suffix)
    {
        // GetHumanReadableBytes is user facing, should be in CultureInfo.CurrentCulture
        var expected = number.ToString(CultureInfo.CurrentCulture) + suffix;
        Assert.Equal(expected, DirectoryService.GetHumanReadableBytes(bytes));
    }
    #endregion

    #region ScanFiles

    [Fact]
    public Task ScanFiles_ShouldFindNoFiles_AllAreIgnored()
    {
        var fileSystem = new MockFileSystem();
        fileSystem.AddDirectory(Root + "Data/");
        fileSystem.AddDirectory(Root + "Data/Accel World");
        fileSystem.AddDirectory(Root + "Data/Accel World/Specials/");
        fileSystem.AddFile(Root + "Data/Accel World/Accel World v1.cbz", new MockFileData(string.Empty));
        fileSystem.AddFile(Root + "Data/Accel World/Accel World v2.cbz", new MockFileData(string.Empty));
        fileSystem.AddFile(Root + "Data/Accel World/Accel World v2.pdf", new MockFileData(string.Empty));
        fileSystem.AddFile(Root + "Data/Accel World/Specials/Accel World SP01.cbz", new MockFileData(string.Empty));
        fileSystem.AddFile(Root + "Data/.kavitaignore", new MockFileData("*.*"));

        var ds = new DirectoryService(Substitute.For<ILogger<DirectoryService>>(), fileSystem);

        var globMatcher = new GlobMatcher();
        globMatcher.AddExclude("*.*");
        var allFiles = ds.ScanFiles(Root + "Data/", Parser.SupportedExtensions, globMatcher);

        Assert.Empty(allFiles);

        return Task.CompletedTask;
    }


    [Fact]
    public Task ScanFiles_ShouldFindNoNestedFiles_IgnoreNestedFiles()
    {
        var fileSystem = new MockFileSystem();
        fileSystem.AddDirectory(Root + "Data/");
        fileSystem.AddDirectory(Root + "Data/Accel World");
        fileSystem.AddDirectory(Root + "Data/Accel World/Specials/");
        fileSystem.AddFile(Root + "Data/Accel World/Accel World v1.cbz", new MockFileData(string.Empty));
        fileSystem.AddFile(Root + "Data/Accel World/Accel World v2.cbz", new MockFileData(string.Empty));
        fileSystem.AddFile(Root + "Data/Accel World/Accel World v2.pdf", new MockFileData(string.Empty));
        fileSystem.AddFile(Root + "Data/Accel World/Specials/Accel World SP01.cbz", new MockFileData(string.Empty));
        fileSystem.AddFile(Root + "Data/.kavitaignore", new MockFileData("**/Accel World/*"));
        fileSystem.AddFile(Root + "Data/Hello.pdf", new MockFileData(string.Empty));

        var ds = new DirectoryService(Substitute.For<ILogger<DirectoryService>>(), fileSystem);

        var globMatcher = new GlobMatcher();
        globMatcher.AddExclude("**/Accel World/*");
        var allFiles = ds.ScanFiles(Root + "Data/", Parser.SupportedExtensions, globMatcher);

        Assert.Single((IEnumerable)allFiles); // Ignore files are not counted in files, only valid extensions

        return Task.CompletedTask;
    }


    [Fact]
    public Task ScanFiles_NestedIgnore_IgnoreNestedFilesInOneDirectoryOnly()
    {
        var fileSystem = new MockFileSystem();
        fileSystem.AddDirectory(Root + "Data/");
        fileSystem.AddDirectory(Root + "Data/Accel World");
        fileSystem.AddDirectory(Root + "Data/Accel World/Specials/");
        fileSystem.AddDirectory(Root + "Data/Specials/");
        fileSystem.AddDirectory(Root + "Data/Specials/ArtBooks/");
        fileSystem.AddFile(Root + "Data/Accel World/Accel World v1.cbz", new MockFileData(string.Empty));
        fileSystem.AddFile(Root + "Data/Accel World/Accel World v2.cbz", new MockFileData(string.Empty));
        fileSystem.AddFile(Root + "Data/Accel World/Accel World v2.pdf", new MockFileData(string.Empty));
        fileSystem.AddFile(Root + "Data/Accel World/Specials/Accel World SP01.cbz", new MockFileData(string.Empty));
        fileSystem.AddFile(Root + "Data/.kavitaignore", new MockFileData("**/Accel World/*"));
        fileSystem.AddFile(Root + "Data/Specials/.kavitaignore", new MockFileData("**/ArtBooks/*"));
        fileSystem.AddFile(Root + "Data/Specials/Hi.pdf", new MockFileData(string.Empty));
        fileSystem.AddFile(Root + "Data/Specials/ArtBooks/art book 01.pdf", new MockFileData(string.Empty));
        fileSystem.AddFile(Root + "Data/Hello.pdf", new MockFileData(string.Empty));

        var ds = new DirectoryService(Substitute.For<ILogger<DirectoryService>>(), fileSystem);

        var globMatcher = new GlobMatcher();
        globMatcher.AddExclude("**/Accel World/*");
        globMatcher.AddExclude("**/ArtBooks/*");
        var allFiles = ds.ScanFiles(Root + "Data/", Parser.SupportedExtensions, globMatcher);

        Assert.Equal(2, allFiles.Count); // Ignore files are not counted in files, only valid extensions

        return Task.CompletedTask;
    }


    [Fact]
    public Task ScanFiles_ShouldFindAllFiles()
    {
        var fileSystem = new MockFileSystem();
        fileSystem.AddDirectory(Root + "Data/");
        fileSystem.AddDirectory(Root + "Data/Accel World");
        fileSystem.AddDirectory(Root + "Data/Accel World/Specials/");
        fileSystem.AddFile(Root + "Data/Accel World/Accel World v1.cbz", new MockFileData(string.Empty));
        fileSystem.AddFile(Root + "Data/Accel World/Accel World v2.cbz", new MockFileData(string.Empty));
        fileSystem.AddFile(Root + "Data/Accel World/Accel World v2.pdf", new MockFileData(string.Empty));
        fileSystem.AddFile(Root + "Data/Accel World/Specials/Accel World SP01.cbz", new MockFileData(string.Empty));
        fileSystem.AddFile(Root + "Data/Accel World/Specials/Accel World SP01.txt", new MockFileData(string.Empty));
        fileSystem.AddFile(Root + "Data/Nothing.pdf", new MockFileData(string.Empty));

        var ds = new DirectoryService(Substitute.For<ILogger<DirectoryService>>(), fileSystem);

        var allFiles = ds.ScanFiles(Root + "Data/", Parser.SupportedExtensions);

        Assert.Equal(5, allFiles.Count);

        return Task.CompletedTask;
    }

    #endregion

    #region ScanFiles stamps

    private static MockFileSystem CreateStampLibrary()
    {
        var fileSystem = new MockFileSystem();
        fileSystem.AddDirectory(Root + "Data/");
        fileSystem.AddFile(Root + "Data/Accel World/Accel World v1.cbz", new MockFileData("12345"));
        fileSystem.AddFile(Root + "Data/Accel World/Accel World v2.cbz", new MockFileData("1"));
        fileSystem.AddFile(Root + "Data/Accel World/cover.jpg.txt", new MockFileData(string.Empty));
        fileSystem.AddFile(Root + "Data/Accel World/._Accel World v1.cbz", new MockFileData(string.Empty));
        fileSystem.AddFile(Root + "Data/Accel World/Specials/Accel World SP01.cbz", new MockFileData(string.Empty));
        fileSystem.AddFile(Root + "Data/Accel World/@eaDir/Accel World v1.cbz", new MockFileData(string.Empty));
        fileSystem.AddFile(Root + "Data/Accel World/Extras/Accel World Extra.cbz", new MockFileData(string.Empty));
        fileSystem.AddFile(Root + "Data/Accel World/Accel World v3.pdf", new MockFileData(string.Empty));
        return fileSystem;
    }

    [Theory]
    [InlineData(SearchOption.AllDirectories, new[] {"Accel World SP01.cbz", "Accel World v1.cbz", "Accel World v2.cbz"})]
    [InlineData(SearchOption.TopDirectoryOnly, new[] {"Accel World v1.cbz", "Accel World v2.cbz"})]
    public void ScanFiles_SkipsExcludedFoldersAndFiles(SearchOption searchOption, string[] expected)
    {
        var ds = new DirectoryService(Substitute.For<ILogger<DirectoryService>>(), CreateStampLibrary());
        var matcher = new GlobMatcher();
        matcher.AddExclude("Extras/");
        matcher.AddExclude("*.pdf");

        var actual = ds.ScanFiles(Root + "Data/Accel World", Parser.SupportedExtensions, matcher, searchOption)
            .Select(s => Path.GetFileName(s.Path))
            .Order();

        Assert.Equal(expected, actual);
    }

    [Fact]
    public void ScanFiles_ReturnsSizeAndWriteTime()
    {
        var fileSystem = CreateStampLibrary();
        var written = new DateTime(2022, 4, 28, 20, 12, 21, DateTimeKind.Utc);
        fileSystem.File.SetLastWriteTimeUtc(Root + "Data/Accel World/Accel World v1.cbz", written);
        var ds = new DirectoryService(Substitute.For<ILogger<DirectoryService>>(), fileSystem);

        var stamp = ds.ScanFiles(Root + "Data/Accel World", Parser.SupportedExtensions, null, SearchOption.TopDirectoryOnly)
            .Single(s => s.Path.EndsWith("v1.cbz"));

        Assert.Equal(Root + "Data/Accel World/Accel World v1.cbz", Parser.NormalizePath(stamp.Path));
        Assert.Equal(5, stamp.Bytes);
        Assert.Equal(written, stamp.LastWriteTimeUtc);
    }

    [Fact]
    public void ScanFiles_MissingFolder_ReturnsEmpty()
    {
        var ds = new DirectoryService(Substitute.For<ILogger<DirectoryService>>(), CreateStampLibrary());

        Assert.Empty(ds.ScanFiles(Root + "Data/Missing", Parser.SupportedExtensions));
    }

    [Fact]
    public void ScanFiles_RealDisk_MatchesPerFileCalls()
    {
        var root = Path.Join(Path.GetTempPath(), "kavita-stamps-" + Guid.NewGuid().ToString("N"));
        try
        {
            Directory.CreateDirectory(Path.Join(root, "Specials"));
            File.WriteAllBytes(Path.Join(root, "Series v01.cbz"), new byte[1000]);
            File.WriteAllBytes(Path.Join(root, "Specials", "Series SP01.cbz"), new byte[1200]);
            File.SetLastWriteTimeUtc(Path.Join(root, "Series v01.cbz"), new DateTime(2020, 12, 8, 23, 23, 21, DateTimeKind.Utc));

            var ds = new DirectoryService(Substitute.For<ILogger<DirectoryService>>(), new System.IO.Abstractions.FileSystem());
            var stamps = ds.ScanFiles(root, Parser.SupportedExtensions);

            Assert.Equal(2, stamps.Count);
            foreach (var stamp in stamps)
            {
                Assert.Equal(new FileInfo(stamp.Path).Length, stamp.Bytes);
                Assert.Equal(File.GetLastWriteTimeUtc(stamp.Path), stamp.LastWriteTimeUtc);
            }
        }
        finally
        {
            Directory.Delete(root, true);
        }
    }

    #endregion

    #region ListFolderTreeAsync

    private static Task<FolderTree> ListTree(DirectoryService ds, string folder, GlobMatcher? matcher = null)
    {
        return ds.ListFolderTreeAsync(folder, Parser.SupportedExtensions, matcher, _ => Task.CompletedTask);
    }

    [Fact]
    public async Task ListFolderTree_FindsNestedFoldersLongestFirst()
    {
        var testDirectory = Root + "manga/base/";
        var fileSystem = new MockFileSystem();
        fileSystem.AddDirectory(fileSystem.Path.Join(testDirectory, "folder 1"));
        fileSystem.AddDirectory(fileSystem.Path.Join(testDirectory, "folder 2"));
        fileSystem.AddDirectory(fileSystem.Path.Join(testDirectory, "folder 1", "A"));
        fileSystem.AddDirectory(fileSystem.Path.Join(testDirectory, "folder 1", "Bb"));

        var ds = new DirectoryService(Substitute.For<ILogger<DirectoryService>>(), fileSystem);
        var tree = await ListTree(ds, testDirectory);

        Assert.Equal([testDirectory + "folder 1/Bb", testDirectory + "folder 1/A", testDirectory + "folder 1", testDirectory + "folder 2"],
            tree.Folders);
    }

    [Fact]
    public async Task ListFolderTree_ListsFilesAndFoldersByName()
    {
        var testDirectory = Root + "manga/base/";
        var fileSystem = new MockFileSystem();
        fileSystem.AddFile(fileSystem.Path.Join(testDirectory, "zeta", "c.cbz"), new MockFileData(string.Empty));
        fileSystem.AddFile(fileSystem.Path.Join(testDirectory, "zeta", "a.cbz"), new MockFileData(string.Empty));
        fileSystem.AddFile(fileSystem.Path.Join(testDirectory, "zeta", "B.cbz"), new MockFileData(string.Empty));
        fileSystem.AddDirectory(fileSystem.Path.Join(testDirectory, "beta"));
        fileSystem.AddDirectory(fileSystem.Path.Join(testDirectory, "Alpha"));

        var ds = new DirectoryService(Substitute.For<ILogger<DirectoryService>>(), fileSystem);
        var tree = await ListTree(ds, testDirectory);

        Assert.Equal([testDirectory + "Alpha", testDirectory + "beta", testDirectory + "zeta"], tree.Folders);
        Assert.Equal(["a.cbz", "B.cbz", "c.cbz"], tree.FilesIn(testDirectory + "zeta").Select(s => Path.GetFileName(s.Path)));
    }

    [Fact]
    public async Task ListFolderTree_SkipsExcludedAndGlobbedFolders()
    {
        var fileSystem = CreateStampLibrary();
        fileSystem.AddFile(Root + "Data/Accel World/@Recently-Snapshot/Accel World v1.cbz", new MockFileData(string.Empty));
        var ds = new DirectoryService(Substitute.For<ILogger<DirectoryService>>(), fileSystem);
        var matcher = new GlobMatcher();
        matcher.AddExclude("Extras/");
        matcher.AddExclude("*.pdf");

        var tree = await ListTree(ds, Root + "Data/", matcher);

        Assert.Equal([Root + "Data/Accel World/Specials", Root + "Data/Accel World"], tree.Folders);
        Assert.Equal(["Accel World v1.cbz", "Accel World v2.cbz"],
            tree.FilesIn(Root + "Data/Accel World").Select(s => Path.GetFileName(s.Path)).Order());
        Assert.Equal(["Accel World SP01.cbz", "Accel World v1.cbz", "Accel World v2.cbz"],
            tree.FilesBelow(Root + "Data/Accel World").Select(s => Path.GetFileName(s.Path)).Order());
    }

    [Fact]
    public async Task ListFolderTree_ReturnsSizeAndWriteTime()
    {
        var fileSystem = CreateStampLibrary();
        var written = new DateTime(2022, 4, 28, 20, 12, 21, DateTimeKind.Utc);
        fileSystem.File.SetLastWriteTimeUtc(Root + "Data/Accel World/Accel World v1.cbz", written);
        var ds = new DirectoryService(Substitute.For<ILogger<DirectoryService>>(), fileSystem);

        var tree = await ListTree(ds, Root + "Data/");
        var stamp = tree.FilesIn(Root + "Data/Accel World").Single(s => s.Path.EndsWith("v1.cbz"));

        Assert.Equal(Root + "Data/Accel World/Accel World v1.cbz", Parser.NormalizePath(stamp.Path));
        Assert.Equal(5, stamp.Bytes);
        Assert.Equal(written, stamp.LastWriteTimeUtc);
    }

    [Fact]
    public async Task ListFolderTree_MissingFolder_ReturnsEmpty()
    {
        var ds = new DirectoryService(Substitute.For<ILogger<DirectoryService>>(), CreateStampLibrary());

        Assert.Empty((await ListTree(ds, Root + "Data/Missing")).Folders);
    }

    [Fact]
    public async Task ListFolderTree_UnreadableSubfolder_KeepsItAndSkipsItsChildren()
    {
        var testDirectory = Root + "manga/base/";
        var fileSystem = new MockFileSystem();
        fileSystem.AddFile(fileSystem.Path.Join(testDirectory, "A", "A1", "A v01.cbz"), new MockFileData(string.Empty));
        fileSystem.AddDirectory(fileSystem.Path.Join(testDirectory, "B", "B1"));

        var ds = new DirectoryService(_logger,
            UnreadableFolders.Wrap(fileSystem, fileSystem.Path.Join(testDirectory, "B")));
        var tree = await ListTree(ds, testDirectory);

        Assert.Equal([testDirectory + "A", testDirectory + "A/A1", testDirectory + "B"], tree.Folders.Order());
        Assert.Equal([testDirectory + "B"], tree.UnreadableFolders);
        Assert.Single(tree.FilesBelow(testDirectory + "A"));
        Assert.Throws<UnauthorizedAccessException>(() => tree.FilesBelow(testDirectory + "B"));
    }

    [Fact]
    public async Task ListFolderTree_UnreadableRoot_Throws()
    {
        var testDirectory = Root + "manga/base/";
        var fileSystem = new MockFileSystem();
        fileSystem.AddDirectory(fileSystem.Path.Join(testDirectory, "A"));

        var ds = new DirectoryService(_logger, UnreadableFolders.Wrap(fileSystem, testDirectory));

        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => ListTree(ds, testDirectory));
    }

    #endregion

    #region CheckFolder

    [Fact]
    public void CheckFolder_ExcludePattern_CountsExcluded()
    {
        var fileSystem = new MockFileSystem();
        // Two levels under the excluded folder, so the exclusion has to carry down to subfolders
        fileSystem.AddFile(Root + "manga/Accel World/Extras/Art/Art Book.cbz", new MockFileData(string.Empty));
        fileSystem.AddFile(Root + "manga/Accel World/Accel World v01.cbz", new MockFileData(string.Empty));
        fileSystem.AddFile(Root + "manga/Berserk/Berserk v01 (Scan).cbz", new MockFileData(string.Empty));
        var ds = new DirectoryService(_logger, fileSystem);

        var check = ds.CheckFolder(Root + "manga", ["**/Extras/**", "*(Scan)*"], LibraryType.Manga);

        Assert.Equal([new FolderCheckDto.FileTypeCountDto(FileTypeGroup.Archive, 3, 2)], check.FileCounts);
        // The scan skips the same files, the counts must agree with it
        var matcher = new GlobMatcher();
        matcher.AddExclude("**/Extras/**");
        matcher.AddExclude("*(Scan)*");
        Assert.Single(ds.ScanFiles(Root + "manga", Parser.ArchiveFileExtensions, matcher));
    }

    [Fact]
    public void CheckFolder_ManyFiles_StopsAtCap()
    {
        var fileSystem = new MockFileSystem();
        for (var i = 0; i < 600; i++)
        {
            fileSystem.AddFile(Root + $"manga/Series {i % 3}/Series v{i}.cbz", new MockFileData(string.Empty));
        }

        var check = new DirectoryService(_logger, fileSystem).CheckFolder(Root + "manga", [], LibraryType.Manga);

        Assert.True(check.CountCapped);
        Assert.Equal(500, check.FileCounts.Sum(c => c.Count));
    }

    [Fact]
    public void CheckFolder_CoverImages_CountedOnlyForImageLibraries()
    {
        var fileSystem = new MockFileSystem();
        fileSystem.AddFile(Root + "books/Author/Title (1)/Title.epub", new MockFileData(string.Empty));
        fileSystem.AddFile(Root + "books/Author/Title (1)/cover.jpg", new MockFileData(string.Empty));
        var ds = new DirectoryService(_logger, fileSystem);

        Assert.Equal([new FolderCheckDto.FileTypeCountDto(FileTypeGroup.Epub, 1, 0)],
            ds.CheckFolder(Root + "books", [], LibraryType.Book).FileCounts);
        Assert.Contains(new FolderCheckDto.FileTypeCountDto(FileTypeGroup.Images, 1, 0),
            ds.CheckFolder(Root + "books", [], LibraryType.Image).FileCounts);
    }

    #endregion

    #region GetParentDirectory

    [Theory]
    [InlineData(@"file.txt", "")]
    [InlineData(@"folder/file.txt", "folder")]
    [InlineData(@"folder/subfolder/file.txt", "folder/subfolder")]
    public void GetParentDirectoryName_ShouldFindParentOfFiles(string path, string expected)
    {
        path = Root + path;
        expected = Root + expected;

        var fileSystem = new MockFileSystem(new Dictionary<string, MockFileData>
        {
            { path, new MockFileData(string.Empty)}
        });

        var ds = new DirectoryService(Substitute.For<ILogger<DirectoryService>>(), fileSystem);
        Assert.Equal(expected, ds.GetParentDirectoryName(path));
    }
    [Theory]
    [InlineData(@"folder", "")]
    [InlineData(@"folder/subfolder", "folder")]
    [InlineData(@"folder/subfolder/another", "folder/subfolder")]
    public void GetParentDirectoryName_ShouldFindParentOfDirectories(string path, string expected)
    {
        path = Root + path;
        expected = Root + expected;

        var fileSystem = new MockFileSystem();
        fileSystem.AddDirectory(path);

        var ds = new DirectoryService(Substitute.For<ILogger<DirectoryService>>(), fileSystem);
        Assert.Equal(expected, ds.GetParentDirectoryName(path));
    }

    #endregion
}
