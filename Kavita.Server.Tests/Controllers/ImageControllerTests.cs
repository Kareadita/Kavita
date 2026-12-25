using System.IO;
using System.Threading;
using System.Threading.Tasks;
using Kavita.API.Database;
using Kavita.API.Repositories;
using Kavita.API.Services;
using Kavita.API.Services.Plus;
using Kavita.API.Services.Metadata;
using Kavita.Models.DTOs;
using Kavita.Server.Controllers;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using NSubstitute;

namespace Kavita.Server.Tests.Controllers;

public class ImageControllerTests
{
    [Fact]
    public async Task GetSeriesCoverImage_SetsCacheHeadersAndSupportsConditionalRequests()
    {
        var tempDir = Path.Join(Path.GetTempPath(), "kavita-image-controller-tests-" + System.Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(tempDir);
        var fileName = "series1.png";
        var path = Path.Join(tempDir, fileName);
        await File.WriteAllBytesAsync(path, [1, 2, 3]);

        var seriesRepo = Substitute.For<ISeriesRepository>();
        seriesRepo.GetSeriesCoverImageAsync(1, Arg.Any<CancellationToken>()).Returns(fileName);
        var unitOfWork = Substitute.For<IUnitOfWork>();
        unitOfWork.SeriesRepository.Returns(seriesRepo);

        var directoryService = Substitute.For<IDirectoryService>();
        directoryService.CoverImageDirectory.Returns(tempDir);

        var controller = new ImageController(unitOfWork, directoryService,
            Substitute.For<ILocalizationService>(), Substitute.For<ICoverDbService>(),
            Substitute.For<IExternalMetadataService>(), Substitute.For<IImageFileService>())
        {
            ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext() }
        };

        var result = await controller.GetSeriesCoverImage(1);

        var fileResult = Assert.IsType<PhysicalFileResult>(result);
        Assert.Equal(path, fileResult.FileName);
        Assert.NotNull(fileResult.EntityTag);
        Assert.False(fileResult.EntityTag!.IsWeak);
        Assert.Contains("no-cache", controller.Response.Headers.CacheControl.ToString());
        Assert.Contains("private", controller.Response.Headers.CacheControl.ToString());

        // A changed cover file produces a different validator so clients re-fetch it.
        var firstTag = fileResult.EntityTag.Tag;
        await File.WriteAllBytesAsync(path, [1, 2, 3, 4]);
        var second = await controller.GetSeriesCoverImage(1);
        var secondResult = Assert.IsType<PhysicalFileResult>(second);
        Assert.NotEqual(firstTag, secondResult.EntityTag!.Tag);

        Directory.Delete(tempDir, true);
    }
}
