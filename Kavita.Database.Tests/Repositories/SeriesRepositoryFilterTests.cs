using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Kavita.API.Database;
using Kavita.Common;
using Kavita.Common.Helpers;
using Kavita.Database.Extensions;
using Kavita.Database.Extensions.Filters.v3;
using Kavita.Models.Builders;
using Kavita.Models.DTOs.Filtering.v2;
using Kavita.Models.DTOs.Filtering.v2.FilterFields;
using Kavita.Models.DTOs.Filtering.v2.Requests;
using Kavita.Models.DTOs.Filtering.v2.SortFields;
using Kavita.Models.DTOs.Filtering.v3;
using Kavita.Models.Constants;
using Kavita.Models.Entities;
using Kavita.Models.Entities.Enums;
using Kavita.Models.Entities.Metadata;
using Kavita.Models.Entities.Person;
using Kavita.Models.Entities.Progress;
using Kavita.Models.Entities.User;
using Kavita.Services.Builders;
using Kavita.Services.Helpers.SmartFilter;
using Microsoft.EntityFrameworkCore;
using Xunit;
using Xunit.Abstractions;

namespace Kavita.Database.Tests.Repositories;

public class SeriesRepositoryFilterTests(ITestOutputHelper outputHelper) : AbstractDbTest(outputHelper)
{
    private async Task<FilterTestData> Setup()
    {
        var (unitOfWork, context, _) = await CreateDatabase();

        var horror = new GenreBuilder("Horror").Build();
        var romance = new GenreBuilder("Romance").Build();
        var gore = new TagBuilder("Gore").Build();

        var libA = new LibraryBuilder("A")
            .WithSeries(new SeriesBuilder("Horror Want To Read")
                .WithMetadata(new SeriesMetadataBuilder().WithGenres([horror]).WithTags([gore]).Build())
                .Build())
            .WithSeries(new SeriesBuilder("Romance Want To Read")
                .WithMetadata(new SeriesMetadataBuilder().WithGenres([romance]).Build())
                .Build())
            .WithSeries(new SeriesBuilder("Horror Gore")
                .WithMetadata(new SeriesMetadataBuilder().WithGenres([horror]).WithTags([gore]).Build())
                .Build())
            .WithSeries(new SeriesBuilder("Horror Only")
                .WithMetadata(new SeriesMetadataBuilder().WithGenres([horror]).Build())
                .Build())
            .Build();

        var libB = new LibraryBuilder("B")
            .WithSeries(new SeriesBuilder("B Horror")
                .WithMetadata(new SeriesMetadataBuilder().WithGenres([horror]).Build())
                .Build())
            .WithSeries(new SeriesBuilder("B Mature Horror")
                .WithMetadata(new SeriesMetadataBuilder().WithGenres([horror]).WithAgeRating(AgeRating.Mature17Plus).Build())
                .Build())
            .Build();

        context.Library.AddRange(libA, libB);
        await context.SaveChangesAsync();

        var reader = new AppUserBuilder("reader", "reader@example.com").WithLibrary(libA).WithLibrary(libB).Build();
        reader.WantToRead =
        [
            new AppUserWantToRead { SeriesId = libA.Series.First(s => s.Name == "Horror Want To Read").Id },
            new AppUserWantToRead { SeriesId = libA.Series.First(s => s.Name == "Romance Want To Read").Id },
        ];

        var teen = new AppUserBuilder("teen", "teen@example.com").WithLibrary(libA).WithLibrary(libB).Build();
        teen.AgeRestriction = AgeRating.Teen;
        teen.AgeRestrictionIncludeUnknowns = true;

        context.AppUser.AddRange(reader, teen);
        await context.SaveChangesAsync();

        var teensPrivate = new AppUserCollectionBuilder("Private").WithItem(libA.Series.First(s => s.Name == "Horror Only")).Build();
        teen.Collections = [teensPrivate];

        var admin = new AppUserBuilder("admin", "admin@example.com").WithLibrary(libA).WithLibrary(libB)
            .WithRole(PolicyConstants.AdminRole).Build();
        context.AppUser.Add(admin);
        await context.SaveChangesAsync();

        // Romance Want To Read averages 4.5, Horror Only 2, and Horror Gore's row was never rated
        context.AppUserRating.AddRange(
            new AppUserRating { AppUserId = reader.Id, SeriesId = libA.Series.First(s => s.Name == "Romance Want To Read").Id, Rating = 4, HasBeenRated = true },
            new AppUserRating { AppUserId = teen.Id, SeriesId = libA.Series.First(s => s.Name == "Romance Want To Read").Id, Rating = 5, HasBeenRated = true },
            new AppUserRating { AppUserId = teen.Id, SeriesId = libA.Series.First(s => s.Name == "Horror Only").Id, Rating = 2, HasBeenRated = true },
            new AppUserRating { AppUserId = reader.Id, SeriesId = libA.Series.First(s => s.Name == "Horror Gore").Id, Rating = 0, HasBeenRated = false });
        await context.SaveChangesAsync();

        return new FilterTestData(unitOfWork, reader.Id, teen.Id, admin.Id, libA.Id, libB.Id, horror.Id, romance.Id, gore.Id, teensPrivate.Id);
    }

