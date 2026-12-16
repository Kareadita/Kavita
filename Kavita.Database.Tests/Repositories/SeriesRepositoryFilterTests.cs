using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Kavita.API.Database;
using Kavita.Common.Helpers;
using Kavita.Models.Builders;
using Kavita.Models.DTOs.Filtering.v2;
using Kavita.Models.DTOs.Filtering.v2.FilterFields;
using Kavita.Models.DTOs.Filtering.v2.Requests;
using Kavita.Models.Entities;
using Kavita.Models.Entities.Enums;
using Kavita.Models.Entities.User;
using Kavita.Services.Builders;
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

        return new FilterTestData(unitOfWork, reader.Id, teen.Id, libA.Id, libB.Id, horror.Id, romance.Id, gore.Id);
    }

    private static async Task<List<string>> RunFilter(FilterTestData data, int userId, FilterCombination combination,
        params SeriesFilterStatementDto[] statements)
    {
        var filter = new SeriesFilterV2Dto { Combination = combination, Statements = [.. statements] };
        var result = await data.UnitOfWork.SeriesRepository.GetSeriesDtoForLibraryIdAsync(userId, new UserParams(), filter);

        return result.Select(s => s.Name).Order().ToList();
    }

    private static SeriesFilterStatementDto Statement(SeriesFilterField field, FilterComparison comparison, object value)
    {
        return new SeriesFilterStatementDto { Field = field, Comparison = comparison, Value = value.ToString()! };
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

    private sealed record FilterTestData(
        IUnitOfWork UnitOfWork,
        int ReaderId,
        int TeenId,
        int LibAId,
        int LibBId,
        int HorrorId,
        int RomanceId,
        int GoreId);
}
