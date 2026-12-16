using System.Collections;
using Flurl.Http.Testing;
using Kavita.API.Services;
using Kavita.API.Services.SignalR;
using Kavita.Common.EnvironmentInfo;
using Kavita.Models.DTOs.SignalR;
using Kavita.Models.DTOs.Update;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Logging;
using NSubstitute;

namespace Kavita.Services.Tests;

public class VersionUpdaterServiceTests : IDisposable
{
    private readonly ILogger<VersionUpdaterService> _logger = Substitute.For<ILogger<VersionUpdaterService>>();
    private readonly IEventHub _eventHub = Substitute.For<IEventHub>();
    private readonly IDirectoryService _directoryService = Substitute.For<IDirectoryService>();
    private readonly VersionUpdaterService _service;
    private readonly string _tempPath;
    private readonly HttpTest _httpTest;

    public VersionUpdaterServiceTests()
    {
        // Create temp directory for cache
        _tempPath = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString());
        Directory.CreateDirectory(_tempPath);
        _directoryService.LongTermCacheDirectory.Returns(_tempPath);

        var fileCacheService = new FileCacheService(_directoryService, Substitute.For<ILogger<FileCacheService>>());
        var githubApiService = new GithubApiService(fileCacheService, new MemoryCache(new MemoryCacheOptions()),
            Substitute.For<ILogger<GithubApiService>>());
        _service = new VersionUpdaterService(_logger, _eventHub, githubApiService, fileCacheService);

        // Setup HTTP testing
        _httpTest = new HttpTest();

