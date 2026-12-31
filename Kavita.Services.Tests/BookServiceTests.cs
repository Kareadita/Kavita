using System.IO.Abstractions;
using Kavita.API.Database;
using Kavita.API.Services;
using Kavita.Common;
using Kavita.Common.Helpers;
using Kavita.Models.DTOs.Account;
using Kavita.Models.Entities.Enums;
using Kavita.Models.Entities.Enums.User;
using Kavita.Models.Extensions;
using Kavita.Models.Images;
using Kavita.Services.Images;
using Kavita.Services.Scanner;
using Microsoft.Extensions.Logging;
using NSubstitute;
using VersOne.Epub;

namespace Kavita.Services.Tests;

public class BookServiceTests
{
    private readonly IBookService _bookService;
    private readonly ILogger<BookService> _logger = Substitute.For<ILogger<BookService>>();
    private readonly IMediaErrorService _mediaErrorService = Substitute.For<IMediaErrorService>();
    private readonly IUnitOfWork _unitOfWork = Substitute.For<IUnitOfWork>();

    public BookServiceTests()
    {
        var directoryService = new DirectoryService(Substitute.For<ILogger<DirectoryService>>(), new FileSystem());
        _bookService = new BookService(_logger, directoryService, _mediaErrorService, _unitOfWork);
    }

    [Fact]
    public async Task GetBookPage_PageFails_ReportsTheLibraryFileNotTheCacheCopy()
    {
        var testDirectory = Path.Join(Directory.GetCurrentDirectory(), "../../../Test Data/BookService");
        var libraryFile = Path.GetFullPath(Path.Join(testDirectory, "Role Refinement.epub"));
        var cacheFolder = Path.Join(Path.GetTempPath(), $"BookCache_{Guid.NewGuid():N}");
        var cachedFile = Path.Join(cacheFolder, "Role Refinement.epub");
        Directory.CreateDirectory(cacheFolder);
        File.Copy(libraryFile, cachedFile);
        _unitOfWork.UserRepository.GetAuthKeysForUserId(1, Arg.Any<CancellationToken>()).Returns(
            [new AuthKeyDto { Key = "key", Name = AuthKeyHelper.ImageOnlyKeyName, Provider = AuthKeyProvider.System }]);

        try
        {
            // A null bookmark list throws while the page is scoped, which takes the page-failure path
            await Assert.ThrowsAsync<KavitaException>(() => _bookService.GetBookPage(1, 0, 1, cachedFile, libraryFile,
                "//localhost/api/", null!, []));

            await _mediaErrorService.Received(1).ReportMediaIssueAsync(libraryFile, MediaErrorProducer.BookService,
                MediaErrorReason.CorruptEpub, Arg.Any<Exception>(), Arg.Any<CancellationToken>());
        }
        finally
        {
            Directory.Delete(cacheFolder, true);
        }
    }

    [Fact]
    public void BrokenEpub_ThrowsWithoutReporting()
    {
        var broken = Path.Join(Path.GetTempPath(), $"Broken_{Guid.NewGuid():N}.epub");
        File.WriteAllText(broken, "not an epub");

        try
        {
            Assert.ThrowsAny<Exception>(() => _bookService.GetComicInfo(broken, out _));
            Assert.ThrowsAny<Exception>(() => _bookService.ParseInfo(broken));
            Assert.Empty(_mediaErrorService.ReceivedCalls());
        }
        finally
        {
            File.Delete(broken);
        }
    }

    [Fact]
    public void ValidEpub_OpensStrictly()
    {
        var testDirectory = Path.Join(Directory.GetCurrentDirectory(), "../../../Test Data/BookService");

        _bookService.GetComicInfo(Path.Join(testDirectory, "Role Refinement.epub"), out var strictOpenError);

        Assert.Null(strictOpenError);
    }

    [Theory]
    [InlineData("The Golden Harpoon; Or, Lost Among the Floes A Story of the Whaling Grounds.epub", 16)]
    [InlineData("Non-existent file.epub", 0)]
    [InlineData("Non an ebub.pdf", 0)]
    [InlineData("test_ſ.pdf", 1)] // This is dependent on Docnet bug https://github.com/GowenGit/docnet/issues/80
    [InlineData("test.pdf", 1)]
    public void GetNumberOfPagesTest(string filePath, int expectedPages)
    {
        var testDirectory = Path.Join(Directory.GetCurrentDirectory(), "../../../Test Data/BookService");
        Assert.Equal(expectedPages, _bookService.GetNumberOfPages(Path.Join(testDirectory, filePath)));
    }

