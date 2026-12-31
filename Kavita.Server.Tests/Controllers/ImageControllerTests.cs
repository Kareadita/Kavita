using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using Kavita.API.Database;
using Kavita.API.Repositories;
using Kavita.API.Services;
using Kavita.API.Services.Plus;
using Kavita.API.Services.Metadata;
using Kavita.Server.Controllers;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Infrastructure;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;

namespace Kavita.Server.Tests.Controllers;

public sealed class ImageControllerTests : IDisposable
{
    private const string CoverName = "series1.png";

    private readonly string _coverDir = Directory.CreateTempSubdirectory("kavita-image-controller-tests-").FullName;
    private readonly string _coverPath;
    private readonly ServiceProvider _services = new ServiceCollection()
        .AddLogging()
        .AddSingleton<IActionResultExecutor<FileStreamResult>, FileStreamResultExecutor>()
        .BuildServiceProvider();

    public ImageControllerTests()
    {
        _coverPath = Path.Join(_coverDir, CoverName);
        File.WriteAllBytes(_coverPath, [1, 2, 3]);
    }

    public void Dispose()
    {
        _services.Dispose();
        Directory.Delete(_coverDir, true);
    }

    [Fact]
    public async Task GetSeriesCoverImage_RequiresRevalidation()
    {
        var response = await RequestSeriesCover();

        Assert.Equal(StatusCodes.Status200OK, response.StatusCode);
        Assert.Equal("image/png", response.ContentType);
        Assert.Equal("private, no-cache", response.Headers.CacheControl);
        Assert.False(string.IsNullOrEmpty(response.Headers.ETag));
        Assert.False(string.IsNullOrEmpty(response.Headers.LastModified));
    }

    [Fact]
    public async Task GetSeriesCoverImage_UnchangedCover_ReturnsNotModified()
    {
        var first = await RequestSeriesCover();

        var second = await RequestSeriesCover(first);

        Assert.Equal(StatusCodes.Status304NotModified, second.StatusCode);
        Assert.Equal("private, no-cache", second.Headers.CacheControl);
        Assert.Equal(first.Headers.ETag, second.Headers.ETag);
    }

    /// <summary>
    /// The new file has the same name and size, and is older than the cached one, so Last-Modified alone would
    /// answer 304
    /// </summary>
    [Fact]
    public async Task GetSeriesCoverImage_ReplacedCover_ReturnsNewCover()
    {
        var first = await RequestSeriesCover();
        await File.WriteAllBytesAsync(_coverPath, [4, 5, 6]);
        File.SetLastWriteTimeUtc(_coverPath, DateTime.UtcNow.AddDays(-1));

        var second = await RequestSeriesCover(first);

        Assert.Equal(StatusCodes.Status200OK, second.StatusCode);
        Assert.NotEqual(first.Headers.ETag, second.Headers.ETag);
        Assert.Equal([4, 5, 6], ((MemoryStream) second.Body).ToArray());
    }

    [Fact]
    public async Task GetSeriesCoverImage_MissingFile_ReturnsNotFound()
    {
        File.Delete(_coverPath);

        var response = await RequestSeriesCover();

        Assert.Equal(StatusCodes.Status404NotFound, response.StatusCode);
        Assert.True(string.IsNullOrEmpty(response.Headers.CacheControl));
    }

    [Fact]
    public async Task GetSeriesCoverImage_CoverRemovedWhileServing_SendsOpenedCover()
    {
        var response = await RequestSeriesCover(beforeResult: () => File.Delete(_coverPath));

        Assert.Equal(StatusCodes.Status200OK, response.StatusCode);
        Assert.Equal([1, 2, 3], ((MemoryStream) response.Body).ToArray());
    }

    /// <summary>
    /// Runs the endpoint and its result, as a client that has <paramref name="cached"/> stored
    /// </summary>
    private async Task<HttpResponse> RequestSeriesCover(HttpResponse? cached = null, Action? beforeResult = null)
    {
        var seriesRepository = Substitute.For<ISeriesRepository>();
        seriesRepository.GetSeriesCoverImageAsync(1, Arg.Any<CancellationToken>()).Returns(CoverName);
        var unitOfWork = Substitute.For<IUnitOfWork>();
        unitOfWork.SeriesRepository.Returns(seriesRepository);
        var directoryService = Substitute.For<IDirectoryService>();
        directoryService.CoverImageDirectory.Returns(_coverDir);

        var httpContext = new DefaultHttpContext { RequestServices = _services };
        httpContext.Request.Method = HttpMethods.Get;
        httpContext.Response.Body = new MemoryStream();
        if (cached != null)
        {
            httpContext.Request.Headers.IfNoneMatch = cached.Headers.ETag;
            httpContext.Request.Headers.IfModifiedSince = cached.Headers.LastModified;
        }

        var controller = new ImageController(unitOfWork, directoryService,
            Substitute.For<ILocalizationService>(), Substitute.For<ICoverDbService>(),
            Substitute.For<IExternalMetadataService>(), Substitute.For<IImageFileService>())
        {
            ControllerContext = new ControllerContext { HttpContext = httpContext }
        };

        var result = await controller.GetSeriesCoverImage(1);
        beforeResult?.Invoke();
        await result.ExecuteResultAsync(controller.ControllerContext);

        return httpContext.Response;
    }
}
