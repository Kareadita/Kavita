using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Kavita.API.Services;
using Kavita.Database;
using Kavita.Database.Tests;
using Kavita.Models.Builders;
using Kavita.Models.Entities;
using Kavita.Models.Entities.Enums;
using Kavita.Server.ManualMigrations.v0._9._2;
using Kavita.Services.Builders;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using NSubstitute;
using Xunit.Abstractions;

namespace Kavita.Server.Tests.ManualMigrations;

public class ManualMigrateNormalizePathsTests(ITestOutputHelper testOutputHelper) : AbstractDbTest(testOutputHelper)
{
    private static readonly SeriesPaths Placeholder = new("C:/x", "C:/x", "C:/x/a.cbz");

    private readonly IDirectoryService _directoryService = Substitute.For<IDirectoryService>();

    private static Library LibraryWithOneFile(string name)
    {
        var file = new MangaFileBuilder(name + ".cbz", MangaFormat.Archive).Build();
        return new LibraryBuilder(name)
            .WithFolderPath(new FolderPathBuilder(name).Build())
            .WithSeries(new SeriesBuilder(name)
                .WithFormat(MangaFormat.Archive)
                .WithVolume(new VolumeBuilder("1").WithChapter(new ChapterBuilder("1").WithFile(file).Build()).Build())
                .Build())
            .Build();
    }

    // Raw values go in through SQL, the setters normalize anything the builders write
    private static async Task SetRawPaths(DataContext context, Library library, string root, SeriesPaths paths)
    {
        await context.Database.ExecuteSqlRawAsync("UPDATE FolderPath SET Path = {0} WHERE LibraryId = {1}", root, library.Id);
        var series = library.Series.Single();
        await context.Database.ExecuteSqlRawAsync("UPDATE Series SET FolderPath = {0}, LowestFolderPath = {1} WHERE Id = {2}",
            paths.Folder, paths.Lowest, series.Id);
        var fileId = series.Volumes.Single().Chapters.Single().Files.Single().Id;
        await context.Database.ExecuteSqlRawAsync("UPDATE MangaFile SET FilePath = {0} WHERE Id = {1}", paths.File, fileId);
    }

    private async Task<Seeded> SeedOne(string name, string root, SeriesPaths paths)
    {
        var (unitOfWork, context, _) = await CreateDatabase();
        var library = LibraryWithOneFile(name);
        unitOfWork.LibraryRepository.Add(library);
        await unitOfWork.CommitAsync();
        await SetRawPaths(context, library, root, paths);
        return new Seeded(context, library);
    }

    private Task Migrate(DataContext context) =>
        new ManualMigrateNormalizePaths(_directoryService).RunAsync(context, Substitute.For<ILogger<Program>>());

    private static Task<string> RootOf(DataContext context, Library library) =>
        context.FolderPath.AsNoTracking().Where(f => f.LibraryId == library.Id).Select(f => f.Path).SingleAsync();

    private static async Task<SeriesPaths> PathsOf(DataContext context, Library library)
    {
        var series = await context.Series.AsNoTracking().SingleAsync(s => s.LibraryId == library.Id);
        var file = await context.MangaFile.AsNoTracking()
            .Where(f => f.Chapter.Volume.SeriesId == series.Id)
            .Select(f => f.FilePath)
            .SingleAsync();
        return new SeriesPaths(series.FolderPath!, series.LowestFolderPath!, file);
    }

