using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Kavita.API.Database;
using Kavita.API.Repositories;
using Kavita.Common;
using Kavita.Common.Helpers;
using Kavita.Database.Extensions;
using Kavita.Database.Extensions.Filters.v3;
using Kavita.Models.Builders;
using Kavita.Models.Constants;
using Kavita.Models.DTOs;
using Kavita.Models.DTOs.Filtering.v2;
using Kavita.Models.DTOs.Filtering.v3;
using Kavita.Models.DTOs.JumpBar;
using Kavita.Models.Entities;
using Kavita.Models.Entities.Enums;
using Kavita.Models.Entities.Progress;
using Kavita.Models.Entities.User;
using Kavita.Services.Builders;
using Microsoft.EntityFrameworkCore;
using Xunit;
using Xunit.Abstractions;

namespace Kavita.Database.Tests.Repositories;

public class ChapterRepositoryFilterTests(ITestOutputHelper outputHelper) : AbstractDbTest(outputHelper)
{
    private async Task<ChapterTestData> Setup()
    {
        var (unitOfWork, context, _) = await CreateDatabase();

        var horror = new GenreBuilder("Horror").Build();
        var romance = new GenreBuilder("Romance").Build();
        var tom = new PersonBuilder("Tom King").Build();
        var ann = new PersonBuilder("Ann Nocenti").Build();

        var libA = new LibraryBuilder("A")
            .WithSeries(Series("Teen Horror", AgeRating.Teen, horror,
                new ChapterBuilder("1").WithSortOrder(1).WithPerson(tom, PersonRole.Writer)
                    .WithReleaseDate(new DateTime(2020, 1, 1)).Build(),
                new ChapterBuilder("2").WithSortOrder(2).WithPerson(ann, PersonRole.Writer)
                    .WithReleaseDate(new DateTime(2022, 1, 1)).Build(),
                new ChapterBuilder("3").WithSortOrder(3).WithPerson(tom, PersonRole.Writer)
                    .WithReleaseDate(new DateTime(2021, 1, 1)).WithAgeRating(AgeRating.Unknown).Build()))
            .WithSeries(Series("Mature Romance", AgeRating.Mature17Plus, romance,
                new ChapterBuilder("1").WithPerson(tom, PersonRole.Writer).WithPerson(ann, PersonRole.Colorist).Build()))
            .WithSeries(Series("Unrated Horror", AgeRating.Unknown, horror,
                new ChapterBuilder("1").WithPerson(tom, PersonRole.Writer).Build()))
            .Build();

        var libB = new LibraryBuilder("B")
            .WithSeries(Series("Hidden Horror", AgeRating.Everyone, horror,
                new ChapterBuilder("1").WithPerson(tom, PersonRole.Writer).Build()))
            .Build();

        context.Library.AddRange(libA, libB);
        await context.SaveChangesAsync();

        var reader = new AppUserBuilder("reader", "reader@example.com").WithLibrary(libA).Build();
        var teen = new AppUserBuilder("teen", "teen@example.com").WithLibrary(libA).Build();
        teen.AgeRestriction = AgeRating.Teen;
        teen.AgeRestrictionIncludeUnknowns = false;
        var admin = new AppUserBuilder("admin", "admin@example.com").WithLibrary(libA).WithLibrary(libB)
            .WithRole(PolicyConstants.AdminRole).Build();
        context.AppUser.AddRange(reader, teen, admin);
        await context.SaveChangesAsync();

        var teenHorror = libA.Series.First(s => s.Name == "Teen Horror");
        var chapter2 = teenHorror.Volumes[0].Chapters.First(c => c.Range == "2");
        var teensList = new ReadingListBuilder("Teen's private").WithAppUserId(teen.Id)
            .WithItem(new ReadingListItemBuilder(0, teenHorror.Id, chapter2.VolumeId, chapter2.Id).Build())
            .Build();
        var chapter1 = teenHorror.Volumes[0].Chapters.First(c => c.Range == "1");
        var chapter3 = teenHorror.Volumes[0].Chapters.First(c => c.Range == "3");
        var matureRomance = libA.Series.First(s => s.Name == "Mature Romance");
        var romance1 = matureRomance.Volumes[0].Chapters[0];
        var readersList = new ReadingListBuilder("Reader's event").WithAppUserId(reader.Id)
            .WithItem(new ReadingListItemBuilder(0, teenHorror.Id, chapter3.VolumeId, chapter3.Id).Build())
            .WithItem(new ReadingListItemBuilder(1, matureRomance.Id, romance1.VolumeId, romance1.Id).Build())
            .WithItem(new ReadingListItemBuilder(2, teenHorror.Id, chapter1.VolumeId, chapter1.Id).Build())
            .Build();
        context.ReadingList.AddRange(teensList, readersList);
        await context.SaveChangesAsync();

        var seriesNames = libA.Series.Concat(libB.Series).ToDictionary(s => s.Id, s => s.Name);

        return new ChapterTestData(unitOfWork, seriesNames, reader.Id, teen.Id, admin.Id, horror.Id, tom.Id, ann.Id,
            teensList.Id, readersList.Id);
    }

