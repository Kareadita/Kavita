using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Kavita.API.Database;
using Kavita.Common.Helpers;
using Kavita.Database.Extensions.Filters.v3;
using Kavita.Models.Builders;
using Kavita.Models.DTOs.Filtering.v2;
using Kavita.Models.DTOs.Filtering.v2.FilterFields;
using Kavita.Models.DTOs.Filtering.v2.Requests;
using Kavita.Models.DTOs.Filtering.v2.SortFields;
using Kavita.Models.DTOs.Filtering.v3;
using Kavita.Models.Entities.Enums;
using Kavita.Services.Builders;
using Kavita.Services.Helpers.SmartFilter;
using Xunit;
using Xunit.Abstractions;

namespace Kavita.Database.Tests.Repositories;

public class PersonRepositoryFilterTests(ITestOutputHelper outputHelper) : AbstractDbTest(outputHelper)
{
    private async Task<PersonTestData> Setup()
    {
        var (unitOfWork, context, _) = await CreateDatabase();

        var tom = new PersonBuilder("Tom King").Build();
        var ann = new PersonBuilder("Ann Nocenti").Build();
        var mature = new PersonBuilder("Mature Only").Build();
        var hidden = new PersonBuilder("Hidden Only").Build();

        var libA = new LibraryBuilder("A")
            .WithSeries(new SeriesBuilder("Batman")
                .WithMetadata(new SeriesMetadataBuilder().WithAgeRating(AgeRating.Teen).WithPerson(tom, PersonRole.Writer).Build())
                .WithVolume(new VolumeBuilder("1")
                    .WithChapter(new ChapterBuilder("1").WithPerson(ann, PersonRole.Writer).WithPerson(ann, PersonRole.Colorist).Build())
                    .WithChapter(new ChapterBuilder("2").WithPerson(ann, PersonRole.Writer).Build())
                    .Build())
                .Build())
            .WithSeries(new SeriesBuilder("Mature Series")
                .WithMetadata(new SeriesMetadataBuilder().WithAgeRating(AgeRating.Mature17Plus).WithPerson(tom, PersonRole.Writer).Build())
                .WithVolume(new VolumeBuilder("1")
                    .WithChapter(new ChapterBuilder("1").WithPerson(mature, PersonRole.Writer).Build())
                    .Build())
                .Build())
            .Build();

        var libB = new LibraryBuilder("B")
            .WithSeries(new SeriesBuilder("Hidden Series")
                .WithVolume(new VolumeBuilder("1")
                    .WithChapter(new ChapterBuilder("1").WithPerson(hidden, PersonRole.Writer).Build())
                    .Build())
                .Build())
            .Build();

        context.Library.AddRange(libA, libB);
        await context.SaveChangesAsync();

        var reader = new AppUserBuilder("reader", "reader@example.com").WithLibrary(libA).Build();
        var teen = new AppUserBuilder("teen", "teen@example.com").WithLibrary(libA).Build();
        teen.AgeRestriction = AgeRating.Teen;
        teen.AgeRestrictionIncludeUnknowns = true;
        var both = new AppUserBuilder("both", "both@example.com").WithLibrary(libA).WithLibrary(libB).Build();
        context.AppUser.AddRange(reader, teen, both);
        await context.SaveChangesAsync();

        return new PersonTestData(unitOfWork, reader.Id, teen.Id, both.Id, libA.Id, libB.Id);
    }

    private static async Task<List<string>> RunV2(PersonTestData data, int userId, FilterCombination combination,
        params PersonFilterStatementDto[] statements)
    {
        var filter = new PersonFilterDto { Combination = combination, Statements = [.. statements] };
        return await RunFilter(data, userId, new FilterV3RequestDto { Filter = FilterV2ToV3Converter.Convert(filter) });
    }

    private static async Task<List<string>> RunFilter(PersonTestData data, int userId, FilterV3RequestDto request)
    {
        var result = await data.UnitOfWork.PersonRepository.GetBrowsePersonDtos(userId, request, new UserParams());

        return result.Select(p => p.Name).Order().ToList();
    }

    private static PersonFilterStatementDto Statement(PersonFilterField field, FilterComparison comparison, object value)
    {
        return new PersonFilterStatementDto { Field = field, Comparison = comparison, Value = value.ToString()! };
    }

    [Fact]
    public async Task V2_NoStatements_HiddenLibraryPersonNotReturned()
    {
        var data = await Setup();

        Assert.Equal(["Ann Nocenti", "Mature Only", "Tom King"], await RunV2(data, data.ReaderId, FilterCombination.And));
    }

    [Fact]
    public async Task V2_AgeRestrictedUser_DoesNotSeeMatureOnlyPerson()
    {
        var data = await Setup();

        Assert.Equal(["Ann Nocenti", "Tom King"], await RunV2(data, data.TeenId, FilterCombination.And));
    }

