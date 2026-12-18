using Kavita.Common;
using Kavita.Database.Tests;
using Kavita.Models.Builders;
using Kavita.Models.DTOs.Filtering.v3;
using Kavita.Models.Entities;
using Kavita.Models.Entities.Enums;
using Kavita.Models.Entities.Person;
using Kavita.Models.Entities.User;
using Xunit.Abstractions;

namespace Kavita.Services.Tests;

public class FilterOptionServiceTests(ITestOutputHelper testOutputHelper) : AbstractDbTest(testOutputHelper)
{
    /// <summary>
    /// Visible: "Tom King" writes the Teen series in lib1. Hidden: "Tom Taylor" writes only in lib0, which the reader cannot
    /// see, and colors in lib1. "Tom Adult" writes only the Mature series in lib1, hidden from the teen user
    /// </summary>
    private async Task<OptionTestData> Setup()
    {
        var (unitOfWork, context, _) = await CreateDatabase();

        var king = new PersonBuilder("Tom King").Build();
        var taylor = new PersonBuilder("Tom Taylor").Build();
        var adult = new PersonBuilder("Tom Adult").Build();
        context.Person.AddRange(king, taylor, adult);
        await context.SaveChangesAsync();

        var horror = new GenreBuilder("Horror").Build();
        var hiddenGenre = new GenreBuilder("Hidden Genre").Build();

        var lib0 = new LibraryBuilder("lib0")
            .WithSeries(new SeriesBuilder("Hidden Series")
                .WithMetadata(new SeriesMetadataBuilder().WithPerson(taylor, PersonRole.Writer).WithGenres([hiddenGenre]).WithLanguage("ko").Build())
                .Build())
            .Build();
        var lib1 = new LibraryBuilder("lib1")
            .WithSeries(new SeriesBuilder("Teen Series")
                .WithMetadata(new SeriesMetadataBuilder()
                    .WithPerson(king, PersonRole.Writer).WithPerson(taylor, PersonRole.Colorist)
                    .WithGenres([horror]).WithAgeRating(AgeRating.Teen).WithLanguage("ja").Build())
                .Build())
            .WithSeries(new SeriesBuilder("Mature Series")
                .WithMetadata(new SeriesMetadataBuilder().WithPerson(adult, PersonRole.Writer).WithAgeRating(AgeRating.Mature17Plus).Build())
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

        return new OptionTestData(new FilterOptionService(unitOfWork), reader.Id, teen.Id, king.Id, taylor.Id, adult.Id, hiddenGenre.Id);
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
    public async Task Options_FieldWithoutSearchSource_IsRejected(string field)
    {
        var data = await Setup();

        var ex = await Assert.ThrowsAsync<KavitaException>(() => Labels(data, data.ReaderId, field));
        Assert.Equal("smart-filter-invalid", ex.Message);
    }

    private sealed record OptionTestData(FilterOptionService Service, int ReaderId, int TeenId, int KingId, int TaylorId, int AdultId, int HiddenGenreId);
}