    [Fact]
    public async Task BackslashRoots_NormalizedOnlyOnWindows()
    {
        var onWindows = OperatingSystem.IsWindows();
        var (context, library) = await SeedOne("Books", @"F:\/Books/Light Novels\",
            new SeriesPaths(@"F:\Books\Light Novels\A", "F:/Books/Light Novels/A", "F:/Books/Light Novels/A/a.epub"));

        await Migrate(context);

        Assert.Equal(onWindows ? "F:/Books/Light Novels/" : @"F:\/Books/Light Novels\", await RootOf(context, library));
        Assert.Equal(onWindows ? "F:/Books/Light Novels/A" : @"F:\Books\Light Novels\A", (await PathsOf(context, library)).Folder);
    }

    [Fact]
    public async Task CollapsesRepeatedSlashes()
    {
        var (context, library) = await SeedOne("Manga", "/manga//",
            new SeriesPaths("/manga//x", "/manga/x", "/manga/x///v01.cbz"));

        await Migrate(context);

        Assert.Equal("/manga/", await RootOf(context, library));
        Assert.Equal(new SeriesPaths("/manga/x", "/manga/x", "/manga/x/v01.cbz"), await PathsOf(context, library));
    }

    [Fact]
    public async Task LeavesLinuxPathsAlone()
    {
        var paths = new SeriesPaths("/manga/x", "/manga/x", "/manga/x/v01.cbz");
        var (context, library) = await SeedOne("Manga", "/manga", paths);

        await Migrate(context);

        Assert.Equal("/manga", await RootOf(context, library));
        Assert.Equal(paths, await PathsOf(context, library));
    }

    [Fact]
    public async Task PathsUnderUncRoot_RepairedOnlyOnWindows()
    {
        var onWindows = OperatingSystem.IsWindows();
        var seeded = new SeriesPaths("/NAS/My_Manga/One Piece", "/NAS/My_Manga/One Piece", "/NAS/My_Manga/One Piece/v01.cbz");
        var (context, library) = await SeedOne("Nas", @"\\NAS\My_Manga", seeded);
        context.MediaError.Add(new MediaErrorBuilder("placeholder.cbz").WithDetails("Could not open").Build());
        await context.SaveChangesAsync();
        await context.Database.ExecuteSqlRawAsync("UPDATE MediaError SET FilePath = '/NAS/My_Manga/bad.cbz', LibraryId = NULL");

        // A LIKE wildcard would match the _ in My_Manga, and a prefix without its slash would match My_Manga2
        var other = LibraryWithOneFile("Other");
        context.Library.Add(other);
        await context.SaveChangesAsync();
        var otherPaths = new SeriesPaths("/NAS/MyXManga/x", "/NAS/My_Manga2/x", "/NAS/MyXManga/x/v01.cbz");
        await SetRawPaths(context, other, "C:/Other", otherPaths);

        await Migrate(context);

        Assert.Equal(onWindows ? "//NAS/My_Manga" : @"\\NAS\My_Manga", await RootOf(context, library));
        Assert.Equal(onWindows ? new SeriesPaths("//NAS/My_Manga/One Piece", "//NAS/My_Manga/One Piece", "//NAS/My_Manga/One Piece/v01.cbz") : seeded,
            await PathsOf(context, library));
        Assert.Equal(onWindows ? "//NAS/My_Manga/bad.cbz" : "/NAS/My_Manga/bad.cbz",
            await context.MediaError.AsNoTracking().Select(e => e.FilePath).SingleAsync());
        Assert.Equal(otherPaths, await PathsOf(context, other));
    }

    [Fact]
    public async Task DropsDuplicateRoots()
    {
        var (unitOfWork, context, _) = await CreateDatabase();
        var library = new LibraryBuilder("Manga")
            .WithFolderPath(new FolderPathBuilder("/manga").Build())
            .WithFolderPath(new FolderPathBuilder("/other").Build())
            .Build();
        unitOfWork.LibraryRepository.Add(library);
        await unitOfWork.CommitAsync();
        await context.Database.ExecuteSqlRawAsync("UPDATE FolderPath SET Path = '/manga//' WHERE Path = '/other'");
        await context.Database.ExecuteSqlRawAsync("UPDATE FolderPath SET Path = '/manga/' WHERE Path = '/manga'");

        await Migrate(context);

        var roots = await context.FolderPath.AsNoTracking().Where(f => f.LibraryId == library.Id).Select(f => f.Path).ToListAsync();
        Assert.Equal(["/manga/"], roots);
    }

    [Fact]
    public async Task StrippedRoot_ShareExists_BecomesUncOnlyOnWindows()
    {
        var (context, library) = await SeedOne("Nas", @"\NAS\Manga", Placeholder);
        _directoryService.Exists("//NAS/Manga").Returns(true);
        _directoryService.Exists(Path.GetFullPath("/NAS/Manga")).Returns(false);

        await Migrate(context);

        Assert.Equal(OperatingSystem.IsWindows() ? "//NAS/Manga" : @"\NAS\Manga", await RootOf(context, library));
    }

    [Fact]
    public async Task StrippedRoot_ShareMissing_IsKept()
    {
        var (context, library) = await SeedOne("Nas", @"\NAS\Manga", Placeholder);
        _directoryService.Exists(Arg.Any<string>()).Returns(false);

        await Migrate(context);

        Assert.Equal(OperatingSystem.IsWindows() ? "/NAS/Manga" : @"\NAS\Manga", await RootOf(context, library));
    }

    [Fact]
    public async Task StrippedRoot_DriveFolderExists_IsKept()
    {
        var (context, library) = await SeedOne("Books", @"\Books\Manga", Placeholder);
        _directoryService.Exists(Arg.Any<string>()).Returns(true);

        await Migrate(context);

        Assert.Equal(OperatingSystem.IsWindows() ? "/Books/Manga" : @"\Books\Manga", await RootOf(context, library));
    }

    private sealed record Seeded(DataContext Context, Library Library);

    private sealed record SeriesPaths(string Folder, string Lowest, string File);
}