    private static async Task<List<string>> RunFilter(FilterTestData data, int userId, FilterCombination combination,
        params SeriesFilterStatementDto[] statements)
    {
        var filter = new SeriesFilterV2Dto { Combination = combination, Statements = [.. statements] };
        return await RunFilter(data, userId, new FilterV3RequestDto { Filter = FilterV2ToV3Converter.Convert(filter) });
    }

    private static async Task<List<string>> RunFilter(FilterTestData data, int userId, FilterV3RequestDto request)
    {
        var result = await data.UnitOfWork.SeriesRepository.GetSeriesDtoForFilterAsync(userId, new UserParams(), request);

        return result.Select(s => s.Name).Order().ToList();
    }

    private static FilterV3RequestDto Request(FilterCombination op, params FilterNodeDto[] children)
    {
        return new FilterV3RequestDto { Filter = new FilterV3Dto { Root = Group(op, children) } };
    }

    private static FilterGroupDto Group(FilterCombination op, params FilterNodeDto[] children)
    {
        return new FilterGroupDto { Op = op, Children = [.. children] };
    }

    private static FilterRuleDto Rule(SeriesFilterField field, FilterComparison comparison, object value)
    {
        return SeriesFieldKeys.Rule(field, comparison, value.ToString()!);
    }

    private static SeriesFilterStatementDto Statement(SeriesFilterField field, FilterComparison comparison, object value)
    {
        return new SeriesFilterStatementDto { Field = field, Comparison = comparison, Value = value.ToString()! };
    }