    private static Series Series(string name, AgeRating rating, Genre genre, params Chapter[] chapters)
    {
        return new SeriesBuilder(name)
            .WithMetadata(new SeriesMetadataBuilder().WithGenres([genre]).WithAgeRating(rating).Build())
            .WithVolume(new VolumeBuilder("1").WithChapters(chapters).Build())
            .Build();
    }

    private static async Task<List<string>> RunFilter(ChapterTestData data, int userId, FilterV3RequestDto request)
    {
        var result = await data.UnitOfWork.ChapterRepository.GetChapterDtoForFilterAsync(userId, new UserParams(), request);

        return result.Select(c => $"{data.SeriesNames[c.SeriesId]} {c.Range}").ToList();
    }

    private static FilterV3RequestDto Request(FilterCombination op, params FilterNodeDto[] children)
    {
        return new FilterV3RequestDto
        {
            Filter = new FilterV3Dto { Entity = FilterEntityType.Chapter, Root = new FilterGroupDto { Op = op, Children = [.. children] } },
        };
    }

    private static FilterRuleDto Rule(ChapterFilterField field, FilterComparison comparison, object value)
    {
        return ChapterFieldKeys.Rule(field, comparison, value.ToString()!);
    }

    private static FilterRuleDto Rule(SeriesFilterField field, FilterComparison comparison, object value)
    {
        return SeriesFieldKeys.Rule(field, comparison, value.ToString()!);
    }

    [Fact]
    public async Task V3_Chapter_SeriesRuleAndChapterRule_ReturnsMatchingIssues()
    {
        var data = await Setup();

        var names = await RunFilter(data, data.ReaderId, Request(FilterCombination.And,
            Rule(ChapterFilterField.Writers, FilterComparison.Contains, data.TomId),
            Rule(SeriesFilterField.Genres, FilterComparison.Contains, data.HorrorId)));

        Assert.Equal(["Teen Horror 1", "Teen Horror 3", "Unrated Horror 1"], names);
    }

    [Fact]
    public async Task V3_Chapter_DashboardContext_LeavesOutHiddenLibraries()
    {
        var data = await Setup();
        var context = data.UnitOfWork.DataContext;
        (await context.Library.SingleAsync(l => l.Name == "A")).IncludeInDashboard = false;
        await context.SaveChangesAsync();
        var request = Request(FilterCombination.And);

        var dashboard = await data.UnitOfWork.ChapterRepository.GetChapterDtoForFilterAsync(data.AdminId, new UserParams(), request, QueryContext.Dashboard);

        Assert.Equal("Hidden Horror", Assert.Single(dashboard).SeriesName);
        Assert.Equal(1, await data.UnitOfWork.ChapterRepository.GetFilterCountAsync(data.AdminId, request, QueryContext.Dashboard));
        Assert.Equal(6, (await RunFilter(data, data.AdminId, request)).Count);
    }

