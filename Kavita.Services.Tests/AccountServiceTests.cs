using AutoMapper;
using Kavita.API.Database;
using Kavita.API.Repositories;
using Kavita.API.Services;
using Kavita.API.Services.Scanner;
using Kavita.API.Services.Plus;
using Kavita.Common;
using Kavita.Common.Helpers;
using Kavita.Database;
using Kavita.Database.Tests;
using Kavita.Models;
using Kavita.Models.Builders;
using Kavita.Models.Constants;
using Kavita.Models.Entities;
using Kavita.Models.Entities.Enums;
using Kavita.Models.Entities.Enums.User;
using Kavita.Models.Entities.User;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using NSubstitute;
using Xunit.Abstractions;

namespace Kavita.Services.Tests;

public class AccountServiceTests(ITestOutputHelper outputHelper): AbstractDbTest(outputHelper)
{

    [Theory]
    [InlineData("admin", true)]
    [InlineData("^^$SomeBadChars", false)]
    [InlineData("Lisa2003", true)]
    [InlineData("Kraft Lawrance", false)]
    public async Task ValidateUsername_Regex(string username, bool valid)
    {
        var (unitOfWork, context, mapper) = await CreateDatabase();
        var (_, accountService, _, _) = await Setup(unitOfWork, context, mapper);

        Assert.Equal(valid, !(await accountService.ValidateUsername(username)).Any());
    }

    [Fact]
    public async Task ChangeIdentityProvider_Throws_WhenDefaultAdminUser()
    {
        var (unitOfWork, context, mapper) = await CreateDatabase();
        var (_, accountService, _, _) = await Setup(unitOfWork, context, mapper);

        var defaultAdmin = await unitOfWork.UserRepository.GetDefaultAdminUser();

        await Assert.ThrowsAsync<KavitaException>(() =>
            accountService.ChangeIdentityProvider(defaultAdmin.Id, defaultAdmin, IdentityProvider.OpenIdConnect));
    }

    [Fact]
    public async Task ChangeIdentityProvider_Succeeds_WhenSyncUserSettingsIsFalse()
    {
        var (unitOfWork, context, mapper) = await CreateDatabase();
        var (user, accountService, _, _) = await Setup(unitOfWork, context, mapper);

        var result = await accountService.ChangeIdentityProvider(user.Id, user, IdentityProvider.Kavita);

        Assert.False(result);

        var updated = await unitOfWork.UserRepository.GetUserByIdAsync(user.Id);
        Assert.NotNull(updated);
        Assert.Equal(IdentityProvider.Kavita, updated.IdentityProvider);
    }

    [Fact]
    public async Task ChangeIdentityProvider_Throws_WhenUserIsOidcManaged_AndNoChange()
    {
        var (unitOfWork, context, mapper) = await CreateDatabase();
        var (user, accountService, _, settingsService) = await Setup(unitOfWork, context, mapper);

        user.IdentityProvider = IdentityProvider.OpenIdConnect;
        await unitOfWork.CommitAsync();

        var settings = await unitOfWork.SettingsRepository.GetSettingsDtoAsync();
        settings.OidcConfig.SyncUserSettings = true;
        await settingsService.UpdateSettings(settings);

        await Assert.ThrowsAsync<KavitaException>(() =>
            accountService.ChangeIdentityProvider(user.Id, user, IdentityProvider.OpenIdConnect));
    }

    [Fact]
    public async Task ChangeIdentityProvider_Succeeds_WhenSyncUserSettingsTrue_AndChangeIsAllowed()
    {
        var (unitOfWork, context, mapper) = await CreateDatabase();
        var (user, accountService, _, settingsService) = await Setup(unitOfWork, context, mapper);

        user.IdentityProvider = IdentityProvider.OpenIdConnect;
        await unitOfWork.CommitAsync();

        var settings = await unitOfWork.SettingsRepository.GetSettingsDtoAsync();
        settings.OidcConfig.SyncUserSettings = true;
        await settingsService.UpdateSettings(settings);

        var result = await accountService.ChangeIdentityProvider(user.Id, user, IdentityProvider.Kavita);

        Assert.False(result);

        var updated = await unitOfWork.UserRepository.GetUserByIdAsync(user.Id);
        Assert.NotNull(updated);
        Assert.Equal(IdentityProvider.Kavita, updated.IdentityProvider);
    }