    [Fact]
    public void ShouldHaveComicInfo()
    {
        var testDirectory = Path.Join(Directory.GetCurrentDirectory(), "../../../Test Data/BookService");
        var archive = Path.Join(testDirectory, "The Golden Harpoon; Or, Lost Among the Floes A Story of the Whaling Grounds.epub");
        const string summaryInfo = "Book Description";

        var comicInfo = _bookService.GetComicInfo(archive, out _);
        Assert.NotNull(comicInfo);
        Assert.Equal(summaryInfo, comicInfo.Summary);
        Assert.Equal("genre1, genre2", comicInfo.Genre);
    }

    /// <summary>
    /// This tests an edge case where there is bad metadata
    /// </summary>
    [Fact]
    public void ShouldHaveComicInfo_WithAuthors()
    {
        var testDirectory = Path.Join(Directory.GetCurrentDirectory(), "../../../Test Data/BookService");
        var archive = Path.Join(testDirectory, "The Golden Harpoon; Or, Lost Among the Floes A Story of the Whaling Grounds.epub");

        var comicInfo = _bookService.GetComicInfo(archive, out _);
        Assert.NotNull(comicInfo);
        Assert.Equal("Roger Starbuck,Junya Inoue", comicInfo.Writer);
    }

    [Fact]
    public void ShouldHaveComicInfo_WithAuthors_ForRoleRefinement()
    {
        var testDirectory = Path.Join(Directory.GetCurrentDirectory(), "../../../Test Data/BookService");
        var archive = Path.Join(testDirectory, "Role Refinement.epub");

        var comicInfo = _bookService.GetComicInfo(archive, out _);
        Assert.NotNull(comicInfo);
        Assert.Equal("미아키 스가루", comicInfo.Writer); // This should not use the fallback for the test case ShouldHaveComicInfo_WithAuthors
    }

    [Fact]
    public void ShouldHaveComicInfo_WithEachCollectionCommaSeparated()
    {
        var testDirectory = Path.Join(Directory.GetCurrentDirectory(), "../../../Test Data/BookService");
        var archive = Path.Join(testDirectory, "Two Collections.epub");

        var comicInfo = _bookService.GetComicInfo(archive, out _);
        Assert.NotNull(comicInfo);
        Assert.Equal("Star Wars Legends,New Jedi Order", comicInfo.SeriesGroup);
    }

    [Fact]
    public void ShouldParseAsVolumeGroup_WithoutSeriesIndex()
    {
        var testDirectory = Path.Join(Directory.GetCurrentDirectory(), "../../../Test Data/BookService");
        var archive = Path.Join(testDirectory, "TitleWithVolume_NoSeriesOrSeriesIndex.epub");

        var comicInfo = _bookService.GetComicInfo(archive, out _);
        Assert.NotNull(comicInfo);
        Assert.Equal("1", comicInfo.Volume);
        Assert.Equal("Accel World", comicInfo.Series);
    }

    [Fact]
    public void ShouldParseAsVolumeGroup_WithSeriesIndex()
    {
        var testDirectory = Path.Join(Directory.GetCurrentDirectory(), "../../../Test Data/BookService");
        var archive = Path.Join(testDirectory, "TitleWithVolume.epub");

        var comicInfo = _bookService.GetComicInfo(archive, out _);
        Assert.NotNull(comicInfo);
        Assert.Equal("1.0", comicInfo.Volume);
        Assert.Equal("Accel World", comicInfo.Series);
    }

    [Fact]
    public void ShouldHaveComicInfoForPdf()
    {
        var testDirectory = Path.Join(Directory.GetCurrentDirectory(), "../../../Test Data/BookService");
        var document = Path.Join(testDirectory, "test.pdf");
        var comicInfo = _bookService.GetComicInfo(document, out _);
        Assert.NotNull(comicInfo);
        Assert.Equal("Variations Chromatiques de concert", comicInfo.Title);
        Assert.Equal("Georges Bizet \\(1838-1875\\)", comicInfo.Writer);
    }