    /// <summary>
    /// Each key is written as "title size name", with the name of the series the list has at the key's position
    /// </summary>
    [Theory]
    [InlineData(SeriesSortField.SortName, "A 1 A, B 1 B, C 1 C, D 1 D", "D 1 D, C 1 C, B 1 B, A 1 A")]
    [InlineData(SeriesSortField.CreatedDate, "2024-01 2 A, 2024-02 1 C, 2025-01 1 D", "2025-01 1 D, 2024-02 1 C, 2024-01 2 B")]
    [InlineData(SeriesSortField.LastModifiedDate, "2024-01 2 A, 2024-02 1 C, 2025-01 1 D", "2025-01 1 D, 2024-02 1 C, 2024-01 2 B")]
    [InlineData(SeriesSortField.LastChapterAdded, "2024-01 2 A, 2024-02 1 C, 2025-01 1 D", "2025-01 1 D, 2024-02 1 C, 2024-01 2 B")]
    [InlineData(SeriesSortField.TimeToRead, "0 2 A, 2 1 C, 100 1 D", "100 1 D, 2 1 C, 0 2 B")]
    [InlineData(SeriesSortField.ReleaseYear, "? 2 A, 1999 1 C, 2020 1 D", "2020 1 D, 1999 1 C, ? 2 A")]
    [InlineData(SeriesSortField.ReadProgress, "? 2 A, 2024-03 1 C, 2024-05 1 D", "2024-05 1 D, 2024-03 1 C, ? 2 A")]
    [InlineData(SeriesSortField.AverageRating, "? 2 A, 70 1 C, 90 1 D", "90 1 D, 70 1 C, ? 2 A")]
    [InlineData(SeriesSortField.UserRating, "? 2 A, 3.5 1 C, 5 1 D", "5 1 D, 3.5 1 C, ? 2 A")]
    [InlineData(SeriesSortField.CommunityRating, "3.5 1 C, 5 1 D, ? 2 A", "5 1 D, 3.5 1 C, ? 2 A")]
    [InlineData(SeriesSortField.MetadataExpires, "2027-01 1 C, 2027-03 1 D, ? 2 A", "2027-03 1 D, 2027-01 1 C, ? 2 A")]
    [InlineData(SeriesSortField.UnreadChapterCount, "0 1 D, 1 2 A, 5 1 C", "5 1 C, 1 2 A, 0 1 D")]
    [InlineData(SeriesSortField.ChapterCount, "1 3 A, 5 1 C", "5 1 C, 1 3 A")]
    [InlineData(SeriesSortField.Pages, "0 2 A, 200 1 C, 5000 1 D", "5000 1 D, 200 1 C, 0 2 B")]
    [InlineData(SeriesSortField.WordCount, "? 2 A, 5000 1 C, 100000 1 D", "100000 1 D, 5000 1 C, ? 2 A")]
    [InlineData(SeriesSortField.Random, "", "")]
    public async Task JumpKeys_StartWhereTheListHasThem(SeriesSortField field, string ascending, string descending)
    {
        var (unitOfWork, context, _) = await CreateDatabase();
        var library = new LibraryBuilder("L").Build();
        foreach (var name in new[] { "A", "B", "C", "D" })
        {
            library.Series.Add(new SeriesBuilder(name)
                .WithMetadata(new SeriesMetadataBuilder().Build())
                .WithVolume(new VolumeBuilder("1").WithChapter(new ChapterBuilder("1").WithPages(1).Build()).Build())
                .Build());
        }
        // Five issues in C only when the special counts
        var moreOfC = new VolumeBuilder("2").WithChapter(new ChapterBuilder("Special").WithIsSpecial(true).WithPages(1).Build());
        foreach (var number in new[] { "2", "3", "4" })
        {
            moreOfC.WithChapter(new ChapterBuilder(number).WithPages(1).Build());
        }
        library.Series.ElementAt(2).Volumes.Add(moreOfC.Build());
        context.Library.Add(library);
        var user = new AppUserBuilder("reader", "reader@example.com").WithLibrary(library).WithRole(PolicyConstants.AdminRole).Build();
        context.AppUser.Add(user);
        await context.SaveChangesAsync();

        var series = library.Series.ToList();
        var (b, c, d) = (series[1], series[2], series[3]);
        c.Metadata.ReleaseYear = 1999;
        d.Metadata.ReleaseYear = 2020;
        b.ExternalSeriesMetadata = new ExternalSeriesMetadata { AverageExternalRating = -1 };
        c.ExternalSeriesMetadata = new ExternalSeriesMetadata { AverageExternalRating = 75, ValidUntilUtc = new DateTime(2027, 1, 1) };
        d.ExternalSeriesMetadata = new ExternalSeriesMetadata { AverageExternalRating = 100, ValidUntilUtc = new DateTime(2027, 3, 1) };
        // C is opened but not read
        context.AppUserProgresses.AddRange(Progress(c, 0), Progress(d, 1));
        context.AppUserRating.AddRange(Rating(c, 3.5f), Rating(d, 5));
        await context.SaveChangesAsync();

        // Saving stamps the dates with today
        DateTime[] dates = [new(2024, 1, 3), new(2024, 1, 20), new(2024, 2, 1), new(2025, 1, 1)];
        float[] hours = [0.2f, 0.9f, 2, 140];
        int[] pages = [5, 50, 250, 6000];
        long[] words = [0, 0, 6000, 120_000];
        for (var i = 0; i < 4; i++)
        {
            var (id, date, hour, page, word) = (series[i].Id, dates[i], hours[i], pages[i], words[i]);
            await context.Series.Where(s => s.Id == id).ExecuteUpdateAsync(set => set
                .SetProperty(s => s.Created, date)
                .SetProperty(s => s.LastModified, date)
                .SetProperty(s => s.LastChapterAdded, date)
                .SetProperty(s => s.AvgHoursToRead, hour)
                .SetProperty(s => s.Pages, page)
                .SetProperty(s => s.WordCount, word));
        }
        await context.AppUserProgresses.Where(p => p.SeriesId == c.Id).ExecuteUpdateAsync(s => s.SetProperty(p => p.LastModifiedUtc, new DateTime(2024, 3, 1)));
        await context.AppUserProgresses.Where(p => p.SeriesId == d.Id).ExecuteUpdateAsync(s => s.SetProperty(p => p.LastModifiedUtc, new DateTime(2024, 5, 1)));

        Assert.Equal(ascending, await Keys(true));
        Assert.Equal(descending, await Keys(false));

        async Task<string> Keys(bool isAscending)
        {
            var request = new FilterV3RequestDto { Filter = new FilterV3Dto { Sort = SeriesFieldKeys.Sort(field, isAscending) } };
            var keys = await unitOfWork.SeriesRepository.GetFilterJumpKeysAsync(user.Id, request);
            var rows = await unitOfWork.SeriesRepository.GetSeriesDtoForFilterAsync(user.Id, new UserParams(), request);

            return string.Join(", ", keys.Select(k => $"{k.Title} {k.Size} {rows[k.StartIndex].Name}"));
        }

        AppUserProgress Progress(Series read, int pagesRead) => new()
        {
            AppUserId = user.Id, ChapterId = read.Volumes[0].Chapters[0].Id, VolumeId = read.Volumes[0].Id, SeriesId = read.Id,
            LibraryId = library.Id, PagesRead = pagesRead,
        };

        AppUserRating Rating(Series rated, float rating) => new()
        {
            AppUserId = user.Id, SeriesId = rated.Id, Rating = rating, HasBeenRated = true,
        };
    }