    [Fact]
    public async Task ChangeIdentityProvider_ReturnsTrue_WhenChangedToOidc()
    {
        var (unitOfWork, context, mapper) = await CreateDatabase();
        var (user, accountService, _, settingsService) = await Setup(unitOfWork, context, mapper);

        user.IdentityProvider = IdentityProvider.Kavita;
        await unitOfWork.CommitAsync();

        var settings = await unitOfWork.SettingsRepository.GetSettingsDtoAsync();
        settings.OidcConfig.SyncUserSettings = true;
        await settingsService.UpdateSettings(settings);

        var result = await accountService.ChangeIdentityProvider(user.Id, user, IdentityProvider.OpenIdConnect);

        Assert.True(result);

        var updated = await unitOfWork.UserRepository.GetUserByIdAsync(user.Id);
        Assert.NotNull(updated);
        Assert.Equal(IdentityProvider.OpenIdConnect, updated.IdentityProvider);
    }

    [Fact]
    public async Task UpdateLibrariesForUser_GrantsAccessToAllLibraries_WhenAdmin()
    {
        var (unitOfWork, context, mapper) = await CreateDatabase();
        var (user, accountService, _, _) = await Setup(unitOfWork, context, mapper);;

        var mangaLib = new LibraryBuilder("Manga", LibraryType.Manga).Build();
        var lightNovelsLib = new LibraryBuilder("Light Novels", LibraryType.LightNovel).Build();

        unitOfWork.LibraryRepository.Add(mangaLib);
        unitOfWork.LibraryRepository.Add(lightNovelsLib);
        await unitOfWork.CommitAsync();

        var allLibs = await unitOfWork.LibraryRepository.GetLibrariesAsync();
        var maxCount = allLibs.Count();

        await accountService.UpdateLibrariesForUser(user, new List<int>(), hasAdminRole: true);
        await unitOfWork.CommitAsync();

        var userLibs = await unitOfWork.LibraryRepository.GetLibrariesForUserIdAsync(user.Id);
        Assert.Equal(maxCount, userLibs.Count());
    }

    [Fact]
    public async Task UpdateLibrariesForUser_GrantsAccessToSelectedLibraries_WhenNotAdmin()
    {
        var (unitOfWork, context, mapper) = await CreateDatabase();
        var (user, accountService, _, _) = await Setup(unitOfWork, context, mapper);;

        var mangaLib = new LibraryBuilder("Manga", LibraryType.Manga).Build();
        var lightNovelsLib = new LibraryBuilder("Light Novels", LibraryType.LightNovel).Build();

        unitOfWork.LibraryRepository.Add(mangaLib);
        unitOfWork.LibraryRepository.Add(lightNovelsLib);
        await unitOfWork.CommitAsync();

        await accountService.UpdateLibrariesForUser(user, new List<int> { mangaLib.Id }, hasAdminRole: false);
        await unitOfWork.CommitAsync();

        var userLibs = (await unitOfWork.LibraryRepository.GetLibrariesForUserIdAsync(user.Id)).ToList();
        Assert.Single(userLibs);
        Assert.Equal(mangaLib.Id, userLibs.First().Id);
    }

    [Fact]
    public async Task UpdateLibrariesForUser_RemovesAccessFromUnselectedLibraries_WhenNotAdmin()
    {
        var (unitOfWork, context, mapper) = await CreateDatabase();
        var (user, accountService, _, _) = await Setup(unitOfWork, context, mapper);;

        var mangaLib = new LibraryBuilder("Manga", LibraryType.Manga).Build();
        var lightNovelsLib = new LibraryBuilder("Light Novels", LibraryType.LightNovel).Build();

        unitOfWork.LibraryRepository.Add(mangaLib);
        unitOfWork.LibraryRepository.Add(lightNovelsLib);
        await unitOfWork.CommitAsync();

        // Grant access to both libraries
        await accountService.UpdateLibrariesForUser(user, new List<int> { mangaLib.Id, lightNovelsLib.Id }, hasAdminRole: false);
        await unitOfWork.CommitAsync();

        var userLibs = (await unitOfWork.LibraryRepository.GetLibrariesForUserIdAsync(user.Id)).ToList();
        Assert.Equal(2, userLibs.Count);

        // Now restrict access to only light novels
        await accountService.UpdateLibrariesForUser(user, new List<int> { lightNovelsLib.Id }, hasAdminRole: false);
        await unitOfWork.CommitAsync();

        userLibs = (await unitOfWork.LibraryRepository.GetLibrariesForUserIdAsync(user.Id)).ToList();
        Assert.Single(userLibs);
        Assert.Equal(lightNovelsLib.Id, userLibs.First().Id);
    }