    [Fact]
    public void GetCoverImage_Pdf_ProducesValidImage()
    {
        // End-to-end coverage for the NetVips GetPdfPage migration: Docnet renders page 0 to raw
        // BGRA bytes, GetPdfPage reorders to RGBA and encodes a PNG, then the image pipeline
        // (NetVips) thumbnails it. A malformed intermediate PNG would throw or yield an empty file.
        var testDirectory = Path.Join(Directory.GetCurrentDirectory(), "../../../Test Data/BookService");
        var document = Path.Join(testDirectory, "test.pdf");
        var outputDirectory = Path.Join(Path.GetTempPath(), $"PdfCoverOutput_{Guid.NewGuid():N}");
        Directory.CreateDirectory(outputDirectory);

        try
        {
            using var cover = _bookService.OpenCover(document);
            Assert.NotNull(cover);
            var coverFile = new ImagePipeline(Substitute.For<ILogger<ImagePipeline>>())
                .Write(cover.Source, ImageKind.ChapterCover, new ImagePolicy(EncodeFormat.PNG, CoverImageSize.Default),
                    outputDirectory, "test_pdf_cover" + EncodeFormat.PNG.GetExtension())
                .FileName;

            Assert.False(string.IsNullOrEmpty(coverFile), "Expected a cover image to be produced for the PDF");

            var fullPath = Path.Join(outputDirectory, coverFile);
            Assert.True(File.Exists(fullPath), $"Cover image was not written to {fullPath}");

            // Reload the written cover and confirm it is a valid, non-empty raster.
            using var image = NetVips.Image.NewFromFile(fullPath);
            Assert.True(image.Width > 0 && image.Height > 0,
                $"Expected a non-empty cover image, got {image.Width}x{image.Height}");
        }
        finally
        {
            if (Directory.Exists(outputDirectory))
            {
                Directory.Delete(outputDirectory, recursive: true);
            }
        }
    }

    //[Fact]
    public void ShouldUsePdfInfoDict()
    {
        var testDirectory = Path.Join(Directory.GetCurrentDirectory(), "../../../Test Data/ScannerService/Library/Books/PDFs");
        var document = Path.Join(testDirectory, "Rollo at Work SP01.pdf");
        var comicInfo = _bookService.GetComicInfo(document, out _);
        Assert.NotNull(comicInfo);
        Assert.Equal("Rollo at Work", comicInfo.Title);
        Assert.Equal("Jacob Abbott", comicInfo.Writer);
        Assert.Equal(2008, comicInfo.Year);
    }

    [Fact]
    public void ShouldHandleIndirectPdfObjects()
    {
        var testDirectory = Path.Join(Directory.GetCurrentDirectory(), "../../../Test Data/BookService");
        var document = Path.Join(testDirectory, "indirect.pdf");
        var comicInfo = _bookService.GetComicInfo(document, out _);
        Assert.NotNull(comicInfo);
        Assert.Equal(2018, comicInfo.Year);
        Assert.Equal(8, comicInfo.Month);
    }

    [Fact]
    public void ShouldHandleIndirectPdfMetadataLength()
    {
        var testDirectory = Path.Join(Directory.GetCurrentDirectory(), "../../../Test Data/BookService");
        var document = Path.Join(testDirectory, "indirect-length.pdf");
        var comicInfo = _bookService.GetComicInfo(document, out _);
        Assert.NotNull(comicInfo);
        Assert.Equal("Indirect Length Sample", comicInfo.Title);
    }