    [Theory]
    [InlineData(ChapterSortField.Number, true, "H 1, M 1, T 3, U 1")]
    [InlineData(ChapterSortField.Number, false, "U 1, T 3, M 1, H 1")]
    [InlineData(ChapterSortField.ReleaseDate, true, "? 3, 2020-01 1, 2021-01 1, 2022-01 1")]
    [InlineData(ChapterSortField.ReleaseDate, false, "2022-01 1, 2021-01 1, 2020-01 1, ? 3")]
    public async Task JumpKeys_FollowTheSort(ChapterSortField field, bool isAscending, string expected)
    {
        var data = await Setup();
        var request = Request(FilterCombination.And);
        request.Filter.Sort = ChapterFieldKeys.Sort(field, isAscending);

        var keys = await data.UnitOfWork.ChapterRepository.GetFilterJumpKeysAsync(data.AdminId, request);
        var rows = await data.UnitOfWork.ChapterRepository.GetChapterDtoForFilterAsync(data.AdminId, new UserParams(), request);

        Assert.Equal(expected, string.Join(", ", keys.Select(k => $"{k.Title} {k.Size}")));
        Assert.All(keys, key => Assert.Equal(rows.FindIndex(r => KeyOf(r) == key.Key), key.StartIndex));

        string KeyOf(StandaloneChapterDto row) => field == ChapterSortField.Number
            ? row.SeriesName[..1]
            : row.ReleaseDate == DateTime.MinValue ? "?" : row.ReleaseDate.ToString("yyyy-MM");
    }

    /// <summary>
    /// Each key is written as "title size name", with the name of the issue the list has at the key's position
    /// </summary>
    [Theory]
    [InlineData(ChapterSortField.DateAdded, "2024-01 2 A, 2024-02 1 C, 2025-01 1 D", "2025-01 1 D, 2024-02 1 C, 2024-01 2 B")]
    [InlineData(ChapterSortField.ReadLast, "? 2 A, 2024-03 1 C, 2024-05 1 D", "2024-05 1 D, 2024-03 1 C, ? 2 A")]
    [InlineData(ChapterSortField.UserRating, "? 2 A, 3.5 1 C, 5 1 D", "5 1 D, 3.5 1 C, ? 2 A")]
    [InlineData(ChapterSortField.Pages, "0 1 A, 20 2 B, 500 1 D", "500 1 D, 20 2 C, 0 1 A")]
    [InlineData(ChapterSortField.LastModified, "2024-01 2 A, 2024-02 1 C, 2025-01 1 D", "2025-01 1 D, 2024-02 1 C, 2024-01 2 B")]
    [InlineData(ChapterSortField.TimeToRead, "0 2 A, 2 1 C, 20 1 D", "20 1 D, 2 1 C, 0 2 B")]
    [InlineData(ChapterSortField.WordCount, "? 2 A, 5000 1 C, 100000 1 D", "100000 1 D, 5000 1 C, ? 2 A")]
    [InlineData(ChapterSortField.AverageRating, "? 2 A, 70 1 C, 90 1 D", "90 1 D, 70 1 C, ? 2 A")]
    [InlineData(ChapterSortField.CommunityRating, "3.5 1 C, 5 1 D, ? 2 A", "5 1 D, 3.5 1 C, ? 2 A")]
    [InlineData(ChapterSortField.Random, "", "")]
    [InlineData(ChapterSortField.ReadingListOrder, "", "")]
    public async Task JumpKeys_StartWhereTheListHasThem(ChapterSortField field, string ascending, string descending)
    {
        var (unitOfWork, context, _) = await CreateDatabase();
        var library = new LibraryBuilder("L")
            .WithSeries(new SeriesBuilder("S").WithVolume(new VolumeBuilder("1").WithChapters([
                new ChapterBuilder("1").WithSortOrder(1).WithTitle("A").WithPages(5).Build(),
                new ChapterBuilder("2").WithSortOrder(2).WithTitle("B").WithPages(20).Build(),
                new ChapterBuilder("3").WithSortOrder(3).WithTitle("C").WithPages(29).Build(),
                new ChapterBuilder("4").WithSortOrder(4).WithTitle("D").WithPages(900).Build(),
            ]).Build()).Build())
            .Build();
        context.Library.Add(library);
        var user = new AppUserBuilder("reader", "reader@example.com").WithLibrary(library).Build();
        context.AppUser.Add(user);
        await context.SaveChangesAsync();

        var series = library.Series.Single();
        var volume = series.Volumes[0];
        var (c, d) = (volume.Chapters[2], volume.Chapters[3]);
        context.AppUserProgresses.AddRange(Progress(c), Progress(d));
        context.AppUserChapterRating.AddRange(Rating(c, 3.5f), Rating(d, 5));
        var list = new ReadingListBuilder("List").WithAppUserId(user.Id)
            .WithItem(new ReadingListItemBuilder(0, series.Id, volume.Id, d.Id).Build()).Build();
        context.ReadingList.Add(list);
        (c.WordCount, d.WordCount) = (6000, 120_000);
        (c.AverageExternalRating, d.AverageExternalRating) = (75, 100);
        await context.SaveChangesAsync();

        // Saving stamps both dates with today
        DateTime[] dates = [new(2024, 1, 3), new(2024, 1, 20), new(2024, 2, 1), new(2025, 1, 1)];
        float[] hours = [0.2f, 0.4f, 2, 30];
        for (var i = 0; i < 4; i++)
        {
            var (id, date, hour) = (volume.Chapters[i].Id, dates[i], hours[i]);
            await context.Chapter.Where(x => x.Id == id).ExecuteUpdateAsync(s => s
                .SetProperty(x => x.Created, date)
                .SetProperty(x => x.LastModified, date)
                .SetProperty(x => x.AvgHoursToRead, hour));
        }
        await context.AppUserProgresses.Where(p => p.ChapterId == c.Id).ExecuteUpdateAsync(s => s.SetProperty(p => p.LastModified, new DateTime(2024, 3, 1)));
        await context.AppUserProgresses.Where(p => p.ChapterId == d.Id).ExecuteUpdateAsync(s => s.SetProperty(p => p.LastModified, new DateTime(2024, 5, 1)));

        Assert.Equal(ascending, await Keys(true));
        Assert.Equal(descending, await Keys(false));

        async Task<string> Keys(bool isAscending)
        {
            var request = field == ChapterSortField.ReadingListOrder
                ? Request(FilterCombination.And, Rule(ChapterFilterField.ReadingLists, FilterComparison.Contains, list.Id))
                : Request(FilterCombination.And);
            request.Filter.Sort = ChapterFieldKeys.Sort(field, isAscending);
            var keys = await unitOfWork.ChapterRepository.GetFilterJumpKeysAsync(user.Id, request);
            var rows = await unitOfWork.ChapterRepository.GetChapterDtoForFilterAsync(user.Id, new UserParams(), request);

            return string.Join(", ", keys.Select(k => $"{k.Title} {k.Size} {rows[k.StartIndex].Title}"));
        }

        AppUserProgress Progress(Chapter chapter) => new()
        {
            AppUserId = user.Id, ChapterId = chapter.Id, VolumeId = volume.Id, SeriesId = series.Id, LibraryId = library.Id, PagesRead = 1,
        };

        AppUserChapterRating Rating(Chapter chapter, float rating) => new()
        {
            AppUserId = user.Id, ChapterId = chapter.Id, SeriesId = series.Id, Rating = rating, HasBeenRated = true,
        };
    }

