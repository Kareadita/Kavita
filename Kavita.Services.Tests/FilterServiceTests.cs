using System.IO.Abstractions;
using Kavita.API.Database;
using Kavita.API.Services;
using Kavita.API.Store;
using Kavita.Common;
using Kavita.Common.Helpers;
using Kavita.Database.Tests;
using Kavita.Models.Builders;
using Kavita.Models.DTOs.Filtering.v2;
using Kavita.Models.DTOs.Filtering.v3;
using Kavita.Models.Entities;
using Kavita.Models.Entities.Enums;
using Kavita.Models.Entities.Person;
using Kavita.Models.Entities.User;
using Kavita.Services.Builders;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Logging;
using NSubstitute;
using Xunit.Abstractions;

namespace Kavita.Services.Tests;

public class FilterServiceTests(ITestOutputHelper testOutputHelper) : AbstractDbTest(testOutputHelper)
{
    /// <summary>
    /// Visible: "Tom King" writes the Teen series in lib1. Hidden: "Tom Taylor" writes only in lib0, which the reader cannot
    /// see, and colors in lib1. "Tom Adult" writes only the Mature series in lib1, hidden from the teen user.
    /// Chapter level: "Ann Issue" writes only a Teen series chapter, "Zed Mature" only a Mature series chapter, "Hidden Issue"
    /// only a lib0 chapter
    /// </summary>
    private async Task<OptionTestData> Setup()
    {
        var (unitOfWork, context, _) = await CreateDatabase();

        var king = new PersonBuilder("Tom King").Build();
        var taylor = new PersonBuilder("Tom Taylor").Build();
        var adult = new PersonBuilder("Tom Adult").Build();
        var annIssue = new PersonBuilder("Ann Issue").Build();
        var zedMature = new PersonBuilder("Zed Mature").Build();
        var hiddenIssue = new PersonBuilder("Hidden Issue").Build();
        context.Person.AddRange(king, taylor, adult, annIssue, zedMature, hiddenIssue);
        await context.SaveChangesAsync();

        var horror = new GenreBuilder("Horror").Build();
        var hiddenGenre = new GenreBuilder("Hidden Genre").Build();
        var issueGenre = new GenreBuilder("Issue Genre").Build();
        var hiddenIssueGenre = new GenreBuilder("Hidden Issue Genre").Build();

        var teenChapter = new ChapterBuilder("1").WithPerson(annIssue, PersonRole.Writer).WithGenres([issueGenre]).Build();

        var lib0 = new LibraryBuilder("lib0")
            .WithSeries(new SeriesBuilder("Hidden Series")
                .WithMetadata(new SeriesMetadataBuilder().WithPerson(taylor, PersonRole.Writer).WithGenres([hiddenGenre]).WithLanguage("ko").Build())
                .WithVolume(new VolumeBuilder("1")
                    .WithChapter(new ChapterBuilder("1").WithPerson(hiddenIssue, PersonRole.Writer).WithGenres([hiddenIssueGenre]).Build())
                    .Build())
                .Build())
            .Build();
        var lib1 = new LibraryBuilder("lib1")
            .WithSeries(new SeriesBuilder("Teen Series")
                .WithMetadata(new SeriesMetadataBuilder()
                    .WithPerson(king, PersonRole.Writer).WithPerson(taylor, PersonRole.Colorist)
                    .WithGenres([horror]).WithAgeRating(AgeRating.Teen).WithLanguage("ja").Build())
                .WithVolume(new VolumeBuilder("1").WithChapter(teenChapter).Build())
                .Build())
            .WithSeries(new SeriesBuilder("Mature Series")
                .WithMetadata(new SeriesMetadataBuilder().WithPerson(adult, PersonRole.Writer).WithAgeRating(AgeRating.Mature17Plus).Build())
                .WithVolume(new VolumeBuilder("1")
                    .WithChapter(new ChapterBuilder("1").WithPerson(zedMature, PersonRole.Writer).Build())
                    .Build())
                .Build())
            .Build();
        context.Library.AddRange(lib0, lib1);
        await context.SaveChangesAsync();

        var reader = new AppUserBuilder("reader", "reader@localhost").WithLibrary(lib1).Build();
        reader.UserPreferences.Locale = "de";
        var teen = new AppUserBuilder("teen", "teen@localhost").WithLibrary(lib1).Build();
        teen.AgeRestriction = AgeRating.Teen;
        context.AppUser.AddRange(reader, teen);
        await context.SaveChangesAsync();

        context.ReadingList.AddRange(
            new ReadingListBuilder("Reader List").WithAppUserId(reader.Id).WithRating(AgeRating.Teen).Build(),
            new ReadingListBuilder("Mature Promoted").WithAppUserId(reader.Id).WithPromoted(true).WithRating(AgeRating.Mature17Plus).Build(),
            new ReadingListBuilder("Promoted List").WithAppUserId(teen.Id).WithPromoted(true).WithRating(AgeRating.Teen).Build(),
            new ReadingListBuilder("Teen Private").WithAppUserId(teen.Id).WithRating(AgeRating.Teen).Build());
        context.AppUserAnnotation.AddRange(lib1.Series.Concat(lib0.Series).Select(series => new AppUserAnnotation
        {
            XPath = "/p[1]",
            AppUserId = reader.Id,
            LibraryId = series.LibraryId,
            SeriesId = series.Id,
            VolumeId = series.Volumes[0].Id,
            ChapterId = series.Volumes[0].Chapters[0].Id,
        }));
        await context.SaveChangesAsync();

        var service = new FilterService(unitOfWork, Substitute.For<ILocalizationService>(), new MemoryCache(new MemoryCacheOptions()));

        return new OptionTestData(service, unitOfWork, reader.Id, teen.Id, king.Id, taylor.Id, adult.Id, hiddenGenre.Id);
    }