    [Fact]
    public async Task JumpKeys_KnowEverySort()
    {
        var (_, context, _) = await CreateDatabase();

        foreach (var field in Enum.GetValues<SeriesSortField>())
        {
            await context.Series.ToJumpKeysAsync(1, field, true, 0);
        }
    }

    [Fact]
    public async Task V2_And_GenreAndTag_ReturnsIntersection()
    {
        var data = await Setup();

        var names = await RunFilter(data, data.ReaderId, FilterCombination.And,
            Statement(SeriesFilterField.Genres, FilterComparison.Contains, data.HorrorId),
            Statement(SeriesFilterField.Tags, FilterComparison.Contains, data.GoreId));

        Assert.Equal(["Horror Gore", "Horror Want To Read"], names);
    }

    [Fact]
    public async Task V2_Or_GenreOrTag_ReturnsUnion()
    {
        var data = await Setup();

        var names = await RunFilter(data, data.ReaderId, FilterCombination.Or,
            Statement(SeriesFilterField.Genres, FilterComparison.Contains, data.RomanceId),
            Statement(SeriesFilterField.Tags, FilterComparison.Contains, data.GoreId));

        Assert.Equal(["Horror Gore", "Horror Want To Read", "Romance Want To Read"], names);
    }

    [Fact]
    public async Task V2_LibraryIncludeTwo_ReturnsEitherLibrary()
    {
        var data = await Setup();

        // Two include rows under And still mean "in either library"
        var names = await RunFilter(data, data.ReaderId, FilterCombination.And,
            Statement(SeriesFilterField.Libraries, FilterComparison.Equal, data.LibAId),
            Statement(SeriesFilterField.Libraries, FilterComparison.Equal, data.LibBId));

        Assert.Equal(6, names.Count);
    }

    [Fact]
    public async Task V2_AgeRestrictedUser_DoesNotSeeRestrictedSeries()
    {
        var data = await Setup();

        var names = await RunFilter(data, data.TeenId, FilterCombination.And,
            Statement(SeriesFilterField.Genres, FilterComparison.Contains, data.HorrorId));

        Assert.Equal(["B Horror", "Horror Gore", "Horror Only", "Horror Want To Read"], names);
    }

    [Fact]
    public async Task Or_WantToReadAndHorror_ReturnsOnlyHorrorOnWantToRead()
    {
        var data = await Setup();

        var names = await RunFilter(data, data.ReaderId, FilterCombination.Or,
            Statement(SeriesFilterField.WantToRead, FilterComparison.Equal, "true"),
            Statement(SeriesFilterField.Genres, FilterComparison.Contains, data.HorrorId));

        Assert.Equal(["Horror Want To Read"], names);
    }

    [Fact]
    public async Task Or_LibraryExclusionWithGenre_ExcludesLibrary()
    {
        var data = await Setup();

        var names = await RunFilter(data, data.ReaderId, FilterCombination.Or,
            Statement(SeriesFilterField.Libraries, FilterComparison.NotContains, data.LibBId),
            Statement(SeriesFilterField.Genres, FilterComparison.Contains, data.HorrorId));

        Assert.Equal(["Horror Gore", "Horror Only", "Horror Want To Read"], names);
    }

    [Fact]
    public async Task V3_NestedGroups_AndOfOr_And_OrOfAnd()
    {
        var data = await Setup();
        var horror = Rule(SeriesFilterField.Genres, FilterComparison.Contains, data.HorrorId);
        var romance = Rule(SeriesFilterField.Genres, FilterComparison.Contains, data.RomanceId);
        var gore = Rule(SeriesFilterField.Tags, FilterComparison.Contains, data.GoreId);
        var wantToRead = Rule(SeriesFilterField.WantToRead, FilterComparison.Equal, "true");

        Assert.Equal(["Horror Want To Read", "Romance Want To Read"], await RunFilter(data, data.ReaderId,
            Request(FilterCombination.And, Group(FilterCombination.Or, romance, gore), wantToRead)));

        Assert.Equal(["Horror Gore", "Horror Want To Read", "Romance Want To Read"], await RunFilter(data, data.ReaderId,
            Request(FilterCombination.Or, romance, Group(FilterCombination.And, horror, gore))));
    }

    [Fact]
    public async Task V3_Scope_IsAlwaysAnd()
    {
        var data = await Setup();
        var request = Request(FilterCombination.Or,
            Rule(SeriesFilterField.Genres, FilterComparison.Contains, data.HorrorId),
            Rule(SeriesFilterField.Genres, FilterComparison.Contains, data.RomanceId));
        request.Scope = [Rule(SeriesFilterField.Libraries, FilterComparison.Contains, data.LibBId)];

        Assert.Equal(["B Horror", "B Mature Horror"], await RunFilter(data, data.ReaderId, request));
    }