    [Fact]
    public async Task V2_Or_NameOrRole_ReturnsEither()
    {
        var data = await Setup();

        var names = await RunV2(data, data.ReaderId, FilterCombination.Or,
            Statement(PersonFilterField.Name, FilterComparison.Matches, "Tom"),
            Statement(PersonFilterField.Role, FilterComparison.Contains, (int) PersonRole.Colorist));

        Assert.Equal(["Ann Nocenti", "Tom King"], names);
    }

    [Fact]
    public async Task V2_And_RoleAndChapterCount_ReturnsBoth()
    {
        var data = await Setup();

        var names = await RunV2(data, data.ReaderId, FilterCombination.And,
            Statement(PersonFilterField.Role, FilterComparison.Contains, (int) PersonRole.Writer),
            Statement(PersonFilterField.ChapterCount, FilterComparison.GreaterThan, 1));

        Assert.Equal(["Ann Nocenti"], names);
    }

    [Fact]
    public async Task V3_SeriesCount_CountsOnlySeriesTheUserCanSee()
    {
        var data = await Setup();
        var request = PersonRequest(PersonFieldKeys.Rule(PersonFilterField.SeriesCount, FilterComparison.GreaterThan, "1"));

        Assert.Equal(["Tom King"], await RunFilter(data, data.ReaderId, request));
        Assert.Empty(await RunFilter(data, data.TeenId, request));

        var teenCard = await data.UnitOfWork.PersonRepository.GetBrowsePersonDtos(data.TeenId,
            new FilterV3RequestDto { Filter = new FilterV3Dto { Entity = FilterEntityType.Person } }, new UserParams());
        Assert.Equal(1, teenCard.Single(p => p.Name == "Tom King").SeriesCount);
    }

    [Fact]
    public async Task V3_Library_CountsSeriesCredits()
    {
        var data = await Setup();

        var names = await RunFilter(data, data.ReaderId, PersonRequest(
            PersonFieldKeys.Rule(PersonFilterField.Library, FilterComparison.Contains, data.LibAId.ToString())));

        Assert.Contains("Tom King", names);
    }

    [Fact]
    public async Task V3_Library_MustContainsMeansCreditedInEveryLibrary()
    {
        var data = await Setup();

        var names = await RunFilter(data, data.BothId, PersonRequest(
            PersonFieldKeys.Rule(PersonFilterField.Library, FilterComparison.MustContains, $"{data.LibAId},{data.LibBId}")));

        Assert.Empty(names);
    }

    /// <summary>
    /// Each key is written as "title size name", with the name of the person the list has at the key's position
    /// </summary>
    [Theory]
    [InlineData(PersonSortField.Name, "A 1 Ann Nocenti, M 1 Mature Only, T 1 Tom King", "T 1 Tom King, M 1 Mature Only, A 1 Ann Nocenti")]
    [InlineData(PersonSortField.SeriesCount, "0 2 Ann Nocenti, 2 1 Tom King", "2 1 Tom King, 0 2 Ann Nocenti")]
    [InlineData(PersonSortField.ChapterCount, "0 1 Tom King, 1 1 Mature Only, 2 1 Ann Nocenti", "2 1 Ann Nocenti, 1 1 Mature Only, 0 1 Tom King")]
    public async Task JumpKeys_StartWhereTheListHasThem(PersonSortField field, string ascending, string descending)
    {
        var data = await Setup();

        Assert.Equal(ascending, await JumpKeys(data, data.ReaderId, field, true));
        Assert.Equal(descending, await JumpKeys(data, data.ReaderId, field, false));
    }

    [Fact]
    public async Task JumpKeys_CountOnlySeriesTheUserSees()
    {
        var data = await Setup();

        Assert.Equal("0 1 Ann Nocenti, 1 1 Tom King", await JumpKeys(data, data.TeenId, PersonSortField.SeriesCount, true));
    }

    [Fact]
    public async Task JumpKeys_KnowEverySort()
    {
        var data = await Setup();

        foreach (var field in Enum.GetValues<PersonSortField>())
        {
            await JumpKeys(data, data.ReaderId, field, true);
        }
    }

    private static async Task<string> JumpKeys(PersonTestData data, int userId, PersonSortField field, bool isAscending)
    {
        var request = PersonRequest();
        request.Filter.Sort = PersonFieldKeys.Sort(field, isAscending);
        var keys = await data.UnitOfWork.PersonRepository.GetFilterJumpKeysAsync(userId, request);
        var rows = await data.UnitOfWork.PersonRepository.GetBrowsePersonDtos(userId, request, new UserParams());

        return string.Join(", ", keys.Select(k => $"{k.Title} {k.Size} {rows[k.StartIndex].Name}"));
    }

    private static FilterV3RequestDto PersonRequest(params FilterNodeDto[] rules) => new()
    {
        Filter = new FilterV3Dto
        {
            Entity = FilterEntityType.Person,
            Root = new FilterGroupDto { Op = FilterCombination.And, Children = [.. rules] },
        },
    };

    private sealed record PersonTestData(IUnitOfWork UnitOfWork, int ReaderId, int TeenId, int BothId, int LibAId, int LibBId);
}