    private static FilterService CreateCatalogueService(string locale = "en")
    {
        var unitOfWork = Substitute.For<IUnitOfWork>();
        unitOfWork.UserRepository.GetLocale(Arg.Any<int>(), Arg.Any<CancellationToken>()).Returns(locale);

        var cache = new MemoryCache(new MemoryCacheOptions());
        var directoryService = new DirectoryService(Substitute.For<ILogger<DirectoryService>>(), new FileSystem());
        var localization = new LocalizationService(directoryService, new MockHostingEnvironment(), cache, unitOfWork,
            Substitute.For<IUserContext>(), Substitute.For<ILogger<LocalizationService>>());

        return new FilterService(unitOfWork, localization, cache);
    }

    private static async Task<List<string>> Labels(OptionTestData data, int userId, string field, string? query = null, params int[] ids)
    {
        var request = new FilterOptionsRequestDto { Field = field, Query = query, Ids = ids.Length == 0 ? null : [.. ids.Select(id => id.ToString())] };

        return (await data.Service.GetOptions(userId, request)).Select(o => o.Label).ToList();
    }

    [Fact]
    public async Task Options_PersonOnlyInHiddenLibrary_NotReturned()
    {
        var data = await Setup();

        Assert.Equal(["Tom Adult", "Tom King"], await Labels(data, data.ReaderId, "series.writers", "tom"));
        Assert.Empty(await Labels(data, data.ReaderId, "series.writers", ids: data.TaylorId));
        Assert.Equal(["Tom Taylor"], await Labels(data, data.ReaderId, "series.colorist", "tom"));
    }

    [Fact]
    public async Task Options_ResolveIds_ReturnsLabelsOnlyForVisible()
    {
        var data = await Setup();

        Assert.Equal(["Tom King"], await Labels(data, data.ReaderId, "series.writers", ids: [data.KingId, data.TaylorId, 99999]));
        Assert.Empty(await Labels(data, data.ReaderId, "series.genres", ids: data.HiddenGenreId));

        var pageOfOne = new FilterOptionsRequestDto { Field = "series.writers", Ids = [data.KingId.ToString(), data.AdultId.ToString()], PageSize = 1 };
        Assert.Equal(2, (await data.Service.GetOptions(data.ReaderId, pageOfOne)).Count);
    }

    [Fact]
    public async Task Options_AgeRestrictedSeries_PersonNotReturned()
    {
        var data = await Setup();

        Assert.Equal(["Tom King"], await Labels(data, data.TeenId, "series.writers", "tom"));
        Assert.Empty(await Labels(data, data.TeenId, "series.writers", ids: data.AdultId));
    }

    [Fact]
    public async Task Options_Languages_LabelledInUsersLocale()
    {
        var data = await Setup();

        var options = await data.Service.GetOptions(data.ReaderId, new FilterOptionsRequestDto { Field = "series.languages" });

        Assert.Equal(new FilterOptionDto("ja", "Japanisch"), Assert.Single(options));
    }

    [Theory]
    [InlineData("series.ageRating")]
    [InlineData("series.banana")]
    [InlineData("chapter.pages")]
    [InlineData("chapter.banana")]
    public async Task Options_FieldWithoutSearchSource_IsRejected(string field)
    {
        var data = await Setup();

        var ex = await Assert.ThrowsAsync<KavitaException>(() => Labels(data, data.ReaderId, field));
        Assert.Equal("smart-filter-invalid", ex.Message);
    }