    [Fact]
    public async Task JumpKeys_ManyYearsStayYears()
    {
        var (unitOfWork, context, _) = await CreateDatabase();
        var library = new LibraryBuilder("L")
            .WithSeries(new SeriesBuilder("S").WithVolume(new VolumeBuilder("1")
                .WithChapters([.. Enumerable.Range(1, 8).Select(i => new ChapterBuilder($"{i}").WithReleaseDate(new DateTime(2010 + i, 1, 1)).Build())]).Build()).Build())
            .Build();
        context.Library.Add(library);
        var user = new AppUserBuilder("reader", "reader@example.com").WithLibrary(library).Build();
        context.AppUser.Add(user);
        await context.SaveChangesAsync();
        var request = Request(FilterCombination.And);
        request.Filter.Sort = ChapterFieldKeys.Sort(ChapterSortField.ReleaseDate);

        var keys = await unitOfWork.ChapterRepository.GetFilterJumpKeysAsync(user.Id, request);

        Assert.Equal(Enumerable.Range(2011, 8).Select(y => $"{y}"), keys.Select(k => k.Title));
        Assert.All(keys, k => Assert.Equal(JumpKeyKind.Year, k.Kind));
    }

    [Fact]
    public async Task JumpKeys_KnowEverySort()
    {
        var data = await Setup();

        foreach (var field in Enum.GetValues<ChapterSortField>())
        {
            await data.UnitOfWork.DataContext.Chapter.ToJumpKeysAsync(data.ReaderId, field, true, 0);
        }
    }

