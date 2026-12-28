using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Kavita.API.Database;
using Kavita.Common.Helpers;
using Kavita.Database.Extensions;
using Kavita.Database.Extensions.Filters.v3;
using Kavita.Models.Builders;
using Kavita.Models.DTOs.Filtering.v2;
using Kavita.Models.DTOs.Filtering.v2.FilterFields;
using Kavita.Models.DTOs.Filtering.v2.Requests;
using Kavita.Models.DTOs.Filtering.v2.SortFields;
using Kavita.Models.DTOs.Filtering.v3;
using Kavita.Models.Entities;
using Kavita.Models.Entities.Enums;
using Kavita.Models.Entities.Progress;
using Kavita.Services.Builders;
using Kavita.Services.Helpers.SmartFilter;
using Microsoft.EntityFrameworkCore;
using Xunit;
using Xunit.Abstractions;

namespace Kavita.Database.Tests.Repositories;

public class ReadingListRepositoryFilterTests(ITestOutputHelper outputHelper) : AbstractDbTest(outputHelper)
{
    private async Task<ReadingListTestData> Setup()
    {
        var (unitOfWork, context, _) = await CreateDatabase();

        var tom = new PersonBuilder("Tom King").Build();
        var ann = new PersonBuilder("Ann Nocenti").Build();

        var library = new LibraryBuilder("A")
            .WithSeries(new SeriesBuilder("Batman")
                .WithVolume(new VolumeBuilder("1")
                    .WithChapter(new ChapterBuilder("1").WithPerson(tom, PersonRole.Writer).Build())
                    .WithChapter(new ChapterBuilder("2").WithPerson(ann, PersonRole.Writer).Build())
                    .WithChapter(new ChapterBuilder("3").WithPerson(ann, PersonRole.Writer).Build())
                    .Build())
                .Build())
            .Build();
        context.Library.Add(library);
        await context.SaveChangesAsync();

        var reader = new AppUserBuilder("reader", "reader@example.com").WithLibrary(library).Build();
        var teen = new AppUserBuilder("teen", "teen@example.com").WithLibrary(library).Build();
        teen.AgeRestriction = AgeRating.Teen;
        teen.AgeRestrictionIncludeUnknowns = true;
        var admin = new AppUserBuilder("admin", "admin@example.com").WithLibrary(library).Build();
        context.AppUser.AddRange(reader, teen, admin);
        await context.SaveChangesAsync();

        var series = library.Series.First();
        var chapters = series.Volumes[0].Chapters.OrderBy(c => c.SortOrder).ToList();

        context.ReadingList.AddRange(
            List("Tom Event", reader.Id, series, chapters[0], chapters[1]).Build(),
            List("Ann Solo", reader.Id, series, chapters[1]).Build(),
            List("Promoted Mature", admin.Id, series, chapters[0], chapters[1], chapters[2])
                .WithPromoted(true).WithRating(AgeRating.Mature17Plus).Build(),
            List("Promoted Teen Ann", admin.Id, series, chapters[2]).WithPromoted(true).WithRating(AgeRating.Teen).Build(),
            List("Admin Private Tom", admin.Id, series, chapters[0]).Build());
        await context.SaveChangesAsync();

        return new ReadingListTestData(unitOfWork, reader.Id, teen.Id, tom.Id, ann.Id);
    }

    private static ReadingListBuilder List(string title, int userId, Series series, params Chapter[] chapters)
    {
        var builder = new ReadingListBuilder(title).WithAppUserId(userId);
        for (var i = 0; i < chapters.Length; i++)
        {
            builder.WithItem(new ReadingListItemBuilder(i, series.Id, chapters[i].VolumeId, chapters[i].Id).Build());
        }

        return builder;
    }

    [Fact]
    public async Task V3_NestedGroup_WriterAndCountOrTitle()
    {
        var data = await Setup();
        var filter = new FilterV3Dto
        {
            Entity = FilterEntityType.ReadingList,
            Root = new FilterGroupDto
            {
                Op = FilterCombination.Or,
                Children =
                [
                    new FilterGroupDto
                    {
                        Op = FilterCombination.And,
                        Children =
                        [
                            ReadingListFieldKeys.Rule(ReadingListFilterField.Writer, FilterComparison.Contains, $"{data.TomId}"),
                            ReadingListFieldKeys.Rule(ReadingListFilterField.ItemCount, FilterComparison.Equal, "2"),
                        ],
                    },
                    ReadingListFieldKeys.Rule(ReadingListFilterField.Title, FilterComparison.Equal, "Promoted Teen Ann"),
                ],
            },
        };

        var titles = await RunFilter(data, data.ReaderId, new FilterV3RequestDto { Filter = filter });

        Assert.Equal(["Promoted Teen Ann", "Tom Event"], titles);
    }