    [Fact]
    public async Task V3_Or_ChildrenThatFilterNothing_AreIgnored()
    {
        var data = await Setup();

        var names = await RunFilter(data, data.ReaderId, Request(FilterCombination.Or,
            Rule(SeriesFilterField.Genres, FilterComparison.Contains, string.Empty),
            Group(FilterCombination.And),
            Rule(SeriesFilterField.Genres, FilterComparison.Contains, data.RomanceId)));

        Assert.Equal(["Romance Want To Read"], names);
    }

    [Fact]
    public async Task V3_Collection_OtherUsersPrivateCollection_IsInvisible()
    {
        var data = await Setup();
        var inCollection = Request(FilterCombination.And,
            Rule(SeriesFilterField.CollectionTags, FilterComparison.Contains, data.TeensPrivateCollectionId));
        var inNoCollection = Request(FilterCombination.And,
            Rule(SeriesFilterField.CollectionTags, FilterComparison.IsEmpty, string.Empty));

        Assert.Equal(["Horror Only"], await RunFilter(data, data.TeenId, inCollection));
        Assert.Empty(await RunFilter(data, data.ReaderId, inCollection));
        Assert.Contains("Horror Only", await RunFilter(data, data.ReaderId, inNoCollection));
    }

    [Fact]
    public async Task V3_AtTermLimit_Runs_AndOverIt_IsRejected()
    {
        var data = await Setup();
        FilterV3RequestDto MustContain(int count) => Request(FilterCombination.And,
            Rule(SeriesFilterField.Genres, FilterComparison.MustContains, string.Join(',', Enumerable.Repeat(data.RomanceId, count))));

        Assert.Equal(["Romance Want To Read"], await RunFilter(data, data.ReaderId, MustContain(FilterV3Validator.MaxTerms)));

        var ex = await Assert.ThrowsAsync<KavitaException>(() => RunFilter(data, data.ReaderId, MustContain(FilterV3Validator.MaxTerms + 1)));
        Assert.Equal("smart-filter-too-large", ex.Message);
    }

    [Theory]
    [InlineData(SeriesFilterField.Libraries)]
    [InlineData(SeriesFilterField.Series)]
    [InlineData(SeriesFilterField.Genres)]
    [InlineData(SeriesFilterField.Tags)]
    [InlineData(SeriesFilterField.Writers)]
    [InlineData(SeriesFilterField.CollectionTags)]
    [InlineData(SeriesFilterField.AgeRating)]
    [InlineData(SeriesFilterField.PublicationStatus)]
    [InlineData(SeriesFilterField.Formats)]
    [InlineData(SeriesFilterField.Languages)]
    public async Task V3_ListLongerThanSqliteAllowsParameters_Runs(SeriesFilterField field)
    {
        var data = await Setup();
        // SQLite allows 32,766 parameters. Enum fields repeat one value, the others count up past every real id
        var isEnum = field is SeriesFilterField.AgeRating or SeriesFilterField.PublicationStatus or SeriesFilterField.Formats;
        var values = string.Join(',', Enumerable.Range(1, 40_000).Select(i => isEnum ? 0 : i));

        var contains = await RunFilter(data, data.ReaderId, Request(FilterCombination.And, Rule(field, FilterComparison.Contains, values)));
        var notContains = await RunFilter(data, data.ReaderId, Request(FilterCombination.And, Rule(field, FilterComparison.NotContains, values)));
        var all = await RunFilter(data, data.ReaderId, Request(FilterCombination.And));

        Assert.Empty(contains.Intersect(notContains));
        Assert.Equal(all, contains.Concat(notContains).Order());
    }

    /// <summary>
    /// Most standalone books are stored as a special, so leaving specials out would count them as 0
    /// </summary>
    [Fact]
    public async Task V3_People_MatchesACreditInAnyRole()
    {
        var data = await Setup();
        var ann = new PersonBuilder("Ann").Build();
        data.UnitOfWork.DataContext.Person.Add(ann);
        await data.UnitOfWork.CommitAsync();
        foreach (var (name, role) in new[] { ("Horror Only", PersonRole.Writer), ("Horror Gore", PersonRole.Editor) })
        {
            var metadata = await data.UnitOfWork.DataContext.SeriesMetadata.SingleAsync(m => m.Series.Name == name);
            data.UnitOfWork.DataContext.SeriesMetadataPeople.Add(new SeriesMetadataPeople { SeriesMetadataId = metadata.Id, PersonId = ann.Id, Role = role });
        }
        await data.UnitOfWork.CommitAsync();

        var anyRole = await RunFilter(data, data.ReaderId, Request(FilterCombination.And,
            Rule(SeriesFilterField.People, FilterComparison.Contains, ann.Id)));
        var writer = await RunFilter(data, data.ReaderId, Request(FilterCombination.And,
            Rule(SeriesFilterField.Writers, FilterComparison.Contains, ann.Id)));

        Assert.Equal(["Horror Gore", "Horror Only"], anyRole);
        Assert.Equal(["Horror Only"], writer);
    }