        // Mock BuildInfo.Version for consistent testing
        typeof(BuildInfo).GetProperty(nameof(BuildInfo.Version))?.SetValue(null, new Version("0.5.0.0"));
    }

    public void Dispose()
    {
        _httpTest.Dispose();

        // Cleanup temp directory
        if (Directory.Exists(_tempPath))
        {
            Directory.Delete(_tempPath, true);
        }

        // Reset BuildInfo.Version
        typeof(BuildInfo).GetProperty(nameof(BuildInfo.Version))?.SetValue(null, null);
        GC.SuppressFinalize(this);
    }

    [Fact]
    public async Task CheckForUpdate_ShouldReturnNull_WhenGithubApiReturnsNull()
    {

        _httpTest.RespondWith("null");


        var result = await _service.CheckForUpdate();


        Assert.Null(result);
    }

    // Depends on BuildInfo.CurrentVersion
    //[Fact]
    public async Task CheckForUpdate_ShouldReturnUpdateNotification_WhenNewVersionIsAvailable()
    {

        var githubResponse = new
        {
            tag_name = "v0.6.0",
            name = "Release 0.6.0",
            body = "# Added\n- Feature 1\n- Feature 2\n# Fixed\n- Bug 1\n- Bug 2",
            html_url = "https://github.com/Kareadita/Kavita/releases/tag/v0.6.0",
            published_at = DateTime.UtcNow.ToString("o")
        };

        _httpTest.RespondWithJson(githubResponse);


        var result = await _service.CheckForUpdate();


        Assert.NotNull(result);
        Assert.Equal("0.6.0", result.UpdateVersion);
        Assert.Equal("0.5.0.0", result.CurrentVersion);
        Assert.True(result.IsReleaseNewer);
        Assert.Equal(2, result.Added.Count);
        Assert.Equal(2, result.Fixed.Count);
    }

    //[Fact]
    public async Task CheckForUpdate_ShouldDetectEqualVersion()
    {
        // I can't figure this out
        typeof(BuildInfo).GetProperty(nameof(BuildInfo.Version))?.SetValue(null, new Version("0.5.0.0"));


        var githubResponse = new
        {
            tag_name = "v0.5.0",
            name = "Release 0.5.0",
            body = "# Added\n- Feature 1",
            html_url = "https://github.com/Kareadita/Kavita/releases/tag/v0.5.0",
            published_at = DateTime.UtcNow.ToString("o")
        };

        _httpTest.RespondWithJson(githubResponse);


        var result = await _service.CheckForUpdate();


        Assert.NotNull(result);
        Assert.True(result.IsReleaseEqual);
        Assert.False(result.IsReleaseNewer);
    }


    //[Fact]
    public async Task PushUpdate_ShouldSendUpdateEvent_WhenNewerVersionAvailable()
    {

        var update = new UpdateNotificationDto
        {
            UpdateVersion = "0.6.0",
            CurrentVersion = "0.5.0.0",
            UpdateBody = "",
            UpdateTitle = null,
            UpdateUrl = null,
            PublishDate = null
        };


        await _service.PushUpdate(update);


        await _eventHub.Received(1).SendMessageAsync(
            Arg.Is(MessageFactory.UpdateAvailable),
            Arg.Any<SignalRMessageDto>(),
            Arg.Is(true)
        );
    }

    [Fact]
    public async Task PushUpdate_ShouldNotSendUpdateEvent_WhenVersionIsEqual()
    {

        var update = new UpdateNotificationDto
        {
            UpdateVersion = "0.5.0.0",
            CurrentVersion = "0.5.0.0",
            UpdateBody = "",
            UpdateTitle = null,
            UpdateUrl = null,
            PublishDate = null
        };


        await _service.PushUpdate(update);


        await _eventHub.DidNotReceive().SendMessageAsync(
            Arg.Any<string>(),
            Arg.Any<SignalRMessageDto>(),
            Arg.Any<bool>()
        );
    }

    [Fact]
    public async Task GetAllReleases_ShouldReturnReleases_LimitedByCount()
    {

        var releases = new List<object>
        {
            new
            {
                tag_name = "v0.7.0",
                name = "Release 0.7.0",
                body = "# Added\n- Feature A",
                html_url = "https://github.com/Kareadita/Kavita/releases/tag/v0.7.0",
                published_at = DateTime.UtcNow.AddDays(-1).ToString("o")
            },
            new
            {
                tag_name = "v0.6.0",
                name = "Release 0.6.0",
                body = "# Added\n- Feature B",
                html_url = "https://github.com/Kareadita/Kavita/releases/tag/v0.6.0",
                published_at = DateTime.UtcNow.AddDays(-10).ToString("o")
            },
            new
            {
                tag_name = "v0.5.0",
                name = "Release 0.5.0",
                body = "# Added\n- Feature C",
                html_url = "https://github.com/Kareadita/Kavita/releases/tag/v0.5.0",
                published_at = DateTime.UtcNow.AddDays(-20).ToString("o")
            }
        };

        _httpTest.RespondWithJson(releases);


        var result = await _service.GetAllReleases(2);


        Assert.Equal(2, result.Count);
        Assert.Equal("0.7.0.0", result[0].UpdateVersion);
        Assert.Equal("0.6.0", result[1].UpdateVersion);
    }

    [Fact]
    public async Task GetAllReleases_ShouldUseCachedData_WhenCacheIsValid()
    {

        var releases = new List<UpdateNotificationDto>
        {
            new()
            {
                UpdateVersion = "0.6.0",
                CurrentVersion = "0.5.0.0",
                PublishDate = DateTime.UtcNow.AddDays(-10)
                    .ToString("o"),
                UpdateBody = "",
                UpdateTitle = null,
                UpdateUrl = null
            }
        };
        releases.Add(new()
        {
            UpdateVersion = "0.7.0",
            CurrentVersion = "0.5.0.0",
            PublishDate = DateTime.UtcNow.AddDays(-1)
                .ToString("o"),
            UpdateBody = "",
            UpdateTitle = null,
            UpdateUrl = null
        });

        // Create cache file
        Directory.CreateDirectory(Path.Combine(_tempPath, FileCacheService.VersionDirectory));
        var cacheFilePath = Path.Combine(_tempPath, FileCacheService.VersionDirectory, "releases.json");
        await File.WriteAllTextAsync(cacheFilePath, System.Text.Json.JsonSerializer.Serialize(releases));
        File.SetLastWriteTimeUtc(cacheFilePath, DateTime.UtcNow); // Ensure it's fresh


        var result = await _service.GetAllReleases();


        Assert.Equal(2, result.Count);
        Assert.Empty(_httpTest.CallLog); // No HTTP calls made
    }

    [Fact]
    public async Task GetAllReleases_ShouldFetchNewData_WhenCacheIsExpired()
    {

        var releases = new List<UpdateNotificationDto>
        {
            new()
            {
                UpdateVersion = "0.6.0",
                CurrentVersion = "0.5.0.0",
                PublishDate = DateTime.UtcNow.AddDays(-10)
                    .ToString("o"),
                UpdateBody = null,
                UpdateTitle = null,
                UpdateUrl = null
            }
        };

        // Create expired cache file
        var cacheFilePath = Path.Combine(_tempPath, "github_releases_cache.json");
        await File.WriteAllTextAsync(cacheFilePath, System.Text.Json.JsonSerializer.Serialize(releases));
        File.SetLastWriteTimeUtc(cacheFilePath, DateTime.UtcNow.AddHours(-2)); // Expired (older than 1 hour)

        // Setup HTTP response for new fetch
        var newReleases = new List<object>
        {
            new
            {
                tag_name = "v0.7.0",
                name = "Release 0.7.0",
                body = "# Added\n- Feature A",
                html_url = "https://github.com/Kareadita/Kavita/releases/tag/v0.7.0",
                published_at = DateTime.UtcNow.ToString("o")
            }
        };

        _httpTest.RespondWithJson(newReleases);


        var result = await _service.GetAllReleases();


        Assert.Single((IEnumerable)result);
        Assert.Equal("0.7.0.0", result[0].UpdateVersion);
        Assert.NotEmpty(_httpTest.CallLog); // HTTP call was made
    }

    public async Task GetNumberOfReleasesBehind_ShouldReturnCorrectCount()
    {

        var releases = new List<object>
        {
            new
            {
                tag_name = "v0.7.0",
                name = "Release 0.7.0",
                body = "# Added\n- Feature A",
                html_url = "https://github.com/Kareadita/Kavita/releases/tag/v0.7.0",
                published_at = DateTime.UtcNow.AddDays(-1).ToString("o")
            },
            new
            {
                tag_name = "v0.6.0",
                name = "Release 0.6.0",
                body = "# Added\n- Feature B",
                html_url = "https://github.com/Kareadita/Kavita/releases/tag/v0.6.0",
                published_at = DateTime.UtcNow.AddDays(-10).ToString("o")
            },
            new
            {
                tag_name = "v0.5.0",
                name = "Release 0.5.0",
                body = "# Added\n- Feature C",
                html_url = "https://github.com/Kareadita/Kavita/releases/tag/v0.5.0",
                published_at = DateTime.UtcNow.AddDays(-20).ToString("o")
            }
        };

        _httpTest.RespondWithJson(releases);


        var result = await _service.GetNumberOfReleasesBehind();


        Assert.Equal(2 + 1, result); // Behind 0.7.0 and 0.6.0  - We have to add 1 because the current release is > 0.7.0
    }

    public async Task GetNumberOfReleasesBehind_ShouldReturnCorrectCount_WithNightlies()
    {

        var releases = new List<object>
        {
            new
            {
                tag_name = "v0.7.1",
                name = "Release 0.7.1",
                body = "# Added\n- Feature A",
                html_url = "https://github.com/Kareadita/Kavita/releases/tag/v0.7.1",
                published_at = DateTime.UtcNow.AddDays(-1).ToString("o")
            },
            new
            {
                tag_name = "v0.7.0",
                name = "Release 0.7.0",
                body = "# Added\n- Feature A",
                html_url = "https://github.com/Kareadita/Kavita/releases/tag/v0.7.0",
                published_at = DateTime.UtcNow.AddDays(-10).ToString("o")
            },
        };

        _httpTest.RespondWithJson(releases);


        var result = await _service.GetNumberOfReleasesBehind();


        Assert.Equal(2, result); //  We have to add 1 because the current release is > 0.7.0
    }

    [Fact]
    public async Task ParseReleaseBody_ShouldExtractSections()
    {

        var githubResponse = new
        {
            tag_name = "v0.6.0",
            name = "Release 0.6.0",
            body = "This is a great release with many improvements!\n\n# Added\n- Feature 1\n- Feature 2\n# Fixed\n- Bug 1\n- Bug 2\n# Changed\n- Change 1\n# Developer\n- Dev note 1",
            html_url = "https://github.com/Kareadita/Kavita/releases/tag/v0.6.0",
            published_at = DateTime.UtcNow.ToString("o")
        };

        _httpTest.RespondWithJson(new List<object> { githubResponse });


        var result = await _service.CheckForUpdate();


        Assert.NotNull(result);
        Assert.Equal(2, result.Added.Count);
        Assert.Equal(2, result.Fixed.Count);
        Assert.Equal(1, result.Changed.Count);
        Assert.Equal(1, result.Developer.Count);
        Assert.Contains("This is a great release", result.BlogPart);
    }

    [Fact]
    public async Task GetAllReleases_ShouldHandleNightlyBuilds()
    {

        // Set BuildInfo.Version to a nightly build version
        typeof(BuildInfo).GetProperty(nameof(BuildInfo.Version))?.SetValue(null, new Version("0.7.1.0"));

        // Mock regular releases
        var releases = new List<object>
        {
            new
            {
                tag_name = "v0.7.0",
                name = "Release 0.7.0",
                body = "# Added\n- Feature A",
                html_url = "https://github.com/Kareadita/Kavita/releases/tag/v0.7.0",
                published_at = DateTime.UtcNow.AddDays(-1).ToString("o")
            },
            new
            {
                tag_name = "v0.6.0",
                name = "Release 0.6.0",
                body = "# Added\n- Feature B",
                html_url = "https://github.com/Kareadita/Kavita/releases/tag/v0.6.0",
                published_at = DateTime.UtcNow.AddDays(-10).ToString("o")
            }
        };

        _httpTest.RespondWithJson(releases);

        // Mock commit info for develop branch
        _httpTest.RespondWithJson(new List<object>());


        var result = await _service.GetAllReleases();


        Assert.NotNull(result);
        Assert.True(result[0].IsOnNightlyInRelease);
    }

    [Fact]
    public async Task GetAllReleases_ServesStaleCache_WhenGithubFails()
    {
        await WriteReleasesCache(TimeSpan.FromHours(3), "0.7.0", "0.6.0");
        _httpTest.RespondWith("{\"message\":\"API rate limit exceeded\"}", 403, RateLimitExhaustedHeaders());

        var result = await _service.GetAllReleases();

        Assert.Equal(2, result.Count);
        Assert.Equal("0.7.0", result[0].UpdateVersion);
    }

    [Fact]
    public async Task GetAllReleases_DoesNotFetchNightlies_OnStableBuild()
    {
        _httpTest.RespondWithJson(new List<object> { Release(BuildInfo.Version.ToString(), 1), Release("0.6.0", 10) });

        var result = await _service.GetAllReleases();

        Assert.Equal(2, result.Count);
        Assert.Single(_httpTest.CallLog);
    }

    [Fact]
    public async Task CheckForUpdate_WrapsBareVideoAsset_InVideoTag()
    {
        const string videoUrl = "https://github.com/user-attachments/assets/8f33cf39-0f96-4a31-b409-50513eb8657e";
        const string imageUrl = "https://github.com/user-attachments/assets/251595ad-3de4-49d8-b538-a9c31ccbdb60";
        var body = $"{videoUrl}\r\n\r\nKobo sync is here.\r\n\r\n<img width=\"2160\" height=\"2880\" alt=\"kobo books\" src=\"{imageUrl}\" />\r\n\r\n# Added\r\n- Added: Kobo sync";
        _httpTest.RespondWithJson(new List<object> { Release("0.6.0", 1, body) });

        var result = await _service.CheckForUpdate();

        Assert.NotNull(result);
        var expectedVideo = $"<video src=\"{videoUrl}\" controls muted preload=\"metadata\"></video>";
        Assert.Contains(expectedVideo, result.BlogPart);
        Assert.Contains(expectedVideo, result.UpdateBody);
        Assert.DoesNotContain($"<video src=\"{imageUrl}\"", result.BlogPart);
        Assert.Contains($"src=\"{imageUrl}\"", result.BlogPart);
    }

    [Fact]
    public async Task CheckForUpdate_LeavesInlineAssetLink_Alone()
    {
        const string url = "https://github.com/user-attachments/assets/8f33cf39-0f96-4a31-b409-50513eb8657e";
        _httpTest.RespondWithJson(new List<object> { Release("0.6.0", 1, $"See {url} for a demo\n\n# Added\n- Feature") });

        var result = await _service.CheckForUpdate();

        Assert.NotNull(result);
        Assert.DoesNotContain("<video", result.BlogPart);
    }

    private static object Release(string version, int daysAgo, string body = "# Added\n- Feature")
    {
        return new
        {
            tag_name = $"v{version}",
            name = $"Release {version}",
            body,
            html_url = $"https://github.com/Kareadita/Kavita/releases/tag/v{version}",
            published_at = DateTime.UtcNow.AddDays(-daysAgo).ToString("o")
        };
    }

    private async Task WriteReleasesCache(TimeSpan age, params string[] versions)
    {
        var releases = versions.Select((v, i) => new UpdateNotificationDto
        {
            UpdateVersion = v,
            CurrentVersion = "0.5.0.0",
            PublishDate = DateTime.UtcNow.AddDays(-i).ToString("o"),
            UpdateBody = string.Empty,
            UpdateTitle = $"Release {v}",
            UpdateUrl = string.Empty
        }).ToList();

        Directory.CreateDirectory(Path.Combine(_tempPath, FileCacheService.VersionDirectory));
        var cacheFilePath = Path.Combine(_tempPath, FileCacheService.VersionDirectory, "releases.json");
        await File.WriteAllTextAsync(cacheFilePath, System.Text.Json.JsonSerializer.Serialize(releases));
        File.SetLastWriteTimeUtc(cacheFilePath, DateTime.UtcNow - age);
    }

    private static Dictionary<string, string> RateLimitExhaustedHeaders()
    {
        return new Dictionary<string, string>
        {
            { "X-RateLimit-Limit", "60" },
            { "X-RateLimit-Remaining", "0" },
            { "X-RateLimit-Reset", DateTimeOffset.UtcNow.AddHours(1).ToUnixTimeSeconds().ToString() }
        };
    }
}