    [Fact]
    public async Task VolumeGroups_CoverOnlyNeighboursOfARealVolume()
    {
        var (unitOfWork, context, _) = await CreateDatabase();
        var library = new LibraryBuilder("A")
            .WithSeries(new SeriesBuilder("A")
                .WithVolume(new VolumeBuilder("1").WithChapters([Dated("1", 2020), Dated("2", 2022), Dated("3", 2022)]).Build())
                .WithVolume(new VolumeBuilder(ParserConstants.LooseLeafVolume).WithChapters([Dated("4", 2021), Dated("5", 2021)]).Build())
                .Build())
            .WithSeries(new SeriesBuilder("B")
                .WithVolume(new VolumeBuilder("1").WithChapters([Dated("1", 2020), Dated("2", 2020)]).Build())
                .Build())
            .Build();
        context.Library.Add(library);
        var user = new AppUserBuilder("reader", "reader@example.com").WithLibrary(library).Build();
        context.AppUser.Add(user);
        await context.SaveChangesAsync();

        // Loose chapters sort before volume 1: A 4, A 5, A 1, A 2, A 3, B 1, B 2
        Assert.Equal([new VolumeGroupDto(2, 3), new VolumeGroupDto(5, 2)], await Groups(ChapterSortField.Number));
        // A 1, B 1, B 2, A 4, A 5, A 2, A 3
        Assert.Equal([new VolumeGroupDto(1, 2), new VolumeGroupDto(5, 2)], await Groups(ChapterSortField.ReleaseDate));
        Assert.Equal([new VolumeGroupDto(2, 2)], await Groups(ChapterSortField.Number, limit: 4));

        async Task<List<VolumeGroupDto>> Groups(ChapterSortField field, int limit = 0)
        {
            var request = Request(FilterCombination.And);
            request.Filter.Sort = ChapterFieldKeys.Sort(field, true);
            request.Filter.Limit = limit;
            return await unitOfWork.ChapterRepository.GetFilterVolumeGroupsAsync(user.Id, request);
        }

        static Chapter Dated(string number, int year) => new ChapterBuilder(number).WithSortOrder(float.Parse(number))
            .WithReleaseDate(new DateTime(year, 1, 1)).Build();
    }

    [Fact]
    public async Task V3_Series_ReadingListsRule_MatchesSeriesWithAnItem()
    {
        var data = await Setup();

        async Task<List<string>> SeriesIn(int listId)
        {
            var request = new FilterV3RequestDto
            {
                Filter = new FilterV3Dto
                {
                    Root = new FilterGroupDto
                    {
                        Op = FilterCombination.And,
                        Children = [SeriesFieldKeys.Rule(SeriesFilterField.ReadingLists, FilterComparison.Contains, listId.ToString())],
                    },
                },
            };
            var result = await data.UnitOfWork.SeriesRepository.GetSeriesDtoForFilterAsync(data.ReaderId, new UserParams(), request);
            return result.Select(s => s.Name).Order().ToList();
        }

        Assert.Equal(["Mature Romance", "Teen Horror"], await SeriesIn(data.ReadersListId));
        Assert.Empty(await SeriesIn(data.TeensListId));
    }