    [Fact]
    public async Task UpdateLibrariesForUser_GrantsNoLibraries_WhenNoneSelected_AndNotAdmin()
    {
        var (unitOfWork, context, mapper) = await CreateDatabase();
        var (user, accountService, _, _) = await Setup(unitOfWork, context, mapper);;

        var mangaLib = new LibraryBuilder("Manga", LibraryType.Manga).Build();
        var lightNovelsLib = new LibraryBuilder("Light Novels", LibraryType.LightNovel).Build();

        unitOfWork.LibraryRepository.Add(mangaLib);
        unitOfWork.LibraryRepository.Add(lightNovelsLib);
        await unitOfWork.CommitAsync();

        // Initially grant access to both libraries
        await accountService.UpdateLibrariesForUser(user, new List<int> { mangaLib.Id, lightNovelsLib.Id }, hasAdminRole: false);
        await unitOfWork.CommitAsync();

        var userLibs = (await unitOfWork.LibraryRepository.GetLibrariesForUserIdAsync(user.Id)).ToList();
        Assert.Equal(2, userLibs.Count);

        // Now revoke all access by passing empty list
        await accountService.UpdateLibrariesForUser(user, new List<int>(), hasAdminRole: false);
        await unitOfWork.CommitAsync();

        userLibs = (await unitOfWork.LibraryRepository.GetLibrariesForUserIdAsync(user.Id)).ToList();
        Assert.Empty(userLibs);
    }

    // #5121
    [Fact]
    public async Task UpdateLibrariesForUser_KeepsSideNavOrderAndVisibility()
    {
        var (unitOfWork, context, mapper) = await CreateDatabase();
        var (user, accountService, _, _) = await Setup(unitOfWork, context, mapper);

        var library1 = new LibraryBuilder("Library1").Build();
        var library2 = new LibraryBuilder("Library2").Build();
        var library3 = new LibraryBuilder("Library3").Build();
        var library4 = new LibraryBuilder("Library4").Build();
        foreach (var lib in new[] { library1, library2, library3, library4 })
        {
            unitOfWork.LibraryRepository.Add(lib);
        }
        await unitOfWork.CommitAsync();

        List<int> allIds = [library1.Id, library2.Id, library3.Id, library4.Id];
        await accountService.UpdateLibrariesForUser(user, allIds, hasAdminRole: false);
        await unitOfWork.CommitAsync();

        GetStreamForLibrary(library4).Order = 0;
        GetStreamForLibrary(library1).Order = 1;
        GetStreamForLibrary(library2).Order = 2;
        GetStreamForLibrary(library3).Order = 3;
        GetStreamForLibrary(library3).Visible = false;
        await unitOfWork.CommitAsync();

        var streamIds = user.SideNavStreams.Select(s => s.Id).Order().ToList();

        // Same libraries: nothing changes
        await accountService.UpdateLibrariesForUser(user, allIds, hasAdminRole: false);
        await unitOfWork.CommitAsync();

        Assert.Equal(streamIds, user.SideNavStreams.Select(s => s.Id).Order().ToList());

        await accountService.UpdateLibrariesForUser(user, [library1.Id, library3.Id, library4.Id], hasAdminRole: false);
        await unitOfWork.CommitAsync();

        Assert.Equal([library4.Id, library1.Id, library3.Id], user.SideNavStreams.OrderBy(s => s.Order).Select(s => s.LibraryId!.Value).ToList());
        Assert.False(GetStreamForLibrary(library3).Visible);
        Assert.True(GetStreamForLibrary(library4).Visible);
        return;

        AppUserSideNavStream GetStreamForLibrary(Library lib) => user.SideNavStreams.Single(s => s.LibraryId == lib.Id);
    }