    [Fact]
    public async Task V3_ChapterCount_CountsSpecials()
    {
        var (unitOfWork, context, _) = await CreateDatabase();
        var library = new LibraryBuilder("Books")
            .WithSeries(new SeriesBuilder("Standalone")
                .WithVolume(new VolumeBuilder(ParserConstants.SpecialVolume).WithChapter(new ChapterBuilder("Book").WithIsSpecial(true).Build()).Build())
                .Build())
            .WithSeries(new SeriesBuilder("Book And Special")
                .WithVolume(new VolumeBuilder("1").WithChapter(new ChapterBuilder(ParserConstants.DefaultChapter).Build()).Build())
                .WithVolume(new VolumeBuilder(ParserConstants.SpecialVolume).WithChapter(new ChapterBuilder("Extra").WithIsSpecial(true).Build()).Build())
                .Build())
            .Build();
        context.Library.Add(library);
        context.AppUser.Add(new AppUserBuilder("reader", "reader@example.com").WithLibrary(library).Build());
        await context.SaveChangesAsync();

        var result = await unitOfWork.SeriesRepository.GetSeriesDtoForFilterAsync(context.AppUser.Single().Id, new UserParams(),
            Request(FilterCombination.And, Rule(SeriesFilterField.ChapterCount, FilterComparison.Equal, 1)));

        Assert.Equal("Standalone", Assert.Single(result).Name);
    }

    [Theory]
    [InlineData(SeriesFilterField.DateAdded, FilterComparison.IsInLast, "30", "Edge, Today")]
    [InlineData(SeriesFilterField.DateAdded, FilterComparison.IsNotInLast, "30", "Never, Old")]
    [InlineData(SeriesFilterField.LastChapterAdded, FilterComparison.IsInLast, "30", "Edge, Today")]
    [InlineData(SeriesFilterField.LastChapterAdded, FilterComparison.IsNotInLast, "30", "Old")]
    [InlineData(SeriesFilterField.LastChapterAdded, FilterComparison.IsEmpty, "", "Never")]
    [InlineData(SeriesFilterField.LastChapterAdded, FilterComparison.IsNotEmpty, "", "Edge, Old, Today")]
    [InlineData(SeriesFilterField.Missing, FilterComparison.Contains, "series.lastChapterAdded", "Never")]
    [InlineData(SeriesFilterField.Pages, FilterComparison.Equal, "0", "Never")]
    [InlineData(SeriesFilterField.Pages, FilterComparison.GreaterThanEqual, "300", "Edge, Today")]
    public async Task V3_DatesAndPages(SeriesFilterField field, FilterComparison comparison, string value, string expected)
    {
        var (unitOfWork, context, _) = await CreateDatabase();
        var today = DateTime.Today;
        var rows = new (string Name, DateTime Created, DateTime LastChapterAdded, int Pages)[]
        {
            ("Today", today.AddMinutes(1), today.AddMinutes(1), 900),
            ("Edge", today.AddDays(-30), today.AddDays(-30), 300),
            ("Old", today.AddDays(-30).AddMinutes(-1), today.AddDays(-30).AddMinutes(-1), 299),
            ("Never", today.AddDays(-100), DateTime.MinValue, 0),
        };
        var library = new LibraryBuilder("L").Build();
        library.Series = [.. rows.Select(row => new SeriesBuilder(row.Name).Build())];
        context.Library.Add(library);
        context.AppUser.Add(new AppUserBuilder("reader", "reader@example.com").WithLibrary(library).Build());
        await context.SaveChangesAsync();
        // Saving stamps the dates with today
        foreach (var row in rows)
        {
            await context.Series.Where(s => s.Name == row.Name).ExecuteUpdateAsync(set => set
                .SetProperty(s => s.Created, row.Created)
                .SetProperty(s => s.LastChapterAdded, row.LastChapterAdded)
                .SetProperty(s => s.Pages, row.Pages));
        }

        var result = await unitOfWork.SeriesRepository.GetSeriesDtoForFilterAsync(context.AppUser.Single().Id, new UserParams(),
            Request(FilterCombination.And, Rule(field, comparison, value)));

        Assert.Equal(expected, string.Join(", ", result.Select(s => s.Name).Order()));
    }

    [Theory]
    [InlineData("2024-01-01")]
    [InlineData("9999999")]
    public async Task V3_InLast_BadDays_IsRejected(string days)
    {
        var data = await Setup();

        var ex = await Assert.ThrowsAsync<KavitaException>(() => RunFilter(data, data.ReaderId,
            Request(FilterCombination.And, Rule(SeriesFilterField.DateAdded, FilterComparison.IsInLast, days))));

        Assert.Equal("smart-filter-invalid", ex.Message);
    }