    [Theory]
    [InlineData(FilterComparison.LessThan, 100, new[] { "Mature Romance 1", "Teen Horror 2", "Teen Horror 3", "Unrated Horror 1" })]
    [InlineData(FilterComparison.NotEqual, 100, new[] { "Mature Romance 1", "Teen Horror 2", "Teen Horror 3", "Unrated Horror 1" })]
    [InlineData(FilterComparison.Equal, 0, new[] { "Mature Romance 1", "Teen Horror 3", "Unrated Horror 1" })]
    [InlineData(FilterComparison.LessThanEqual, 0, new[] { "Mature Romance 1", "Teen Horror 3", "Unrated Horror 1" })]
    [InlineData(FilterComparison.GreaterThan, 0, new[] { "Teen Horror 1", "Teen Horror 2" })]
    [InlineData(FilterComparison.GreaterThanEqual, 100, new[] { "Teen Horror 1" })]
    public async Task V3_Chapter_ReadProgress_NeverOpenedCountsAsZero(FilterComparison comparison, int percent, string[] expected)
    {
        var data = await Setup();
        var issues = await data.UnitOfWork.DataContext.Chapter
            .Where(c => c.Volume.Series.Name == "Teen Horror")
            .Include(c => c.Volume)
            .ThenInclude(v => v.Series)
            .ToListAsync();
        foreach (var issue in issues)
        {
            issue.Pages = 10;
        }

        foreach (var (range, pagesRead) in new[] { ("1", 10), ("2", 3) })
        {
            var issue = issues.First(c => c.Range == range);
            data.UnitOfWork.DataContext.AppUserProgresses.Add(new AppUserProgress
            {
                AppUserId = data.ReaderId, ChapterId = issue.Id, SeriesId = issue.Volume.SeriesId, VolumeId = issue.VolumeId,
                LibraryId = issue.Volume.Series.LibraryId, PagesRead = pagesRead,
            });
        }
        await data.UnitOfWork.CommitAsync();

        var names = await RunFilter(data, data.ReaderId, Request(FilterCombination.And,
            Rule(ChapterFilterField.ReadProgress, comparison, percent)));

        Assert.Equal(expected, names);
    }

    [Fact]
    public async Task V3_Chapter_People_MatchesACreditInAnyRole()
    {
        var data = await Setup();

        var anyRole = await RunFilter(data, data.ReaderId, Request(FilterCombination.And,
            Rule(ChapterFilterField.People, FilterComparison.Contains, data.AnnId)));
        var writer = await RunFilter(data, data.ReaderId, Request(FilterCombination.And,
            Rule(ChapterFilterField.Writers, FilterComparison.Contains, data.AnnId)));

        Assert.Equal(["Mature Romance 1", "Teen Horror 2"], anyRole);
        Assert.Equal(["Teen Horror 2"], writer);
    }

    [Fact]
    public async Task V3_Chapter_HiddenLibrary_NotReturned()
    {
        var data = await Setup();

        var names = await RunFilter(data, data.ReaderId, Request(FilterCombination.And));

        Assert.DoesNotContain("Hidden Horror 1", names);
        Assert.Equal(5, names.Count);
    }

    [Fact]
    public async Task V3_Chapter_AgeRating_UsesSeriesRating()
    {
        var data = await Setup();

        var names = await RunFilter(data, data.TeenId, Request(FilterCombination.And));

        Assert.Equal(["Teen Horror 1", "Teen Horror 2", "Teen Horror 3"], names);
    }

    [Fact]
    public async Task V3_Chapter_SeriesRuleThatFiltersNothing_IsLeftOutOfOr()
    {
        var data = await Setup();

        var names = await RunFilter(data, data.ReaderId, Request(FilterCombination.Or,
            Rule(ChapterFilterField.Writers, FilterComparison.Contains, data.AnnId),
            Rule(SeriesFilterField.Genres, FilterComparison.Contains, string.Empty)));

        Assert.Equal(["Teen Horror 2"], names);
    }

    [Fact]
    public async Task V3_Chapter_SortByReleaseDate_PageKeepsSortOrder()
    {
        var data = await Setup();
        var request = Request(FilterCombination.And, Rule(SeriesFilterField.SeriesName, FilterComparison.Equal, "Teen Horror"));
        request.Filter.Sort = ChapterFieldKeys.Sort(ChapterSortField.ReleaseDate, isAscending: false);

        var names = await RunFilter(data, data.ReaderId, request);

        Assert.Equal(["Teen Horror 2", "Teen Horror 3", "Teen Horror 1"], names);
    }

    [Fact]
    public async Task V3_Chapter_OthersPrivateReadingList_MatchesNothing()
    {
        var data = await Setup();
        var request = Request(FilterCombination.And, Rule(ChapterFilterField.ReadingLists, FilterComparison.Contains, data.TeensListId));

        Assert.Empty(await RunFilter(data, data.ReaderId, request));
        Assert.Equal(["Teen Horror 2"], await RunFilter(data, data.TeenId, request));
    }