    private static async Task<List<string>> RunV2(ReadingListTestData data, int userId, FilterCombination combination,
        params ReadingListFilterStatementDto[] statements)
    {
        var filter = new ReadingListFilterDto { Combination = combination, Statements = [.. statements] };
        return await RunFilter(data, userId, new FilterV3RequestDto { Filter = FilterV2ToV3Converter.Convert(filter) });
    }

    private static async Task<List<string>> RunFilter(ReadingListTestData data, int userId, FilterV3RequestDto request)
    {
        var result = await data.UnitOfWork.ReadingListRepository.GetBrowseReadingListDtos(userId, request, new UserParams());

        return result.Select(r => r.Title).Order().ToList();
    }

    private static ReadingListFilterStatementDto Statement(ReadingListFilterField field, FilterComparison comparison, object value)
    {
        return new ReadingListFilterStatementDto { Field = field, Comparison = comparison, Value = value.ToString()! };
    }

    [Fact]
    public async Task V2_NoStatements_OwnAndPromotedLists()
    {
        var data = await Setup();

        Assert.Equal(["Ann Solo", "Promoted Mature", "Promoted Teen Ann", "Tom Event"], await RunV2(data, data.ReaderId, FilterCombination.And));
    }

    [Fact]
    public async Task V2_And_WriterAndItemCount_ReturnsBoth()
    {
        var data = await Setup();

        var titles = await RunV2(data, data.ReaderId, FilterCombination.And,
            Statement(ReadingListFilterField.Writer, FilterComparison.Contains, data.TomId),
            Statement(ReadingListFilterField.ItemCount, FilterComparison.LessThan, 3));

        Assert.Equal(["Tom Event"], titles);
    }

    [Fact]
    public async Task V2_Or_TitleOrWriter_ReturnsEither()
    {
        var data = await Setup();

        var titles = await RunV2(data, data.ReaderId, FilterCombination.Or,
            Statement(ReadingListFilterField.Title, FilterComparison.Matches, "Solo"),
            Statement(ReadingListFilterField.Writer, FilterComparison.Contains, data.TomId));

        Assert.Equal(["Ann Solo", "Promoted Mature", "Tom Event"], titles);
    }

    [Fact]
    public async Task V2_AgeRestrictedUser_DoesNotSeeMatureList()
    {
        var data = await Setup();

        var titles = await RunV2(data, data.TeenId, FilterCombination.And,
            Statement(ReadingListFilterField.Writer, FilterComparison.Contains, data.AnnId));

        Assert.Equal(["Promoted Teen Ann"], titles);
    }

    [Fact]
    public async Task OwnerOptions_OnlyNameOwnersOfListsTheUserCanSee()
    {
        var data = await Setup();
        await data.UnitOfWork.DataContext.ReadingList
            .Where(r => r.Title == "Promoted Teen Ann")
            .ExecuteUpdateAsync(set => set.SetProperty(r => r.Promoted, false));

        // The admin's one promoted list is now Mature, which the teen can't see
        Assert.Equal(["admin", "reader"], await Owners(data.ReaderId));
        Assert.Equal(["teen"], await Owners(data.TeenId));

        async Task<List<string>> Owners(int userId)
        {
            var options = await data.UnitOfWork.ReadingListRepository.GetOwnerFilterOptionsAsync(userId, null, null, new UserParams());
            return options.Select(o => o.Label).ToList();
        }
    }

