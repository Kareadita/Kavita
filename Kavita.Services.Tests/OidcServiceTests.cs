using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using AutoMapper;
using Kavita.API.Database;
using Kavita.API.Services;
using Kavita.API.Services.Metadata;
using Kavita.API.Services.Scanner;
using Kavita.Common;
using Kavita.Database;
using Kavita.Database.Tests;
using Kavita.Models.Builders;
using Kavita.Models.Constants;
using Kavita.Models.DTOs.Settings;
using Kavita.Models.Entities.Enums;
using Kavita.Models.Entities.User;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Flurl.Http.Testing;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Http;
using Microsoft.IdentityModel.Protocols;
using Microsoft.IdentityModel.Protocols.OpenIdConnect;
using NSubstitute;
using Xunit.Abstractions;

namespace Kavita.Services.Tests;

public class OidcServiceTests(ITestOutputHelper outputHelper): AbstractDbTest(outputHelper)
{

    [Fact]
    public async Task UserSync_Username()
    {
        var (unitOfWork, context, mapper) = await CreateDatabase();
        var (oidcService, _, _, userManager) = await Setup(unitOfWork, context, mapper);

        var user = new AppUserBuilder("holo", "holo@localhost")
            .WithIdentityProvider(IdentityProvider.OpenIdConnect)
            .Build();
        var res = await userManager.CreateAsync(user);
        Assert.Empty(res.Errors);
        Assert.True(res.Succeeded);

        var claims = new List<Claim>()
        {
            new (ClaimTypes.Name, "amelia"),
            new (ClaimTypes.GivenName, "Lawrence"),
        };
        var identity = new ClaimsIdentity(claims);
        var principal = new ClaimsPrincipal(identity);

        var settings = new OidcConfigDto
        {
            SyncUserSettings = true,
        };

        // name is updated as the current username is not found, amelia is skipped as it is alredy in use
        await oidcService.SyncUserSettings(null!, settings, principal, user);
        var dbUser = await unitOfWork.UserRepository.GetUserByIdAsync(user.Id);
        Assert.NotNull(dbUser);
        Assert.Equal("Lawrence", user.UserName);

        claims = new List<Claim>()
        {
            new (ClaimTypes.Name, "amelia"),
            new (ClaimTypes.GivenName, "Lawrence"),
            new (ClaimTypes.Surname, "Norah"),
        };
        identity = new ClaimsIdentity(claims);
        principal = new ClaimsPrincipal(identity);

        // Ensure a name longer down the list isn't picked if the current username is found
        await oidcService.SyncUserSettings(null!, settings, principal, user);
        dbUser = await unitOfWork.UserRepository.GetUserByIdAsync(user.Id);
        Assert.NotNull(dbUser);
        Assert.Equal("Lawrence", user.UserName);
    }