    [Fact]
    public async Task ReadingListFilterIds_EqualThePagedResults()
    {
        var data = await Setup();
        var repository = data.UnitOfWork.ChapterRepository;
        await Assert.ThrowsAsync<KavitaException>(() => repository.GetReadingListFilterIdsAsync(data.ReaderId, Request(FilterCombination.And)));

        foreach (var userId in new[] { data.ReaderId, data.TeenId })
        {
            foreach (var isAscending in new[] { true, false })
            {
                var request = Request(FilterCombination.And, Rule(SeriesFilterField.Genres, FilterComparison.Contains, data.HorrorId));
                request.Scope = [Rule(ChapterFilterField.ReadingLists, FilterComparison.Contains, data.ReadersListId)];
                request.Filter.Sort = ChapterFieldKeys.Sort(ChapterSortField.Number, isAscending);

                var paged = await repository.GetChapterDtoForFilterAsync(userId, new UserParams(), request);

                Assert.Equal(paged.Select(c => c.Id), await repository.GetReadingListFilterIdsAsync(userId, request));
            }
        }
    }

    [Fact]
    public async Task V3_Chapter_ReadingListScope_NoSort_DefaultsToListOrder()
    {
        var data = await Setup();
        var request = Request(FilterCombination.And);
        request.Scope = [Rule(ChapterFilterField.ReadingLists, FilterComparison.Contains, data.ReadersListId)];

        Assert.Equal(["Teen Horror 3", "Mature Romance 1", "Teen Horror 1"], await RunFilter(data, data.ReaderId, request));
    }

    [Fact]
    public async Task V3_Chapter_ReadingListInRoot_KeepsListOrder()
    {
        var data = await Setup();
        var request = Request(FilterCombination.And,
            Rule(ChapterFilterField.ReadingLists, FilterComparison.Contains, data.ReadersListId),
            Rule(SeriesFilterField.Genres, FilterComparison.Contains, data.HorrorId));
        request.Filter.Sort = ChapterFieldKeys.Sort(ChapterSortField.ReadingListOrder, isAscending: false);

        Assert.Equal(["Teen Horror 1", "Teen Horror 3"], await RunFilter(data, data.ReaderId, request));
    }

    [Fact]
    public void ReadingListOrderSort_WithoutOneNamedList_IsRejected()
    {
        var listRule = Rule(ChapterFilterField.ReadingLists, FilterComparison.Contains, 3);
        var cases = new Dictionary<string, FilterV3RequestDto>
        {
            ["no list"] = Request(FilterCombination.And),
            ["two lists"] = Request(FilterCombination.And, Rule(ChapterFilterField.ReadingLists, FilterComparison.Contains, "3,5")),
            ["not contains"] = Request(FilterCombination.And, Rule(ChapterFilterField.ReadingLists, FilterComparison.NotContains, 3)),
            ["root is or"] = Request(FilterCombination.Or, listRule, Rule(ChapterFilterField.Pages, FilterComparison.GreaterThan, 5)),
            ["nested group"] = Request(FilterCombination.And, new FilterGroupDto { Op = FilterCombination.And, Children = [listRule] }),
            ["scope and root differ"] = Request(FilterCombination.And, Rule(ChapterFilterField.ReadingLists, FilterComparison.Contains, 5)),
        };
        cases["scope and root differ"].Scope = [listRule];

        var accepted = new List<string>();
        foreach (var (name, request) in cases)
        {
            request.Filter.Sort = ChapterFieldKeys.Sort(ChapterSortField.ReadingListOrder);
            if (Record.Exception(() => FilterV3Validator.Validate(request)) is not KavitaException { Message: "smart-filter-invalid" })
            {
                accepted.Add(name);
            }
        }

        var sameInScopeAndRoot = Request(FilterCombination.And, listRule);
        sameInScopeAndRoot.Scope = [listRule];
        sameInScopeAndRoot.Filter.Sort = ChapterFieldKeys.Sort(ChapterSortField.ReadingListOrder);
        FilterV3Validator.Validate(sameInScopeAndRoot);
        FilterV3Validator.Validate(sameInScopeAndRoot.Filter);

        Assert.Empty(accepted);
    }