    [Theory]
    [InlineData(3, "-1", "Invalid indirect /Length")]
    [InlineData(3, "2147483648", "Invalid indirect /Length")]
    [InlineData(3, "999999", "Invalid /Length for metadata stream")]
    [InlineData(3, "1\njunk", "Expected endobj after indirect /Length")]
    [InlineData(9, "1", "Expected object header for indirect /Length")]
    public void IndirectPdfMetadataLength_Malformed_Throws(int lengthObjectNumber, string lengthObjectBody,
        string expectedMessage)
    {
        var objects = new[]
        {
            "<< /Type /Catalog /Metadata 2 0 R >>",
            "<< /Type /Metadata /Subtype /XML /Length 3 0 R >>\nstream\nx\nendstream",
            lengthObjectBody,
        };
        var pdf = "%PDF-1.4\n";
        var offsets = new List<int>();
        for (var i = 0; i < objects.Length; i++)
        {
            offsets.Add(pdf.Length);
            var number = i == 2 ? lengthObjectNumber : i + 1;
            pdf += $"{number} 0 obj\n{objects[i]}\nendobj\n";
        }

        var xref = pdf.Length;
        pdf += "xref\n0 4\n0000000000 65535 f \n";
        foreach (var offset in offsets)
        {
            pdf += $"{offset:D10} 00000 n \n";
        }

        pdf += $"trailer\n<< /Size 4 /Root 1 0 R >>\nstartxref\n{xref}\n%%EOF\n";

        var document = Path.Join(Path.GetTempPath(), $"IndirectLength_{Guid.NewGuid():N}.pdf");
        File.WriteAllText(document, pdf);
        try
        {
            var ex = Assert.ThrowsAny<Exception>(() => _bookService.GetComicInfo(document, out _));
            Assert.Equal(expectedMessage, ex.Message);
        }
        finally
        {
            File.Delete(document);
        }
    }

    [Fact]
    public void EncryptedPdf_ThrowsForTheScannerToRecord()
    {
        var testDirectory = Path.Join(Directory.GetCurrentDirectory(), "../../../Test Data/BookService");
        var document = Path.Join(testDirectory, "encrypted.pdf");

        var ex = Assert.ThrowsAny<Exception>(() => _bookService.GetComicInfo(document, out _));
        Assert.Equal("Encryption not supported", ex.Message);
    }

    [Fact]
    public void SeriesFallBackToMetadataTitle()
    {
        var ds = new DirectoryService(Substitute.For<ILogger<DirectoryService>>(), new FileSystem());
        var pdfParser = new PdfParser(ds);

        var testDirectory = Path.Join(Directory.GetCurrentDirectory(), "../../../Test Data/BookService");
        var filePath = Path.Join(testDirectory, "Bizet-Variations_Chromatiques_de_concert_Theme_A4.pdf");

        var comicInfo = _bookService.GetComicInfo(filePath, out _);
        Assert.NotNull(comicInfo);

        var parserInfo = pdfParser.Parse(filePath, testDirectory, ds.GetParentDirectoryName(testDirectory), LibraryType.Book, true, comicInfo).Info;
        Assert.NotNull(parserInfo);
        Assert.Equal(parserInfo.Title, comicInfo.Title);
        Assert.Equal(parserInfo.Series, comicInfo.Title);
    }

    /// <summary>
    /// Tests that the ./ rewrite hack works as expected
    /// </summary>
    [Fact]
    public async Task ShouldBeAbleToLookUpImage()
    {
        var testDirectory = Path.Join(Directory.GetCurrentDirectory(), "../../../Test Data/BookService");
        var filePath = Path.Join(testDirectory, "Relative Key Test File.epub");

        var result = await _bookService.GetResourceAsync(filePath, "./images/titlepage800.png");

        Assert.True(result.IsSuccess);
        Assert.Equal("image/png", result.ContentType);
    }

    [Theory]
    [InlineData("images/V02%20TBC.jpg", "images%2FV02%20TBC.jpg")]
    [InlineData("images/V02 TBC.jpg", "images%2FV02%20TBC.jpg")]
    [InlineData("images/100% cover.jpg", "images%2F100%25%20cover.jpg")]
    public void EncodeResourcePath_EncodesPathExactlyOnce(string resourcePath, string expected)
    {
        Assert.Equal(expected, BookService.EncodeResourcePath(resourcePath));
    }

    [Fact]
    public async Task GracefullyHandleDuplicateSpineEntry()
    {
        var testDirectory = Path.Join(Directory.GetCurrentDirectory(), "../../../Test Data/BookService");
        var bookFilePath = Path.Join(testDirectory, "duplicate-spine-entry.epub");

        var book = await EpubReader.OpenBookAsync(bookFilePath);
        var pageMapping = await BookService.CreateKeyToPageMappingAsync(book);

        Assert.Equal(
            new Dictionary<string, int> { { "text00000.html", 0 } },
            pageMapping);
    }
}