    [Fact]
    public async Task Options_ChapterWriters_ListsIssueCreditsOnly()
    {
        var data = await Setup();

        Assert.Equal(["Ann Issue", "Zed Mature"], await Labels(data, data.ReaderId, "chapter.writers"));
        Assert.Equal(["Ann Issue"], await Labels(data, data.TeenId, "chapter.writers"));
        Assert.DoesNotContain("Ann Issue", await Labels(data, data.ReaderId, "series.writers"));
    }

    [Fact]
    public async Task Options_ChapterGenres_HiddenLibraryNotOffered()
    {
        var data = await Setup();

        Assert.Equal(["Issue Genre"], await Labels(data, data.ReaderId, "chapter.genres"));
        Assert.Equal(["Horror"], await Labels(data, data.ReaderId, "series.genres"));
    }

    [Fact]
    public async Task Options_ReadingLists_OwnOrPromotedWithinAgeRating()
    {
        var data = await Setup();

        Assert.Equal(["Mature Promoted", "Promoted List", "Reader List"], await Labels(data, data.ReaderId, "chapter.readingLists"));
        Assert.Equal(["Promoted List", "Teen Private"], await Labels(data, data.TeenId, "chapter.readingLists"));
    }

    [Fact]
    public async Task Options_Series_HiddenLibraryAndAgeRatingLeftOut()
    {
        var data = await Setup();

        Assert.Equal(["Mature Series", "Teen Series"], await Labels(data, data.ReaderId, "series.series", "series"));
        Assert.Equal(["Teen Series"], await Labels(data, data.TeenId, "series.series"));
    }

    [Theory]
    [InlineData("en")]
    [InlineData("de")]
    [InlineData("pt_BR")]
    [InlineData("zh_Hans")]
    public async Task Catalogue_EveryLabel_IsTranslatedOrEnglish(string locale)
    {
        var catalogue = await CreateCatalogueService(locale).GetCatalogue(1, isAdmin: true);
        var fields = catalogue.Entities.SelectMany(e => e.Fields).ToList();

        var labels = catalogue.Categories.Select(c => c.Label)
            .Concat(fields.SelectMany(f => f.Comparisons).Select(c => c.Label))
            .Concat(catalogue.Entities.Select(e => e.Label))
            .Concat(fields.Select(f => f.Label))
            .Concat(fields.Where(f => f.Hint != null).Select(f => f.Hint!))
            .Concat(fields.SelectMany(f => f.Options.Values).Select(o => o.Label))
            .Concat(catalogue.Entities.SelectMany(e => e.Sorts).Select(s => s.Label));

        Assert.DoesNotContain(labels, label => label.StartsWith("filter-"));
    }

    [Fact]
    public async Task Catalogue_ListFields_OfferEachChoiceOnce()
    {
        var fields = (await CreateCatalogueService().GetCatalogue(1, isAdmin: true)).Entities.SelectMany(e => e.Fields).ToList();

        // Two comparisons with one label would be the same choice listed twice
        Assert.All(fields, field =>
        {
            Assert.NotEmpty(field.Comparisons);
            Assert.Distinct(field.Comparisons.Select(c => c.Label));
        });

        var listFields = fields.Where(f => f.ValueType is FilterValueType.IdList or FilterValueType.EnumList or FilterValueType.TextList);
        Assert.All(listFields, field =>
        {
            Assert.Contains(field.Comparisons, c => c.Value == FilterComparison.Contains);
            Assert.DoesNotContain(field.Comparisons, c => c.Value is FilterComparison.Equal or FilterComparison.NotEqual);
        });
    }

    [Fact]
    public async Task Catalogue_BooleanFields_HaveAPhraseForTrueAndFalse()
    {
        var catalogue = await CreateCatalogueService().GetCatalogue(1, isAdmin: true);
        var fields = catalogue.Entities.SelectMany(e => e.Fields).Where(f => f.ValueType == FilterValueType.Boolean).ToList();

        Assert.NotEmpty(fields);
        Assert.All(fields, field =>
        {
            Assert.Equal(FilterOptionSource.Inline, field.Options.Source);
            Assert.Equal(["true", "false"], field.Options.Values.Select(o => o.Value));
            Assert.Distinct(field.Options.Values.Select(o => o.Label));
        });
    }