    [Fact]
    public async Task V3_SeriesFilter_ChapterRule_IsRejected()
    {
        var data = await Setup();
        var request = Request(FilterCombination.And, Rule(ChapterFilterField.Writers, FilterComparison.Contains, data.TomId));
        request.Filter.Entity = FilterEntityType.Series;

        var ex = await Assert.ThrowsAsync<KavitaException>(() =>
            data.UnitOfWork.SeriesRepository.GetSeriesDtoForFilterAsync(data.ReaderId, new UserParams(), request));

        Assert.Equal("smart-filter-invalid", ex.Message);
    }

    [Fact]
    public async Task V3_SeriesEndpoint_ChapterFilter_IsRejected()
    {
        var data = await Setup();
        var request = Request(FilterCombination.And, Rule(ChapterFilterField.Writers, FilterComparison.Contains, data.TomId));
        request.Filter.Sort = ChapterFieldKeys.Sort(ChapterSortField.ReleaseDate);

        var ex = await Assert.ThrowsAsync<KavitaException>(() =>
            data.UnitOfWork.SeriesRepository.GetSeriesDtoForFilterAsync(data.ReaderId, new UserParams(), request));

        Assert.Equal("smart-filter-entity-not-supported", ex.Message);
    }

    [Fact]
    public async Task FieldTable_EveryAllowedComparison_Runs()
    {
        var data = await Setup();
        var failures = new List<string>();

        foreach (var row in ChapterFieldTable.Rows.Values.Concat(SeriesFieldTable.Rows.Values))
        {
            foreach (var comparison in row.Comparisons)
            {
                var rule = new FilterRuleDto { Field = row.Key, Comparison = comparison, Value = SampleValue(row.ValueType, comparison) };
                try
                {
                    await RunFilter(data, data.AdminId, Request(FilterCombination.And, rule));
                }
                catch (Exception ex)
                {
                    failures.Add($"{row.Key} {comparison}: {ex.GetType().Name} {ex.Message}");
                }
            }
        }

        foreach (var sort in ChapterFieldKeys.Sorts.Keys)
        {
            var request = sort == ChapterSortField.ReadingListOrder
                ? Request(FilterCombination.And, Rule(ChapterFilterField.ReadingLists, FilterComparison.Contains, data.ReadersListId))
                : Request(FilterCombination.And);
            request.Filter.Sort = ChapterFieldKeys.Sort(sort);
            try
            {
                await RunFilter(data, data.AdminId, request);
            }
            catch (Exception ex)
            {
                failures.Add($"sort {sort}: {ex.GetType().Name} {ex.Message}");
            }
        }

        Assert.Empty(failures);
    }

    [Fact]
    public void FieldTable_ComparisonNotInTable_IsRejected()
    {
        var accepted = new List<string>();

        foreach (var row in ChapterFieldTable.Rows.Values)
        {
            foreach (var comparison in Enum.GetValues<FilterComparison>().Except(row.Comparisons))
            {
                var rule = new FilterRuleDto { Field = row.Key, Comparison = comparison, Value = SampleValue(row.ValueType, comparison) };
                var ex = Record.Exception(() => FilterV3Validator.Validate(Request(FilterCombination.And, rule)));
                if (ex is not KavitaException { Message: "smart-filter-invalid" })
                {
                    accepted.Add($"{row.Key} {comparison}");
                }
            }
        }

        Assert.Empty(accepted);
    }

    private static string SampleValue(FilterValueType valueType, FilterComparison comparison)
    {
        return valueType switch
        {
            FilterValueType.Text => "a",
            FilterValueType.Number or FilterValueType.Year or FilterValueType.Days => "5",
            FilterValueType.Date => comparison is FilterComparison.IsInLast or FilterComparison.IsNotInLast ? "30" : "2020-01-01",
            FilterValueType.Boolean => "true",
            FilterValueType.FileSize => "1 MB",
            FilterValueType.IdList or FilterValueType.EnumList => "1,2",
            FilterValueType.TextList => "en",
            FilterValueType.FieldList => "series.genres,series.tags",
            _ => throw new ArgumentOutOfRangeException(nameof(valueType), valueType, null),
        };
    }

    private sealed record ChapterTestData(
        IUnitOfWork UnitOfWork,
        Dictionary<int, string> SeriesNames,
        int ReaderId,
        int TeenId,
        int AdminId,
        int HorrorId,
        int TomId,
        int AnnId,
        int TeensListId,
        int ReadersListId);
}
