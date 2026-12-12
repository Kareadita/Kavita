using Kavita.API.Database;
using Kavita.API.Services;
using Kavita.API.Services.SignalR;
using Kavita.Common;
using Kavita.Database.Tests;
using Kavita.Models.Builders;
using Kavita.Models;
using Kavita.Models.DTOs.SideNav;
using Kavita.Models.Entities.User;
using Microsoft.Extensions.Logging;
using NSubstitute;
using Xunit.Abstractions;

namespace Kavita.Services.Tests;
#nullable enable

public class StreamServiceExternalSourceTests(ITestOutputHelper testOutputHelper) : AbstractDbTest(testOutputHelper)
{
    private async Task<(StreamService Service, int UserId)> Setup()
    {
        var (service, userId, _) = await SetupWithUnitOfWork();
        return (service, userId);
    }

    private async Task<(StreamService Service, int UserId, IUnitOfWork UnitOfWork)> SetupWithUnitOfWork()
    {
        var (unitOfWork, context, mapper) = await CreateDatabase();
        var user = new AppUserBuilder("reader", "reader@localhost").Build();
        user.SideNavStreams = Defaults.DefaultSideNavStreams.Select(mapper.Map<AppUserSideNavStream, AppUserSideNavStream>).ToList();
        context.AppUser.Add(user);
        await context.SaveChangesAsync();

        var service = new StreamService(unitOfWork, Substitute.For<IEventHub>(), Substitute.For<ILocalizationService>(),
            Substitute.For<ILogger<StreamService>>());
        return (service, user.Id, unitOfWork);
    }

    [Fact]
    public async Task UpdateExternalSource_RenamesItsSideNavEntry()
    {
        var (service, userId, unitOfWork) = await SetupWithUnitOfWork();
        var source = await service.CreateExternalSource(userId, new ExternalSourceDto { Id = 0, Name = "Friend's Server", Host = "http://friend.example", ApiKey = "" });
        await service.CreateSideNavStreamFromExternalSource(userId, source.Id);

        await service.UpdateExternalSource(userId, new ExternalSourceDto { Id = source.Id, Name = "Joe's Kavita", Host = "http://friend.example", ApiKey = "" });

        var stream = Assert.Single(await unitOfWork.UserRepository.GetSideNavStreamWithExternalSource(source.Id));
        Assert.Equal("Joe's Kavita", stream.Name);
    }

    [Theory]
    [InlineData("Other", "http://friend.example")]
    [InlineData("Other", "http://FRIEND.EXAMPLE/")]
    [InlineData("friend's server", "http://elsewhere.example")]
    public async Task CreateExternalSource_SameHostOrName_Throws(string name, string host)
    {
        var (service, userId) = await Setup();
        await service.CreateExternalSource(userId, new ExternalSourceDto { Id = 0, Name = "Friend's Server", Host = "http://friend.example/", ApiKey = "" });

        var ex = await Assert.ThrowsAsync<KavitaException>(() =>
            service.CreateExternalSource(userId, new ExternalSourceDto { Id = 0, Name = name, Host = host, ApiKey = "other-key" }));
        Assert.Equal("external-source-already-exists", ex.Message);
    }

    [Fact]
    public async Task UpdateExternalSource_ToAnotherSourcesHost_Throws()
    {
        var (service, userId) = await Setup();
        await service.CreateExternalSource(userId, new ExternalSourceDto { Id = 0, Name = "A", Host = "http://a.example", ApiKey = "" });
        var b = await service.CreateExternalSource(userId, new ExternalSourceDto { Id = 0, Name = "B", Host = "http://b.example", ApiKey = "" });

        var ex = await Assert.ThrowsAsync<KavitaException>(() =>
            service.UpdateExternalSource(userId, new ExternalSourceDto { Id = b.Id, Name = "B", Host = "http://a.example", ApiKey = "" }));
        Assert.Equal("external-source-already-exists", ex.Message);
    }

    [Fact]
    public async Task UpdateExternalSource_KeepingItsOwnHostAndName_Saves()
    {
        var (service, userId) = await Setup();
        var a = await service.CreateExternalSource(userId, new ExternalSourceDto { Id = 0, Name = "A", Host = "http://a.example", ApiKey = "" });

        var updated = await service.UpdateExternalSource(userId, new ExternalSourceDto { Id = a.Id, Name = "A", Host = "http://a.example", ApiKey = "new-key" });

        Assert.Equal("new-key", updated.ApiKey);
    }
}