    [Fact]
    public async Task UserSync_DatabaseFailure_IsNotARejection()
    {
        var (unitOfWork, context, mapper) = await CreateDatabase();
        var (oidcService, _, _, userManager) = await Setup(unitOfWork, context, mapper);

        var user = new AppUserBuilder("holo", "holo@localhost")
            .WithIdentityProvider(IdentityProvider.OpenIdConnect)
            .Build();
        Assert.True((await userManager.CreateAsync(user)).Succeeded);

        await context.Database.ExecuteSqlRawAsync(
            "CREATE TRIGGER fail_user_update BEFORE UPDATE ON AspNetUsers BEGIN SELECT RAISE(ABORT, 'database is locked'); END;");

        var principal = new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.GivenName, "Lawrence")]));
        var settings = new OidcConfigDto { SyncUserSettings = true };

        var ex = await Assert.ThrowsAsync<KavitaException>(() => oidcService.SyncUserSettings(null!, settings, principal, user));
        Assert.False(OidcService.IsSyncRejection(ex));
        Assert.True(OidcService.IsSyncRejection(new KavitaException("errors.oidc.syncing-user", new KavitaException("errors.oidc.email-in-use"))));
    }

    [Fact]
    public async Task UserSync_CustomClaim()
    {
        var (unitOfWork, context, mapper) = await CreateDatabase();
        var (oidcService, user, _, _) = await Setup(unitOfWork, context, mapper);

        var mangaLib = new LibraryBuilder("Manga", LibraryType.Manga).Build();
        var lightNovelsLib = new LibraryBuilder("Light Novels", LibraryType.LightNovel).Build();

        unitOfWork.LibraryRepository.Add(mangaLib);
        unitOfWork.LibraryRepository.Add(lightNovelsLib);
        await unitOfWork.CommitAsync();

        const string claim = "groups";
        var claims = new List<Claim>()
        {
            new (claim, PolicyConstants.LoginRole),
            new (claim, PolicyConstants.DownloadRole),
            new (ClaimTypes.Role, PolicyConstants.PromoteRole),
            new (claim, OidcService.AgeRestrictionPrefix + "M"),
            new (claim, OidcService.LibraryAccessPrefix + "Manga"),
            new (ClaimTypes.Role, OidcService.LibraryAccessPrefix + "Light Novels"),
        };
        var identity = new ClaimsIdentity(claims);
        var principal = new ClaimsPrincipal(identity);

        var settings = new OidcConfigDto
        {
            SyncUserSettings = true,
            RolesClaim = claim,
        };

        await oidcService.SyncUserSettings(null!, settings, principal, user);

        // Check correct roles assigned
        var userRoles = await unitOfWork.UserRepository.GetRoles(user.Id);
        Assert.Contains(PolicyConstants.LoginRole, userRoles);
        Assert.Contains(PolicyConstants.DownloadRole, userRoles);
        Assert.DoesNotContain(PolicyConstants.PromoteRole, userRoles);

        // Check correct libraries
        var libraries = (await unitOfWork.LibraryRepository.GetLibrariesForUserIdAsync(user.Id)).Select(l => l.Name).ToList();
        Assert.Single(libraries);
        Assert.Contains(mangaLib.Name, libraries);
        Assert.DoesNotContain(lightNovelsLib.Name, libraries);

        // Check correct age restrictions
        var dbUser = await unitOfWork.UserRepository.GetUserByIdAsync(user.Id);
        Assert.NotNull(dbUser);
        Assert.Equal(AgeRating.Mature,  dbUser.AgeRestriction);
        Assert.False(dbUser.AgeRestrictionIncludeUnknowns);
    }

    [Fact]
    public async Task UserSync_CustomPrefix()
    {
        var (unitOfWork, context, mapper) = await CreateDatabase();
        var (oidcService, user, _, _) = await Setup(unitOfWork, context, mapper);

        var mangaLib = new LibraryBuilder("Manga", LibraryType.Manga).Build();
        var lightNovelsLib = new LibraryBuilder("Light Novels", LibraryType.LightNovel).Build();

        unitOfWork.LibraryRepository.Add(mangaLib);
        unitOfWork.LibraryRepository.Add(lightNovelsLib);
        await unitOfWork.CommitAsync();

        const string prefix = "kavita-";
        var claims = new List<Claim>()
        {
            new (ClaimTypes.Role, prefix + PolicyConstants.LoginRole),
            new (ClaimTypes.Role, prefix + PolicyConstants.DownloadRole),
            new (ClaimTypes.Role, PolicyConstants.PromoteRole),
            new (ClaimTypes.Role, prefix + OidcService.AgeRestrictionPrefix + "M"),
            new (ClaimTypes.Role, prefix + OidcService.LibraryAccessPrefix + "Manga"),
            new (ClaimTypes.Role, OidcService.LibraryAccessPrefix + "Light Novels"),
        };
        var identity = new ClaimsIdentity(claims);
        var principal = new ClaimsPrincipal(identity);

        var settings = new OidcConfigDto
        {
            SyncUserSettings = true,
            RolesPrefix = prefix,
        };

        await oidcService.SyncUserSettings(null!, settings, principal, user);

        // Check correct roles assigned
        var userRoles = await unitOfWork.UserRepository.GetRoles(user.Id);
        Assert.Contains(PolicyConstants.LoginRole, userRoles);
        Assert.Contains(PolicyConstants.DownloadRole, userRoles);
        Assert.DoesNotContain(PolicyConstants.PromoteRole, userRoles);

        // Check correct libraries
        var libraries = (await unitOfWork.LibraryRepository.GetLibrariesForUserIdAsync(user.Id)).Select(l => l.Name).ToList();
        Assert.Single(libraries);
        Assert.Contains(mangaLib.Name, libraries);
        Assert.DoesNotContain(lightNovelsLib.Name, libraries);

        // Check correct age restrictions
        var dbUser = await unitOfWork.UserRepository.GetUserByIdAsync(user.Id);
        Assert.NotNull(dbUser);
        Assert.Equal(AgeRating.Mature,  dbUser.AgeRestriction);
        Assert.False(dbUser.AgeRestrictionIncludeUnknowns);
    }

    [Fact]
    public async Task SyncRoles()
    {
        var (unitOfWork, context, mapper) = await CreateDatabase();
        var (oidcService, user, _, _) = await Setup(unitOfWork, context, mapper);

        var claims = new List<Claim>
        {
            new (ClaimTypes.Role, PolicyConstants.LoginRole),
            new (ClaimTypes.Role, PolicyConstants.DownloadRole),
        };
        var identity = new ClaimsIdentity(claims);
        var principal = new ClaimsPrincipal(identity);

        var settings = new OidcConfigDto
        {
            SyncUserSettings = true,
        };

        await oidcService.SyncUserSettings(null!, settings, principal, user);

        var userRoles = await unitOfWork.UserRepository.GetRoles(user.Id);
        Assert.Contains(PolicyConstants.LoginRole, userRoles);
        Assert.Contains(PolicyConstants.DownloadRole, userRoles);

        // Only give one role
        claims = [new Claim(ClaimTypes.Role, PolicyConstants.LoginRole)];
        identity = new ClaimsIdentity(claims);
        principal = new ClaimsPrincipal(identity);

        await oidcService.SyncUserSettings(null!, settings, principal, user);

        userRoles = await unitOfWork.UserRepository.GetRoles(user.Id);
        Assert.Contains(PolicyConstants.LoginRole, userRoles);
        Assert.DoesNotContain(PolicyConstants.DownloadRole, userRoles);

        // Check with non-exact case match
        claims = [
            new Claim(ClaimTypes.Role, PolicyConstants.LoginRole),
            new Claim(ClaimTypes.Role, "doWnLOad"),
        ];
        identity = new ClaimsIdentity(claims);
        principal = new ClaimsPrincipal(identity);

        await oidcService.SyncUserSettings(null!, settings, principal, user);

        userRoles = await unitOfWork.UserRepository.GetRoles(user.Id);
        Assert.Contains(PolicyConstants.LoginRole, userRoles);
        Assert.Contains(PolicyConstants.DownloadRole, userRoles);
    }

    [Fact]
    public async Task SyncLibraries()
    {
        var (unitOfWork, context, mapper) = await CreateDatabase();
        var (oidcService, user, _, _) = await Setup(unitOfWork, context, mapper);

        var mangaLib = new LibraryBuilder("Manga", LibraryType.Manga).Build();
        var lightNovelsLib = new LibraryBuilder("Light Novels", LibraryType.LightNovel).Build();

        unitOfWork.LibraryRepository.Add(mangaLib);
        unitOfWork.LibraryRepository.Add(lightNovelsLib);
        await unitOfWork.CommitAsync();

        var claims = new List<Claim>()
        {
            new (ClaimTypes.Role, OidcService.LibraryAccessPrefix + "Manga"),
        };
        var identity = new ClaimsIdentity(claims);
        var principal = new ClaimsPrincipal(identity);

        var settings = new OidcConfigDto
        {
            SyncUserSettings = true,
        };

        await oidcService.SyncUserSettings(null!, settings, principal, user);

        var libraries = (await unitOfWork.LibraryRepository.GetLibrariesForUserIdAsync(user.Id)).Select(l => l.Name).ToList();
        Assert.Single(libraries);
        Assert.Contains(mangaLib.Name, libraries);
        Assert.DoesNotContain(lightNovelsLib.Name, libraries);

        // Only give access to the other library
        claims = [new Claim(ClaimTypes.Role, OidcService.LibraryAccessPrefix + "Light Novels")];
        identity = new ClaimsIdentity(claims);
        principal = new ClaimsPrincipal(identity);

        await oidcService.SyncUserSettings(null!, settings, principal, user);

        // Check access has swicthed
        libraries = (await unitOfWork.LibraryRepository.GetLibrariesForUserIdAsync(user.Id)).Select(l => l.Name).ToList();
        Assert.Single(libraries);
        Assert.Contains(lightNovelsLib.Name, libraries);
        Assert.DoesNotContain(mangaLib.Name, libraries);
    }

    [Fact]
    public async Task SyncAgeRestrictions_NoRestrictions()
    {
        var (unitOfWork, context, mapper) = await CreateDatabase();
        var (oidcService, user, _, _) = await Setup(unitOfWork, context, mapper);

        var claims = new List<Claim>()
        {
            new (ClaimTypes.Role, OidcService.AgeRestrictionPrefix + "Not Applicable"),
            new(ClaimTypes.Role, OidcService.AgeRestrictionPrefix + OidcService.IncludeUnknowns),
        };
        var identity = new ClaimsIdentity(claims);
        var principal = new ClaimsPrincipal(identity);

        var settings = new OidcConfigDto
        {
            SyncUserSettings = true,
        };

        await oidcService.SyncUserSettings(null!, settings, principal, user);

        var dbUser = await unitOfWork.UserRepository.GetUserByIdAsync(user.Id);
        Assert.NotNull(dbUser);
        Assert.Equal(AgeRating.NotApplicable,  dbUser.AgeRestriction);
        Assert.True(dbUser.AgeRestrictionIncludeUnknowns);
    }

    [Fact]
    public async Task SyncAgeRestrictions_IncludeUnknowns()
    {
        var (unitOfWork, context, mapper) = await CreateDatabase();
        var (oidcService, user, _, _) = await Setup(unitOfWork, context, mapper);

        var claims = new List<Claim>()
        {
            new (ClaimTypes.Role, OidcService.AgeRestrictionPrefix + "M"),
            new(ClaimTypes.Role, OidcService.AgeRestrictionPrefix + OidcService.IncludeUnknowns),
        };
        var identity = new ClaimsIdentity(claims);
        var principal = new ClaimsPrincipal(identity);

        var settings = new OidcConfigDto
        {
            SyncUserSettings = true,
        };

        await oidcService.SyncUserSettings(null!, settings, principal, user);

        var dbUser = await unitOfWork.UserRepository.GetUserByIdAsync(user.Id);
        Assert.NotNull(dbUser);
        Assert.Equal(AgeRating.Mature,  dbUser.AgeRestriction);
        Assert.True(dbUser.AgeRestrictionIncludeUnknowns);
    }

    [Fact]
    public async Task SyncAgeRestriction_AdminNone()
    {
        var (unitOfWork, context, mapper) = await CreateDatabase();
        var (oidcService, user, _, _) = await Setup(unitOfWork, context, mapper);

        var claims = new List<Claim>()
        {
            new (ClaimTypes.Role, PolicyConstants.AdminRole),
            new (ClaimTypes.Role, OidcService.AgeRestrictionPrefix + "M"),
        };
        var identity = new ClaimsIdentity(claims);
        var principal = new ClaimsPrincipal(identity);

        var settings = new OidcConfigDto
        {
            SyncUserSettings = true,
        };

        await oidcService.SyncUserSettings(null!, settings, principal, user);

        var dbUser = await unitOfWork.UserRepository.GetUserByIdAsync(user.Id);
        Assert.NotNull(dbUser);
        Assert.Equal(AgeRating.NotApplicable,  dbUser.AgeRestriction);
        Assert.True(dbUser.AgeRestrictionIncludeUnknowns);
    }

    [Fact]
    public async Task SyncAgeRestriction_MultipleAgeRestrictionClaims()
    {
        var (unitOfWork, context, mapper) = await CreateDatabase();
        var (oidcService, user, _, _) = await Setup(unitOfWork, context, mapper);

        var claims = new List<Claim>()
        {
            new (ClaimTypes.Role, OidcService.AgeRestrictionPrefix + "Teen"),
            new (ClaimTypes.Role, OidcService.AgeRestrictionPrefix + "M"),
        };
        var identity = new ClaimsIdentity(claims);
        var principal = new ClaimsPrincipal(identity);

        var settings = new OidcConfigDto
        {
            SyncUserSettings = true,
        };


        await oidcService.SyncUserSettings(null!, settings, principal, user);

        var dbUser = await unitOfWork.UserRepository.GetUserByIdAsync(user.Id);
        Assert.NotNull(dbUser);
        Assert.Equal(AgeRating.Mature,  dbUser.AgeRestriction);
    }

    [Fact]
    public async Task SyncAgeRestriction_NoAgeRestrictionClaims()
    {
        var (unitOfWork, context, mapper) = await CreateDatabase();
        var (oidcService, user, _, _) = await Setup(unitOfWork, context, mapper);

        var identity = new ClaimsIdentity([]);
        var principal = new ClaimsPrincipal(identity);

        var settings = new OidcConfigDto
        {
            SyncUserSettings = true,
        };

        await oidcService.SyncUserSettings(null!, settings, principal, user);

        var dbUser = await unitOfWork.UserRepository.GetUserByIdAsync(user.Id);
        Assert.NotNull(dbUser);
        Assert.Equal(AgeRating.NotApplicable,  dbUser.AgeRestriction);
        Assert.True(dbUser.AgeRestrictionIncludeUnknowns);

        // Also default to no restrictions when only include unknowns is present
        identity = new ClaimsIdentity([new Claim(ClaimTypes.Role, OidcService.AgeRestrictionPrefix + OidcService.IncludeUnknowns)]);
        principal = new ClaimsPrincipal(identity);

        await oidcService.SyncUserSettings(null!, settings, principal, user);

        dbUser = await unitOfWork.UserRepository.GetUserByIdAsync(user.Id);
        Assert.NotNull(dbUser);
        Assert.Equal(AgeRating.NotApplicable,  dbUser.AgeRestriction);
        Assert.True(dbUser.AgeRestrictionIncludeUnknowns);
    }

    [Fact]
    public async Task SyncUserSettings_DontChangeDefaultAdmin()
    {
        var (unitOfWork, context, mapper) = await CreateDatabase();
        var (oidcService, _, _, userManager) = await Setup(unitOfWork, context, mapper);

        // Make user default user
        var user = await unitOfWork.UserRepository.GetDefaultAdminUser();

        var settings = new OidcConfigDto
        {
            SyncUserSettings = true,
        };

        var claims = new List<Claim>()
        {
            new (ClaimTypes.Role, PolicyConstants.ChangePasswordRole),
            new (ClaimTypes.Role, OidcService.AgeRestrictionPrefix + "Teen"),
        };
        var identity = new ClaimsIdentity(claims);
        var principal = new ClaimsPrincipal(identity);

        await oidcService.SyncUserSettings(null!, settings, principal, user);

        var userFromDb = await unitOfWork.UserRepository.GetUserByIdAsync(user.Id);
        Assert.NotNull(userFromDb);
        Assert.NotEqual(AgeRating.Teen, userFromDb.AgeRestriction);

        var newUser = new AppUserBuilder("NotAnAdmin", "NotAnAdmin@localhost")
            .WithIdentityProvider(IdentityProvider.OpenIdConnect)
            .Build();
        var res = await userManager.CreateAsync(newUser);
        Assert.Empty(res.Errors);
        Assert.True(res.Succeeded);

        await oidcService.SyncUserSettings(null!, settings, principal, newUser);
        userFromDb = await unitOfWork.UserRepository.GetUserByIdAsync(newUser.Id);
        Assert.NotNull(userFromDb);
        Assert.True(await userManager.IsInRoleAsync(newUser, PolicyConstants.ChangePasswordRole));
        Assert.Equal(AgeRating.Teen, userFromDb.AgeRestriction);

    }

    [Fact]
    public async Task FindBestAvailableName_NoDuplicates()
    {
        var (unitOfWork, context, mapper) = await CreateDatabase();
        var (oidcService, _, _, userManager) = await Setup(unitOfWork, context, mapper);


        const string preferredName = "PreferredName";
        const string name = "Name";
        const string givenName = "GivenName";
        const string surname = "Surname";
        const string email = "Email";

        var claims = new List<Claim>()
        {
            new(JwtRegisteredClaimNames.PreferredUsername, preferredName),
            new(ClaimTypes.Name, name),
            new(ClaimTypes.GivenName, givenName),
            new(ClaimTypes.Surname, surname),
            new(ClaimTypes.Email, email),
        };

        var identity = new ClaimsIdentity(claims);
        var principal = new ClaimsPrincipal(identity);

        var bestName = await oidcService.FindBestAvailableName(principal);
        Assert.NotNull(bestName);
        Assert.Equal(preferredName, bestName);

        // Create user with this name to make the method fallback to the next claim
        var user = new AppUserBuilder(bestName, bestName).Build();
        var res = await userManager.CreateAsync(user);
        // This has actual information as to why it would fail, so we check it to make sure if the test fail here we know why
        Assert.Empty(res.Errors);
        Assert.True(res.Succeeded);

        // Fallback to name
        bestName = await oidcService.FindBestAvailableName(principal);
        Assert.NotNull(bestName);
        Assert.Equal(name, bestName);

        user = new AppUserBuilder(bestName, bestName).Build();
        res = await userManager.CreateAsync(user);
        Assert.Empty(res.Errors);
        Assert.True(res.Succeeded);

        // Fallback to given name
        bestName = await oidcService.FindBestAvailableName(principal);
        Assert.NotNull(bestName);
        Assert.Equal(givenName, bestName);

        user = new AppUserBuilder(bestName, bestName).Build();
        res = await userManager.CreateAsync(user);
        Assert.Empty(res.Errors);
        Assert.True(res.Succeeded);

        // Fallback to surname
        bestName = await oidcService.FindBestAvailableName(principal);
        Assert.NotNull(bestName);
        Assert.Equal(surname, bestName);

        user = new AppUserBuilder(bestName, bestName).Build();
        res = await userManager.CreateAsync(user);
        Assert.Empty(res.Errors);
        Assert.True(res.Succeeded);

        // When none are found, returns null
        bestName = await oidcService.FindBestAvailableName(principal);
        Assert.Null(bestName);
    }

    private static readonly List<Claim> BaseClaims =
    [
        new(JwtRegisteredClaimNames.PreferredUsername, "mila"),
        new(ClaimTypes.Email, "mila@localhost"),
        new("email_verified", "true"),
        new(ClaimTypes.NameIdentifier, "123")
    ];

    [Fact]
    public async Task LoginOrCreate_ShouldThrow_WhenNoRoleProvided()
    {
        var (unitOfWork, context, mapper) = await CreateDatabase();
        var (oidcService, _, _, _) = await Setup(unitOfWork, context, mapper);

        var settingsService = CreateSettingsService(unitOfWork);

        var settings = await unitOfWork.SettingsRepository.GetSettingsDtoAsync();
        settings.OidcConfig.SyncUserSettings = true;
        settings.OidcConfig.ProvisionAccounts = true;

        await settingsService.UpdateSettings(settings);

        var principal = BuildPrincipal(BaseClaims);

        await Assert.ThrowsAsync<KavitaException>(() =>
            oidcService.LoginOrCreate(null!, principal));
    }

    [Fact]
    public async Task LoginOrCreate_ShouldSucceed_WhenLoginRoleProvided()
    {
        var (unitOfWork, context, mapper) = await CreateDatabase();
        var (oidcService, _, _, _) = await Setup(unitOfWork, context, mapper);

        var settingsService = CreateSettingsService(unitOfWork);

        var settings = await unitOfWork.SettingsRepository.GetSettingsDtoAsync();
        settings.OidcConfig.SyncUserSettings = true;
        settings.OidcConfig.ProvisionAccounts = true;

        await settingsService.UpdateSettings(settings);

        IList<Claim> claims =
        [
            new(ClaimTypes.Role, PolicyConstants.LoginRole),
            .. BaseClaims,
        ];

        var principal = BuildPrincipal(claims);

        var user = await oidcService.LoginOrCreate(null!, principal);
        Assert.NotNull(user);

        context.ChangeTracker.Clear();
        var saved = await context.AppUser
            .Include(u => u.AuthKeys)
            .Include(u => u.DashboardStreams)
            .Include(u => u.SideNavStreams)
            .Include(u => u.ReadingProfiles)
            .Include(u => u.UserPreferences)
            .AsSplitQuery()
            .SingleAsync(u => u.Id == user.Id);
        AccountServiceTests.AssertSeeded(saved);
    }

    [Fact]
    public async Task LoginOrCreate_ShouldSucceed_WhenAdminRoleProvided()
    {
        var (unitOfWork, context, mapper) = await CreateDatabase();
        var (oidcService, _, _, _) = await Setup(unitOfWork, context, mapper);

        var settingsService = CreateSettingsService(unitOfWork);

        var settings = await unitOfWork.SettingsRepository.GetSettingsDtoAsync();
        settings.OidcConfig.SyncUserSettings = true;
        settings.OidcConfig.ProvisionAccounts = true;

        await settingsService.UpdateSettings(settings);

        IList<Claim> claims =
        [
            new(ClaimTypes.Role, PolicyConstants.AdminRole),
            .. BaseClaims,
        ];

        var principal = BuildPrincipal(claims);

        Assert.NotNull(await oidcService.LoginOrCreate(null!, principal));
    }

    [Fact]
    public async Task LoginOrCreate_ShouldSucceed_WhenRoleMatchesCaseInsensitive()
    {
        var (unitOfWork, context, mapper) = await CreateDatabase();
        var (oidcService, _, _, _) = await Setup(unitOfWork, context, mapper);

        var settingsService = CreateSettingsService(unitOfWork);

        var settings = await unitOfWork.SettingsRepository.GetSettingsDtoAsync();
        settings.OidcConfig.SyncUserSettings = true;
        settings.OidcConfig.ProvisionAccounts = true;

        await settingsService.UpdateSettings(settings);

        IList<Claim> claims =
        [
            new(ClaimTypes.Role, "loGiN"),
            .. BaseClaims,
        ];

        var principal = BuildPrincipal(claims);

        Assert.NotNull(await oidcService.LoginOrCreate(null!, principal));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task LoginOrCreate_ExistingUserWithoutLoginRole_IsRefused(bool syncUserSettings)
    {
        var (unitOfWork, context, mapper) = await CreateDatabase();
        var (oidcService, user, _, userManager) = await Setup(unitOfWork, context, mapper);

        var settings = await unitOfWork.SettingsRepository.GetSettingsDtoAsync();
        settings.OidcConfig.SyncUserSettings = syncUserSettings;
        await CreateSettingsService(unitOfWork).UpdateSettings(settings);

        // Linked user, with access to things but no Login role (disabled by an admin, or removed in the IdP)
        user.OidcId = "123";
        await userManager.UpdateAsync(user);
        await userManager.AddToRoleAsync(user, PolicyConstants.DownloadRole);

        var principal = BuildPrincipal([new Claim(ClaimTypes.Role, PolicyConstants.DownloadRole), .. BaseClaims]);

        var ex = await Assert.ThrowsAsync<KavitaException>(() => oidcService.LoginOrCreate(null!, principal));
        Assert.Equal("errors.oidc.disabled-account", ex.Message);
    }

    [Fact]
    public async Task LoginOrCreate_ExistingUserWithLoginRole_Succeeds()
    {
        var (unitOfWork, context, mapper) = await CreateDatabase();
        var (oidcService, user, _, userManager) = await Setup(unitOfWork, context, mapper);

        user.OidcId = "123";
        await userManager.UpdateAsync(user);
        await userManager.AddToRoleAsync(user, PolicyConstants.LoginRole);

        var result = await oidcService.LoginOrCreate(null!, BuildPrincipal(BaseClaims));
        Assert.Equal(user.Id, result?.Id);
    }

    [Theory]
    [InlineData(new[] { PolicyConstants.LoginRole }, true)]
    [InlineData(new[] { PolicyConstants.AdminRole }, true)]
    [InlineData(new[] { PolicyConstants.DownloadRole, PolicyConstants.BookmarkRole }, false)]
    [InlineData(new string[0], false)]
    public void CanLogin_RequiresLoginOrAdmin(string[] roles, bool expected)
    {
        Assert.Equal(expected, OidcService.CanLogin(roles));
    }

    #region RefreshCookieToken

    private const string TokenEndpoint = "https://idp.test/token";

    [Fact]
    public async Task RefreshCookieToken_StaleCookieAfterRotation_ReusesNewTokens()
    {
        var (unitOfWork, context, mapper) = await CreateDatabase();
        var (oidcService, user, _, _) = await Setup(unitOfWork, context, mapper, CreateConfigurationManager());
        var oldToken = UniqueRefreshToken();

        using var httpTest = new HttpTest();
        httpTest.RespondWithJson(new { access_token = "a2", refresh_token = "r2-" + oldToken, expires_in = 3600 });

        var first = CreateValidateContext(user, oldToken);
        Assert.NotNull(await oidcService.RefreshCookieToken(first));
        Assert.True(first.ShouldRenew);
        Assert.Equal("r2-" + oldToken, first.Properties.GetTokenValue(OidcService.RefreshToken));

        // New request with old token doesn't try to refresh again
        var second = CreateValidateContext(user, oldToken);
        Assert.NotNull(await oidcService.RefreshCookieToken(second));
        Assert.True(second.ShouldRenew);
        Assert.Equal("r2-" + oldToken, second.Properties.GetTokenValue(OidcService.RefreshToken));
        Assert.Equal(first.Properties.GetTokenValue(OidcService.ExpiresAt), second.Properties.GetTokenValue(OidcService.ExpiresAt));

        httpTest.ShouldHaveCalled(TokenEndpoint).Times(1);
    }

    [Fact]
    public async Task RefreshCookieToken_ConcurrentRequests_RefreshTokenOnce()
    {
        var (unitOfWork, context, mapper) = await CreateDatabase();
        var retriever = new GatedConfigurationRetriever();
        var (oidcService, user, _, _) = await Setup(unitOfWork, context, mapper, CreateConfigurationManager(retriever));
        var oldToken = UniqueRefreshToken();

        using var httpTest = new HttpTest();
        httpTest.RespondWithJson(new { access_token = "a2", refresh_token = "r2-" + oldToken, expires_in = 3600 });

        var first = CreateValidateContext(user, oldToken);
        var second = CreateValidateContext(user, oldToken);

        var firstTask = oidcService.RefreshCookieToken(first);
        await retriever.Entered.Task.WaitAsync(TimeSpan.FromSeconds(5));
        var secondTask = oidcService.RefreshCookieToken(second);
        Assert.False(secondTask.IsCompleted);

        retriever.Release.SetResult();
        var results = await Task.WhenAll(firstTask, secondTask).WaitAsync(TimeSpan.FromSeconds(5));

        Assert.All(results, Assert.NotNull);
        Assert.All([first, second], ctx =>
        {
            Assert.True(ctx.ShouldRenew);
            Assert.Equal("r2-" + oldToken, ctx.Properties.GetTokenValue(OidcService.RefreshToken));
        });
        httpTest.ShouldHaveCalled(TokenEndpoint).Times(1);
    }

    private static string UniqueRefreshToken() => "r1-" + Guid.NewGuid();

    private static CookieValidatePrincipalContext CreateValidateContext(AppUser user, string refreshToken, DateTimeOffset? expiresAt = null)
    {
        var properties = new AuthenticationProperties();
        properties.StoreTokens([
            new AuthenticationToken { Name = OidcService.RefreshToken, Value = refreshToken },
            new AuthenticationToken { Name = OidcService.ExpiresAt, Value = (expiresAt ?? DateTimeOffset.UtcNow.AddMinutes(-1)).ToString("o") },
        ]);

        var principal = new ClaimsPrincipal(new ClaimsIdentity([
            new Claim(ClaimTypes.NameIdentifier, user.Id.ToString()),
            new Claim(ClaimTypes.Name, user.UserName!),
        ], CookieAuthenticationDefaults.AuthenticationScheme));

        var scheme = new AuthenticationScheme(CookieAuthenticationDefaults.AuthenticationScheme, null, typeof(CookieAuthenticationHandler));
        var ticket = new AuthenticationTicket(principal, properties, scheme.Name);

        return new CookieValidatePrincipalContext(new DefaultHttpContext(), scheme, new CookieAuthenticationOptions(), ticket);
    }

    private static ConfigurationManager<OpenIdConnectConfiguration> CreateConfigurationManager(IConfigurationRetriever<OpenIdConnectConfiguration>? retriever = null)
        => new("https://idp.test/.well-known/openid-configuration", retriever ?? new GatedConfigurationRetriever(open: true));

    private sealed class GatedConfigurationRetriever(bool open = false) : IConfigurationRetriever<OpenIdConnectConfiguration>
    {
        public TaskCompletionSource Entered { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public TaskCompletionSource Release { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public async Task<OpenIdConnectConfiguration> GetConfigurationAsync(string address, IDocumentRetriever retriever, CancellationToken cancel)
        {
            Entered.TrySetResult();
            if (!open) await Release.Task;
            return new OpenIdConnectConfiguration { TokenEndpoint = TokenEndpoint };
        }
    }

    #endregion

    private static SettingsService CreateSettingsService(IUnitOfWork unitOfWork)
        => new(
            unitOfWork,
            Substitute.For<IDirectoryService>(),
            Substitute.For<IFolderWatchService>(),
            Substitute.For<ITaskScheduler>(),
            Substitute.For<ILogger<SettingsService>>(),
            Substitute.For<IOidcService>(),
            Substitute.For<ILoggingService>()
        );

    private static ClaimsPrincipal BuildPrincipal(IEnumerable<Claim> claims)
        => new(new ClaimsIdentity(claims));

    private async Task<(OidcService, AppUser, IAccountService, UserManager<AppUser>)> Setup(IUnitOfWork unitOfWork, DataContext context, IMapper mapper,
        ConfigurationManager<OpenIdConnectConfiguration>? configurationManager = null)
    {
        // Remove the default library created with the AbstractDbTest class
        context.Library.RemoveRange(context.Library);
        await context.SaveChangesAsync();

        var defaultAdmin = new AppUserBuilder("defaultAdmin", "defaultAdmin@localhost")
            .WithRole(PolicyConstants.AdminRole)
            .Build();
        var user = new AppUserBuilder("amelia", "amelia@localhost")
            .WithIdentityProvider(IdentityProvider.OpenIdConnect)
            .Build();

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

        var identityOptions = new IdentityOptions();
        identityOptions.Tokens.ProviderMap[TokenOptions.DefaultProvider] =
            new TokenProviderDescriptor(typeof(DataProtectorTokenProvider<AppUser>));
        identityOptions.Tokens.EmailConfirmationTokenProvider = TokenOptions.DefaultProvider;
        identityOptions.Tokens.ChangeEmailTokenProvider = TokenOptions.DefaultProvider;
        identityOptions.Tokens.PasswordResetTokenProvider = TokenOptions.DefaultProvider;

        var services = new ServiceCollection();

        var dataProtectionProvider = Substitute.For<IDataProtectionProvider>();
        dataProtectionProvider.CreateProtector(Arg.Any<string>())
            .Returns(Substitute.For<IDataProtector>());

        services.AddSingleton(dataProtectionProvider);
        services.AddTransient<DataProtectorTokenProvider<AppUser>>();
        services.Configure<DataProtectionTokenProviderOptions>(_ => { });
        services.AddSingleton(Substitute.For<ILogger<DataProtectorTokenProvider<AppUser>>>());

        var serviceProvider = services.BuildServiceProvider();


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

        var userManager = new UserManager<AppUser>(
            userStore,
            new OptionsWrapper<IdentityOptions>(identityOptions),
            new PasswordHasher<AppUser>(),
            [new UserValidator<AppUser>()],
            [new PasswordValidator<AppUser>()],
            new UpperInvariantLookupNormalizer(),
            new IdentityErrorDescriber(),
            serviceProvider,
            Substitute.For<ILogger<UserManager<AppUser>>>());

        // Create users with the UserManager such that the SecurityStamp is set
        await userManager.CreateAsync(user);
        await userManager.CreateAsync(defaultAdmin);

        var accountService = new AccountService(userManager, Substitute.For<ILogger<AccountService>>(),
            unitOfWork, mapper, Substitute.For<ILocalizationService>());
        var oidcService = new OidcService(Substitute.For<ILogger<OidcService>>(), userManager, unitOfWork,
            accountService, Substitute.For<IEmailService>(), Substitute.For<ICoverDbService>(),
            Substitute.For<IAuthKeyService>(), configurationManager);

        return (oidcService, user, accountService, userManager);
    }
}