    [Fact]
    public void FieldTable_EverySeriesFilterField_HasRow()
    {
        var withoutRow = Enum.GetValues<SeriesFilterField>()
            .Where(field => field != SeriesFilterField.CollapseSeriesRelationships && !SeriesFieldTable.Rows.ContainsKey(field));

        Assert.Empty(withoutRow);
    }

    [Fact]
    public async Task FieldTable_EveryAllowedComparison_Runs()
    {
        var data = await Setup();
        var failures = new List<string>();

        foreach (var row in SeriesFieldTable.Rows.Values)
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

        Assert.Empty(failures);
    }

    [Fact]
    public void FieldTable_ComparisonNotInTable_IsRejected()
    {
        var accepted = new List<string>();

        foreach (var row in SeriesFieldTable.Rows.Values)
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

    [Fact]
    public async Task V3_Missing_Contains_IsAnyEmpty_MustContains_IsAllEmpty()
    {
        var data = await Setup();
        string[] noTags = ["B Horror", "B Mature Horror", "Horror Only", "Romance Want To Read"];

        Assert.Equal(noTags, await RunFilter(data, data.ReaderId,
            Request(FilterCombination.And, Rule(SeriesFilterField.Missing, FilterComparison.Contains, "series.tags,series.genres"))));
        Assert.Empty(await RunFilter(data, data.ReaderId,
            Request(FilterCombination.And, Rule(SeriesFilterField.Missing, FilterComparison.MustContains, "series.tags,series.genres"))));
        Assert.Equal(noTags, await RunFilter(data, data.ReaderId,
            Request(FilterCombination.And, Rule(SeriesFilterField.Missing, FilterComparison.MustContains, "series.tags,series.summary"))));
    }

    [Theory]
    [InlineData(FilterComparison.NotContains, "series.tags")]
    [InlineData(FilterComparison.Contains, "series.seriesName")]
    [InlineData(FilterComparison.Contains, "series.missing")]
    [InlineData(FilterComparison.Contains, "series.tags,series.banana")]
    public void V3_Missing_FieldWithoutIsEmptyOrBadComparison_IsRejected(FilterComparison comparison, string value)
    {
        var request = Request(FilterCombination.And, Rule(SeriesFilterField.Missing, comparison, value));

        var ex = Assert.Throws<KavitaException>(() => FilterV3Validator.Validate(request));
        Assert.Equal("smart-filter-invalid", ex.Message);
    }

    [Fact]
    public void V3_Missing_CountsOneTermPerField()
    {
        var everyField = string.Join(',', SeriesFieldTable.MissingOptions);
        var fits = FilterV3Validator.MaxTerms / SeriesFieldTable.MissingOptions.Count;
        FilterV3RequestDto Rules(int count) => Request(FilterCombination.Or,
            [.. Enumerable.Repeat(Rule(SeriesFilterField.Missing, FilterComparison.Contains, everyField), count)]);

        FilterV3Validator.Validate(Rules(fits));
        var ex = Assert.Throws<KavitaException>(() => FilterV3Validator.Validate(Rules(fits + 1)));
        Assert.Equal("smart-filter-too-large", ex.Message);
    }

    [Fact]
    public async Task V3_CommunityRating_AveragesEveryUsersGivenRating()
    {
        var data = await Setup();
        Task<List<string>> Run(FilterComparison comparison, string value) =>
            RunFilter(data, data.ReaderId, Request(FilterCombination.And, Rule(SeriesFilterField.CommunityRating, comparison, value)));

        Assert.Equal(["Romance Want To Read"], await Run(FilterComparison.Equal, "4.5"));
        Assert.Equal(["Horror Only", "Romance Want To Read"], await Run(FilterComparison.GreaterThan, "1"));
        Assert.Equal(["Horror Only", "Romance Want To Read"], await Run(FilterComparison.IsNotEmpty, ""));
        Assert.Equal(["B Horror", "B Mature Horror", "Horror Gore", "Horror Want To Read"], await Run(FilterComparison.IsEmpty, ""));
        Assert.DoesNotContain("Horror Gore", await Run(FilterComparison.LessThan, "5"));
    }

    [Fact]
    public async Task V3_AdminOnlyFieldOrSort_NonAdmin_IsRejected()
    {
        var data = await Setup();
        var byField = Request(FilterCombination.And, Rule(SeriesFilterField.MatchFailed, FilterComparison.Equal, "true"));
        var bySort = Request(FilterCombination.And);
        bySort.Filter.Sort = SeriesFieldKeys.Sort(SeriesSortField.MetadataExpires);

        foreach (var request in new[] { byField, bySort })
        {
            var ex = await Assert.ThrowsAsync<KavitaException>(() => RunFilter(data, data.ReaderId, request));
            Assert.Equal("smart-filter-invalid", ex.Message);
            await RunFilter(data, data.AdminId, request);
        }
    }

    [Fact]
    public async Task V3_Sort_TiesAreOrderedBySortName()
    {
        var data = await Setup();
        var request = Request(FilterCombination.And);
        request.Filter.Sort = SeriesFieldKeys.Sort(SeriesSortField.ReleaseYear, isAscending: false);

        var result = await data.UnitOfWork.SeriesRepository.GetSeriesDtoForFilterAsync(data.ReaderId, new UserParams(), request);

        var names = result.Select(s => s.Name).ToList();
        Assert.Equal(names.Order(StringComparer.OrdinalIgnoreCase), names);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task JumpKeys_StartIndex_PointsAtTheFirstRowOfThatKey(bool isAscending)
    {
        var (unitOfWork, userId) = await SetupTitles("100 Bullets", "[Oshi no Ko]", "Batman", "berserk", "Zot", "élan", "Élan", "Ñandu", "~Title~", "【Title】");
        var request = Request(FilterCombination.And);
        request.Filter.Sort = SeriesFieldKeys.Sort(SeriesSortField.SortName, isAscending);

        var names = (await unitOfWork.SeriesRepository.GetSeriesDtoForFilterAsync(userId, new UserParams(), request)).Select(s => s.Name).ToList();
        var keys = await unitOfWork.SeriesRepository.GetFilterJumpKeysAsync(userId, request);

        Assert.Equal(["#", "B", "Z", "É", "Ñ"], keys.Select(k => k.Key).Order(StringComparer.Ordinal));
        Assert.All(keys, key =>
        {
            Assert.Equal(names.FindIndex(n => KeyOf(n) == key.Key), key.StartIndex);
            Assert.Equal(names.Count(n => KeyOf(n) == key.Key), key.Size);
        });

        static string KeyOf(string name) => char.IsLetter(name[0]) ? name[..1].ToUpperInvariant() : "#";
    }

    [Fact]
    public async Task RandomSort_WithASeed_PagesDoNotOverlap()
    {
        var titles = Enumerable.Range(1, 60).Select(i => $"Series {i:00}").ToArray();
        var (unitOfWork, userId) = await SetupTitles(titles);
        var request = Request(FilterCombination.And);
        request.Filter.Sort = SeriesFieldKeys.Sort(SeriesSortField.Random, isAscending: true);

        async Task<List<string>> Run(int seed)
        {
            var names = new List<string>();
            foreach (var page in new[] { 1, 2, 3 })
            {
                var result = await unitOfWork.SeriesRepository.GetSeriesDtoForFilterAsync(userId,
                    new UserParams { PageNumber = page, PageSize = 20 }, request with { Seed = seed });
                names.AddRange(result.Select(s => s.Name));
            }

            return names;
        }

        // 0 and 1 also check that small seeds still shuffle
        var first = await Run(0);
        var second = await Run(1);

        Assert.Equal(titles, first.Order());
        Assert.Equal(first, await Run(0));
        Assert.NotEqual(titles, first);
        Assert.NotEqual(first, second);
    }

    private async Task<TitleTestData> SetupTitles(params string[] titles)
    {
        var (unitOfWork, context, _) = await CreateDatabase();

        var library = new LibraryBuilder("A").Build();
        library.Series = [.. titles.Select(title => new SeriesBuilder(title).Build())];
        context.Library.Add(library);
        await context.SaveChangesAsync();

        var user = new AppUserBuilder("reader", "reader@example.com").WithLibrary(library).Build();
        context.AppUser.Add(user);
        await context.SaveChangesAsync();

        return new TitleTestData(unitOfWork, user.Id);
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

    [Theory]
    [InlineData("series.banana", "1")]
    [InlineData("series.collapseSeriesRelationships", "true")]
    [InlineData("series.genres", "abc")]
    public async Task V3_UnknownFieldOrBadValue_IsRejected(string field, string value)
    {
        var data = await Setup();
        var request = Request(FilterCombination.And, new FilterRuleDto { Field = field, Comparison = FilterComparison.Contains, Value = value });

        var ex = await Assert.ThrowsAsync<KavitaException>(() => RunFilter(data, data.ReaderId, request));
        Assert.Equal("smart-filter-invalid", ex.Message);
    }

    private sealed record TitleTestData(IUnitOfWork UnitOfWork, int UserId);

    private sealed record FilterTestData(
        IUnitOfWork UnitOfWork,
        int ReaderId,
        int TeenId,
        int AdminId,
        int LibAId,
        int LibBId,
        int HorrorId,
        int RomanceId,
        int GoreId,
        int TeensPrivateCollectionId);
}
