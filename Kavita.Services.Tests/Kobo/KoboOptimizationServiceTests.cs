using System.IO.Abstractions;
using System.IO.Abstractions.TestingHelpers;
using Kavita.API.Database;
using Kavita.API.OpenTelemetry;
using Kavita.API.Repositories;
using Kavita.API.Services;
using Kavita.API.Services.Kobo;
using Kavita.API.Services.Reading;
using Kavita.Models.DTOs;
using Kavita.Models.Entities.Enums;
using Kavita.Models.Entities.Kobo;
using Kavita.Models.Kobo;
using Kavita.Services.Kobo;
using Microsoft.Extensions.Logging;
using NSubstitute;

namespace Kavita.Services.Tests.Kobo;

public class KoboOptimizationServiceTests
{
    [Fact]
    public async Task GetKoboDownloadPathAsync_Epub_ConversionFails_ReturnsEpubPath()
    {
        const string epubPath = "/books/a.epub";
        var kepubify = Substitute.For<IKepubifyConverterService>();
        kepubify.BuildKepubifyPath(Arg.Any<int>()).Returns("/temp/a.kepub.epub");
        kepubify.ConvertEpubToKepub(Arg.Any<string>(), Arg.Any<string>(), Arg.Any<CancellationToken>()).Returns(false);

        var chapterRepository = Substitute.For<IChapterRepository>();
        chapterRepository.GetChapterDtoAsync(1, 1, Arg.Any<CancellationToken>()).Returns(new ChapterDto
        {
            Id = 1,
            Files = [new MangaFileDto { FilePath = epubPath, Format = MangaFormat.Epub }],
        });
        var unitOfWork = Substitute.For<IUnitOfWork>();
        unitOfWork.ChapterRepository.Returns(chapterRepository);

        var service = new KoboOptimizationService(Substitute.For<ILocalizationService>(),
            Substitute.For<IDirectoryService>(), kepubify, Substitute.For<IFileSystem>(), Substitute.For<IEntityNamingService>(),
            unitOfWork, Substitute.For<IKoboBuildService>(), Substitute.For<IReadingProfileService>(),
            Substitute.For<ILogger<KoboOptimizationService>>(), Substitute.For<IKoboMetrics>());

        Assert.Equal(epubPath, await service.GetKoboDownloadPathAsync(1, 1, true, null, CancellationToken.None));
    }

    [Fact]
    public async Task GetKoboDownloadPathAsync_DirectionOverride_BeatsReadingProfile()
    {
        var profile = Profile(KoboDevicePreset.LibraTwo);
        profile.ReadingDirectionOverride = ReadingDirection.RightToLeft;

        var request = await BuildArchive(profile, ReadingDirection.LeftToRight);

        Assert.Equal(ReadingDirection.RightToLeft, request.ReadingDirection);
    }

    [Fact]
    public async Task GetKoboDownloadPathAsync_PresetChange_ChangesKepubPath()
    {
        var libraTwo = await BuildArchive(Profile(KoboDevicePreset.LibraTwo));
        var claraColour = await BuildArchive(Profile(KoboDevicePreset.ClaraColour));

        Assert.NotEqual(libraTwo.KepubPath, claraColour.KepubPath);
    }

    [Fact]
    public async Task GetKoboDownloadPathAsync_QualityChange_ChangesKepubPath()
    {
        var atDefault = await BuildArchive(Profile(KoboDevicePreset.LibraTwo));

        var profile = Profile(KoboDevicePreset.LibraTwo);
        profile.ImageSteps.Quality = 90;
        var at90 = await BuildArchive(profile);

        Assert.Equal(90, at90.Render.Quality);
        Assert.NotEqual(atDefault.KepubPath, at90.KepubPath);
    }

    private static KoboDeviceProfile Profile(KoboDevicePreset preset)
    {
        var profile = KoboDeviceProfile.FromPreset(KoboPresets.Get(preset)!, 1, new KoboImageStep());
        profile.KoboDeviceId = "kobo-1";
        return profile;
    }

    private static async Task<KoboBuildRequest> BuildArchive(KoboDeviceProfile profile,
        ReadingDirection seriesDirection = ReadingDirection.LeftToRight)
    {
        var chapterRepository = Substitute.For<IChapterRepository>();
        chapterRepository.GetChapterDtoAsync(1, 1, Arg.Any<CancellationToken>()).Returns(new ChapterDto
        {
            Id = 1,
            Files = [new MangaFileDto { FilePath = "/manga/a.cbz", Format = MangaFormat.Archive }],
        });
        chapterRepository.GetParentIdsForChapter(1, Arg.Any<CancellationToken>()).Returns((10, 20, 30));
        chapterRepository.GetLibraryTypeAsync(1, Arg.Any<CancellationToken>()).Returns(LibraryType.Manga);

        var volumeRepository = Substitute.For<IVolumeRepository>();
        volumeRepository.GetVolumeDtoAsync(10, 1, Arg.Any<CancellationToken>()).Returns(new VolumeDto());

        var profileRepository = Substitute.For<IKoboDeviceProfileRepository>();
        profileRepository.GetDeviceProfile(1, profile.KoboDeviceId, Arg.Any<CancellationToken>()).Returns(profile);

        var unitOfWork = Substitute.For<IUnitOfWork>();
        unitOfWork.ChapterRepository.Returns(chapterRepository);
        unitOfWork.VolumeRepository.Returns(volumeRepository);
        unitOfWork.KoboDeviceProfileRepository.Returns(profileRepository);

        var readingProfileService = Substitute.For<IReadingProfileService>();
        readingProfileService.GetReadingProfileDtoForSeries(1, 30, 20, null, Arg.Any<bool>(), Arg.Any<CancellationToken>())
            .Returns(new UserReadingProfileDto { ReadingDirection = seriesDirection });

        KoboBuildRequest? captured = null;
        var buildService = Substitute.For<IKoboBuildService>();
        buildService.BuildAsync(Arg.Do<KoboBuildRequest>(r => captured = r), Arg.Any<int>(), Arg.Any<CancellationToken>())
            .Returns(Task.CompletedTask);

        var service = new KoboOptimizationService(Substitute.For<ILocalizationService>(),
            Substitute.For<IDirectoryService>(), Substitute.For<IKepubifyConverterService>(), new MockFileSystem(),
            Substitute.For<IEntityNamingService>(), unitOfWork, buildService, readingProfileService,
            Substitute.For<ILogger<KoboOptimizationService>>(), Substitute.For<IKoboMetrics>());

        await service.GetKoboDownloadPathAsync(1, 1, true, profile.KoboDeviceId, CancellationToken.None);

        Assert.NotNull(captured);
        return captured;
    }
}