    [Theory]
    [InlineData(FilterEntityType.Series, 2, 1)]
    [InlineData(FilterEntityType.Chapter, 2, 1)]
    [InlineData(FilterEntityType.ReadingList, 3, 2)]
    [InlineData(FilterEntityType.Person, 5, 3)]
    [InlineData(FilterEntityType.Annotation, 2, 0)]
    public async Task Count_EqualsThePageTotal(FilterEntityType entity, int reader, int teen)
    {
        var data = await Setup();
        var all = new FilterV3RequestDto { Filter = new FilterV3Dto { Entity = entity } };
        var limited = new FilterV3RequestDto { Filter = new FilterV3Dto { Entity = entity, Limit = 1 } };

        Assert.Equal(reader, await PageTotal(data, data.ReaderId, all));
        Assert.Equal(reader, await data.Service.GetCount(data.ReaderId, all));
        Assert.Equal(teen, await PageTotal(data, data.TeenId, all));
        Assert.Equal(teen, await data.Service.GetCount(data.TeenId, all));
        Assert.Equal(1, await PageTotal(data, data.ReaderId, limited));
        Assert.Equal(1, await data.Service.GetCount(data.ReaderId, limited));
    }

    [Theory]
    [InlineData(FilterEntityType.Series, 2, 1)]
    [InlineData(FilterEntityType.ReadingList, 3, 2)]
    [InlineData(FilterEntityType.Person, 5, 3)]
    [InlineData(FilterEntityType.Chapter, 2, 1)]
    [InlineData(FilterEntityType.Annotation, 2, 0)]
    public async Task JumpKeys_SizesAddUpToTheCount(FilterEntityType entity, int reader, int teen)
    {
        var data = await Setup();
        var all = new FilterV3RequestDto { Filter = new FilterV3Dto { Entity = entity } };
        var limited = new FilterV3RequestDto { Filter = new FilterV3Dto { Entity = entity, Limit = 1 } };

        Assert.Equal(reader, (await data.Service.GetJumpKeys(data.ReaderId, all)).Sum(k => k.Size));
        Assert.Equal(teen, (await data.Service.GetJumpKeys(data.TeenId, all)).Sum(k => k.Size));
        Assert.Equal(1, (await data.Service.GetJumpKeys(data.ReaderId, limited)).Sum(k => k.Size));
    }

    [Fact]
    public async Task JumpKeys_LeaveOutHiddenSeries()
    {
        var data = await Setup();
        var request = new FilterV3RequestDto();

        Assert.Equal(["M", "T"], (await data.Service.GetJumpKeys(data.ReaderId, request)).Select(k => k.Key));
        Assert.Equal(["T"], (await data.Service.GetJumpKeys(data.TeenId, request)).Select(k => k.Key));
    }

    private static async Task<int> PageTotal(OptionTestData data, int userId, FilterV3RequestDto request)
    {
        var page = new UserParams();
        return request.Filter.Entity switch
        {
            FilterEntityType.Series => (await data.UnitOfWork.SeriesRepository.GetSeriesDtoForFilterAsync(userId, page, request)).TotalCount,
            FilterEntityType.Chapter => (await data.UnitOfWork.ChapterRepository.GetChapterDtoForFilterAsync(userId, page, request)).TotalCount,
            FilterEntityType.ReadingList => (await data.UnitOfWork.ReadingListRepository.GetBrowseReadingListDtos(userId, request, page)).TotalCount,
            FilterEntityType.Person => (await data.UnitOfWork.PersonRepository.GetBrowsePersonDtos(userId, request, page)).TotalCount,
            FilterEntityType.Annotation => (await data.UnitOfWork.AnnotationRepository.GetAnnotationDtos(userId, request, page)).TotalCount,
            _ => throw new ArgumentOutOfRangeException(nameof(request), request.Filter.Entity, null),
        };
    }

    [Fact]
    public async Task Catalogue_FieldsGroupedByCategoryThenLabel()
    {
        var catalogue = await CreateCatalogueService().GetCatalogue(1, isAdmin: true);

        foreach (var entity in catalogue.Entities)
        {
            var expected = entity.Fields
                .OrderBy(f => f.Category)
                .ThenBy(f => f.Label, StringComparer.InvariantCultureIgnoreCase)
                .Select(f => f.Key);
            Assert.Equal(expected, entity.Fields.Select(f => f.Key));
        }

        var used = catalogue.Entities.SelectMany(e => e.Fields).Select(f => f.Category).Distinct().Order();
        Assert.Equal(used, catalogue.Categories.Select(c => c.Value));
    }

    private sealed record OptionTestData(FilterService Service, IUnitOfWork UnitOfWork, int ReaderId, int TeenId, int KingId, int TaylorId, int AdultId, int HiddenGenreId);
}
