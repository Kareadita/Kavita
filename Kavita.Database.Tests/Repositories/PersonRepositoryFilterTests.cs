using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Kavita.API.Database;
using Kavita.Common.Helpers;
using Kavita.Models.Builders;
using Kavita.Models.DTOs.Filtering.v2;
using Kavita.Models.DTOs.Filtering.v2.FilterFields;
using Kavita.Models.DTOs.Filtering.v2.Requests;
using Kavita.Models.Entities.Enums;
using Kavita.Services.Builders;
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
                .WithMetadata(new SeriesMetadataBuilder().WithAgeRating(AgeRating.Mature17Plus).Build())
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
        context.AppUser.AddRange(reader, teen);
        await context.SaveChangesAsync();

        return new PersonTestData(unitOfWork, reader.Id, teen.Id);
    }

    private static async Task<List<string>> RunV2(PersonTestData data, int userId, FilterCombination combination,
        params PersonFilterStatementDto[] statements)
    {
        var filter = new PersonFilterDto { Combination = combination, Statements = [.. statements] };
        var result = await data.UnitOfWork.PersonRepository.GetBrowsePersonDtos(userId, filter, new UserParams());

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

    private sealed record PersonTestData(IUnitOfWork UnitOfWork, int ReaderId, int TeenId);
}
