using System.Linq;
using System.Threading.Tasks;
using AutoMapper;
using Hangfire;
using Hangfire.InMemory;
using Kavita.API.Services;
using Kavita.API.Services.Scanner;
using Kavita.API.Services.SignalR;
using Kavita.API.Store;
using Kavita.Database.Tests;
using Kavita.Models.Builders;
using Kavita.Models.Constants;
using Kavita.Models.DTOs;
using Kavita.Models.Entities.Enums;
using Kavita.Server.Controllers;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using NSubstitute;
using Xunit.Abstractions;

namespace Kavita.Server.Tests.Controllers;

public class LibraryControllerTests(ITestOutputHelper outputHelper) : AbstractDbTest(outputHelper)
{
    [Fact]
    public async Task AddLibrary_AdminSavedElsewhereMeanwhile_CreatesLibraryAndSideNav()
    {
        JobStorage.Current = new InMemoryStorage();
        var (unitOfWork, context, mapper) = await CreateDatabase();
        var admin = new AppUserBuilder("admin", "admin@scrubbed.invalid").Build();
        context.AppUser.Add(admin);
        await context.SaveChangesAsync();
        await AddUserWithRole(context, admin.Id, PolicyConstants.AdminRole);

        // A token refresh in another tab saves the admin row while this request holds it
        await context.Database.ExecuteSqlRawAsync("UPDATE AspNetUsers SET RowVersion = RowVersion + 2 WHERE Id = {0}", admin.Id);

        var result = await CreateController(unitOfWork, mapper, admin.Id).AddLibrary(new UpdateLibraryDto
        {
            Name = "New Library",
            Type = LibraryType.Manga,
            MetadataProvider = MetadataProvider.Mangabaka,
            Folders = ["/new-library"],
            FolderWatchMode = FolderWatchMode.Off,
            FileGroupTypes = [],
            ExcludePatterns = [],
        });

        Assert.IsType<OkObjectResult>(result.Result);
        var libraryId = await context.Library.Where(l => l.Name == "New Library").Select(l => l.Id).SingleAsync();
        Assert.True(await context.AppUserSideNavStream.AnyAsync(s => s.AppUserId == admin.Id && s.LibraryId == libraryId));
    }

    [Fact]
    public async Task GetEmptyState_NonAdmin_GetsNoLibraryDetails()
    {
        var (unitOfWork, context, mapper) = await CreateDatabase();
        var library = new LibraryBuilder("My Books", LibraryType.Book)
            .WithFolderPath(new FolderPathBuilder(Root + "books/").Build())
            .Build();
        library.ScanInfo = library.ScanInfo.WithOutcome(ScanOutcome.RootMissing);
        var user = new AppUserBuilder("mila", "mila@scrubbed.invalid").Build();
        user.Libraries.Add(library);
        context.AppUser.Add(user);
        await context.SaveChangesAsync();

        var result = await CreateController(unitOfWork, mapper, user.Id).GetEmptyState();

        var emptyState = Assert.IsType<LibraryEmptyStateDto>(Assert.IsType<OkObjectResult>(result.Result).Value);
        Assert.False(emptyState.HasSeries);
        Assert.Empty(emptyState.Libraries);
    }

    private static LibraryController CreateController(Kavita.API.Database.IUnitOfWork unitOfWork, IMapper mapper, int userId)
    {
        var userContext = Substitute.For<IUserContext>();
        userContext.GetUserIdOrThrow().Returns(userId);
        userContext.GetUserId().Returns(userId);

        var localization = Substitute.For<ILocalizationService>();
        localization.TranslateAsync(Arg.Any<int>(), Arg.Any<string>(), Arg.Any<object[]>()).Returns(ci => ci.ArgAt<string>(1));

        return new LibraryController(Substitute.For<IDirectoryService>(), Substitute.For<ILogger<LibraryController>>(), mapper,
            Substitute.For<ITaskScheduler>(), unitOfWork, Substitute.For<IEventHub>(), Substitute.For<IFolderWatchService>(),
            Substitute.For<IFilterService>(), localization)
        {
            ControllerContext = new ControllerContext
            {
                HttpContext = new DefaultHttpContext
                {
                    RequestServices = new ServiceCollection().AddSingleton(userContext).BuildServiceProvider(),
                },
            },
        };
    }
}