    /// <summary>
    /// Each key is written as "title size name", with the title of the list at the key's position
    /// </summary>
    [Theory]
    [InlineData(ReadingListSortField.Title, "A 1 Ann Solo, P 2 Promoted Mature, T 1 Tom Event", "T 1 Tom Event, P 2 Promoted Teen Ann, A 1 Ann Solo")]
    [InlineData(ReadingListSortField.ReleaseYearStart, "? 1 Tom Event, 1999 2 Ann Solo, 2020 1 Promoted Teen Ann",
        "2020 1 Promoted Teen Ann, 1999 2 Ann Solo, ? 1 Tom Event")]
    [InlineData(ReadingListSortField.ReleaseYearEnd, "? 1 Tom Event, 2001 1 Ann Solo, 2020 2 Promoted Mature",
        "2020 2 Promoted Mature, 2001 1 Ann Solo, ? 1 Tom Event")]
    [InlineData(ReadingListSortField.ItemCount, "1 2 Ann Solo, 2 2 Tom Event", "2 2 Promoted Mature, 1 2 Ann Solo")]
    public async Task JumpKeys_StartWhereTheListHasThem(ReadingListSortField field, string ascending, string descending)
    {
        var data = await Setup();
        await SetYears("Ann Solo", 1999, 2001);
        await SetYears("Promoted Mature", 1999, 2020);
        await SetYears("Promoted Teen Ann", 2020, 2020);

        Assert.Equal(ascending, await Keys(true));
        Assert.Equal(descending, await Keys(false));

        async Task<string> Keys(bool isAscending)
        {
            var request = new FilterV3RequestDto
            {
                Filter = new FilterV3Dto { Entity = FilterEntityType.ReadingList, Sort = ReadingListFieldKeys.Sort(field, isAscending) },
            };
            var keys = await data.UnitOfWork.ReadingListRepository.GetFilterJumpKeysAsync(data.ReaderId, request);
            var rows = await data.UnitOfWork.ReadingListRepository.GetBrowseReadingListDtos(data.ReaderId, request, new UserParams());

            return string.Join(", ", keys.Select(k => $"{k.Title} {k.Size} {rows[k.StartIndex].Title}"));
        }

        Task SetYears(string title, int start, int end) => data.UnitOfWork.DataContext.ReadingList
            .Where(r => r.Title == title)
            .ExecuteUpdateAsync(set => set.SetProperty(r => r.StartingYear, start).SetProperty(r => r.EndingYear, end));
    }

    [Fact]
    public async Task UnreadItemsSort_CountsNeverOpenedItemsTheUserCanSee()
    {
        var data = await Setup();
        var context = data.UnitOfWork.DataContext;
        var shown = await context.Series.Include(s => s.Volumes).ThenInclude(v => v.Chapters).SingleAsync();
        var chapters = shown.Volumes[0].Chapters.OrderBy(c => c.SortOrder).ToList();

        var hidden = new SeriesBuilder("Hidden")
            .WithVolume(new VolumeBuilder("1")
                .WithChapter(new ChapterBuilder("1").Build())
                .WithChapter(new ChapterBuilder("2").Build())
                .Build())
            .Build();
        context.Library.Add(new LibraryBuilder("No access").WithSeries(hidden).Build());

        // Issue 1 is started, issue 2 was marked as unread again, issue 3 was never opened
        context.AppUserProgresses.AddRange(Progress(data.ReaderId, chapters[0], 1), Progress(data.ReaderId, chapters[1], 0),
            Progress(data.TeenId, chapters[2], 1));
        await context.SaveChangesAsync();

        var annSolo = await context.ReadingList.Include(r => r.Items).SingleAsync(r => r.Title == "Ann Solo");
        foreach (var chapter in hidden.Volumes[0].Chapters)
        {
            annSolo.Items.Add(new ReadingListItemBuilder(annSolo.Items.Count, hidden.Id, chapter.VolumeId, chapter.Id).Build());
        }
        await context.SaveChangesAsync();

        Assert.Equal("1 3 Tom Event, 2 1 Promoted Mature", await Keys(true));
        Assert.Equal("2 1 Promoted Mature, 1 3 Tom Event", await Keys(false));

        AppUserProgress Progress(int userId, Chapter chapter, int pagesRead) => new()
        {
            AppUserId = userId,
            LibraryId = shown.LibraryId,
            SeriesId = shown.Id,
            VolumeId = chapter.VolumeId,
            ChapterId = chapter.Id,
            PagesRead = pagesRead,
        };

        async Task<string> Keys(bool isAscending)
        {
            var request = new FilterV3RequestDto
            {
                Filter = new FilterV3Dto
                {
                    Entity = FilterEntityType.ReadingList,
                    Sort = ReadingListFieldKeys.Sort(ReadingListSortField.UnreadItems, isAscending),
                },
            };
            var keys = await data.UnitOfWork.ReadingListRepository.GetFilterJumpKeysAsync(data.ReaderId, request);
            var rows = await data.UnitOfWork.ReadingListRepository.GetBrowseReadingListDtos(data.ReaderId, request, new UserParams());

            return string.Join(", ", keys.Select(k => $"{k.Title} {k.Size} {rows[k.StartIndex].Title}"));
        }
    }

    [Fact]
    public async Task JumpKeys_KnowEverySort()
    {
        var data = await Setup();
        var context = data.UnitOfWork.DataContext;

        foreach (var field in Enum.GetValues<ReadingListSortField>())
        {
            await context.ReadingList.ToJumpKeysAsync(field, context.ReadingListItem, true, 0);
        }
    }

    private sealed record ReadingListTestData(IUnitOfWork UnitOfWork, int ReaderId, int TeenId, int TomId, int AnnId);
}
