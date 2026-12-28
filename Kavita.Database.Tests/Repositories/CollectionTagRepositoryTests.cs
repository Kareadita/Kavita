using System.Linq;
using System.Threading.Tasks;
using Kavita.API.Database;
using Kavita.Models.Builders;
using Kavita.Models.DTOs.Collection;
using Kavita.Models.Entities.Enums;
using Kavita.Models.Entities.User;
using Xunit;
using Xunit.Abstractions;

namespace Kavita.Database.Tests.Repositories;

public class CollectionTagRepositoryTests(ITestOutputHelper outputHelper) : AbstractDbTest(outputHelper)
{
    /// <summary>
    /// "Alpha" and "beta" have one series in the open library, "Gamma" two, and "beta" two more in the hidden library
    /// </summary>
    private async Task<(IUnitOfWork, AppUser FullAccess, AppUser RestrictedAccess)> Setup()
    {
        var (unitOfWork, context, _) = await CreateDatabase();

        var open = new LibraryBuilder("open")
            .WithSeries(new SeriesBuilder("open one").Build())
            .WithSeries(new SeriesBuilder("open two").Build())
            .Build();
        var hidden = new LibraryBuilder("hidden")
            .WithSeries(new SeriesBuilder("hidden one").Build())
            .WithSeries(new SeriesBuilder("hidden two").Build())
            .Build();

        var fullAccess = new AppUserBuilder("amelia", "amelia@example.com").WithLibrary(open).WithLibrary(hidden).Build();
        var restrictedAccess = new AppUserBuilder("mila", "mila@example.com").WithLibrary(open).Build();

        var openSeries = open.Series.ToList();
        fullAccess.Collections = [];
        fullAccess.Collections.Add(new AppUserCollectionBuilder("Alpha", true).WithItem(openSeries[0]).Build());
        fullAccess.Collections.Add(new AppUserCollectionBuilder("beta", true).WithSource(ScrobbleProvider.Mal)
            .WithItem(openSeries[0]).WithItem(hidden.Series.First()).WithItem(hidden.Series.Last()).Build());
        fullAccess.Collections.Add(new AppUserCollectionBuilder("Gamma", true).WithItem(openSeries[0]).WithItem(openSeries[1]).Build());

        context.AppUser.AddRange(fullAccess, restrictedAccess);
        await context.SaveChangesAsync();
        context.ChangeTracker.Clear();

        return (unitOfWork, fullAccess, restrictedAccess);
    }

    [Theory]
    [InlineData(CollectionSort.Name, true, "Alpha 1,beta 1,Gamma 2")]
    [InlineData(CollectionSort.Name, false, "Gamma 2,beta 1,Alpha 1")]
    [InlineData(CollectionSort.SeriesCount, true, "Alpha 1,beta 1,Gamma 2")]
    [InlineData(CollectionSort.SeriesCount, false, "Gamma 2,Alpha 1,beta 1")]
    public async Task GetCollectionDtos_CountsAndSortsByVisibleSeriesOnly(CollectionSort sortBy, bool isAscending, string expected)
    {
        var (unitOfWork, _, restrictedAccess) = await Setup();

        var result = await unitOfWork.CollectionTagRepository.GetCollectionDtosAsync(restrictedAccess.Id,
            new CollectionRequestDto {SortBy = sortBy, IsAscending = isAscending});

        Assert.Equal(expected, string.Join(",", result.Select(c => $"{c.Title} {c.ItemCount}")));
    }

    [Fact]
    public async Task EveryCollectionQuery_CountsVisibleSeriesOnly()
    {
        var (unitOfWork, fullAccess, restrictedAccess) = await Setup();
        var repository = unitOfWork.CollectionTagRepository;
        var beta = (await repository.GetCollectionDtosAsync(fullAccess.Id, new CollectionRequestDto())).Single(c => c.Title == "beta");
        Assert.Equal(3, beta.ItemCount);
        var visibleSeriesId = restrictedAccess.Libraries.Single().Series.First().Id;

        Assert.Equal(1, (await repository.GetCollectionDtoAsync(beta.Id, restrictedAccess.Id))!.ItemCount);
        Assert.Contains(await repository.GetCollectionDtosBySeriesAsync(restrictedAccess.Id, visibleSeriesId, true), c => c.Id == beta.Id && c.ItemCount == 1);
        Assert.Equal(1, (await repository.GetCollectionDtosPagedAsync(restrictedAccess.Id, new(), true)).Single(c => c.Id == beta.Id).ItemCount);
    }

    [Theory]
    [InlineData(null, "Alpha,beta,Gamma")]
    [InlineData(true, "beta")]
    [InlineData(false, "Alpha,Gamma")]
    public async Task GetCollectionDtos_FiltersBySmart(bool? isSmart, string expected)
    {
        var (unitOfWork, fullAccess, _) = await Setup();

        var result = await unitOfWork.CollectionTagRepository.GetCollectionDtosAsync(fullAccess.Id, new CollectionRequestDto {IsSmart = isSmart});

        Assert.Equal(expected, string.Join(",", result.Select(c => c.Title)));
    }
}