    [Fact]
    public async Task SeedUserGivesEveryDefault()
    {
        var (unitOfWork, context, mapper) = await CreateDatabase();
        var (_, accountService, _, _) = await Setup(unitOfWork, context, mapper);
        var user = new AppUserBuilder("new-user", "new-user@localhost").Build();

        accountService.SeedUser(user);

        AssertSeeded(user);
        Assert.Equal(EntityState.Detached, context.Entry(user).State);
    }

    internal static void AssertSeeded(AppUser user)
    {
        Assert.Equal(Defaults.DefaultStreams.Select(s => s.StreamType).Order(),
            user.DashboardStreams.Select(s => s.StreamType).Order());
        Assert.Equal(Defaults.DefaultSideNavStreams.Select(s => s.StreamType).Order(),
            user.SideNavStreams.Where(s => s.StreamType != SideNavStreamType.Library).Select(s => s.StreamType).Order());
        Assert.Equal(Defaults.DefaultHighlightSlots.Length, user.UserPreferences.BookReaderHighlightSlots.Count);
        Assert.Equal([AuthKeyHelper.ImageOnlyKeyName, AuthKeyHelper.OpdsKeyName],
            user.AuthKeys.Where(k => k.Provider == AuthKeyProvider.System).Select(k => k.Name).Order());
        Assert.Equal(KavitaPlusConfiguration.AllInUseScrobbleProviders.Order(), user.ScrobbleProviders.Keys.Order());
        Assert.Equal(ReadingProfileKind.Default, Assert.Single(user.ReadingProfiles).Kind);
    }



    private static async Task<(AppUser, IAccountService, UserManager<AppUser>, SettingsService)> Setup(IUnitOfWork unitOfWork, DataContext context, IMapper mapper)
    {
        var defaultAdmin = new AppUserBuilder("defaultAdmin", "defaultAdmin@localhost")
            .WithRole(PolicyConstants.AdminRole)
            .Build();
        var user = new AppUserBuilder("amelia", "amelia@localhost").Build();

        var roleStore = new RoleStore<
            AppRole,
            DataContext,
            int,
            IdentityUserRole<int>,
            IdentityRoleClaim<int>
        >(context);

        var roleManager = new RoleManager<AppRole>(
            roleStore,
            [new RoleValidator<AppRole>()],
            new UpperInvariantLookupNormalizer(),
            new IdentityErrorDescriber(),
            Substitute.For<ILogger<RoleManager<AppRole>>>());

        foreach (var role in PolicyConstants.ValidRoles)
        {
            if (!await roleManager.RoleExistsAsync(role))
            {
                await roleManager.CreateAsync(new AppRole
                {
                    Name = role,
                });
            }
        }

        var userStore = new UserStore<
            AppUser,
            AppRole,
            DataContext,
            int,
            IdentityUserClaim<int>,
            AppUserRole,
            IdentityUserLogin<int>,
            IdentityUserToken<int>,
            IdentityRoleClaim<int>
        >(context);
        var userManager = new UserManager<AppUser>(userStore,
            new OptionsWrapper<IdentityOptions>(new IdentityOptions()),
            new PasswordHasher<AppUser>(),
            [new UserValidator<AppUser>()],
            [new PasswordValidator<AppUser>()],
            new UpperInvariantLookupNormalizer(),
            new IdentityErrorDescriber(),
            null!,
            Substitute.For<ILogger<UserManager<AppUser>>>());

        // Create users with the UserManager such that the SecurityStamp is set
        await userManager.CreateAsync(user);
        await userManager.CreateAsync(defaultAdmin);

        var accountService = new AccountService(userManager, Substitute.For<ILogger<AccountService>>(), unitOfWork, mapper, Substitute.For<ILocalizationService>());
        var settingsService = new SettingsService(unitOfWork, Substitute.For<IDirectoryService>(), Substitute.For<IFolderWatchService>(), Substitute.For<ITaskScheduler>(), Substitute.For<ILogger<SettingsService>> (), Substitute.For<IOidcService>(), Substitute.For<ILoggingService>());

        user = await unitOfWork.UserRepository.GetUserByIdAsync(user.Id, AppUserIncludes.SideNavStreams);
        return (user!, accountService, userManager, settingsService);
    }
}
