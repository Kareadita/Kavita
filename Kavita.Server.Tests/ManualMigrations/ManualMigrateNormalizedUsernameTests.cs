using Kavita.Database.Tests;
using Kavita.Models.Builders;
using Kavita.Server.ManualMigrations.v0._9._2;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using NSubstitute;
using Xunit.Abstractions;

namespace Kavita.Server.Tests.ManualMigrations;

public class ManualMigrateNormalizedUsernameTests(ITestOutputHelper testOutputHelper) : AbstractDbTest(testOutputHelper)
{
    [Fact]
    public async Task UsersRenamedToTheSameName_KeepTheirAccounts()
    {
        var (_, context, _) = await CreateDatabase();
        var alice = new AppUserBuilder("alice", "alice@localhost").Build();
        var carol = new AppUserBuilder("carol", "carol@localhost").Build();
        var dave = new AppUserBuilder("dave", "dave@localhost").Build();
        context.AppUser.AddRange(alice, carol, dave);
        await context.SaveChangesAsync();

        // The old rename saved UserName only, so the normalized column kept ALICE and CAROL
        await context.AppUser.Where(u => u.Id == alice.Id).ExecuteUpdateAsync(s => s.SetProperty(u => u.UserName, "bob"));
        await context.AppUser.Where(u => u.Id == carol.Id).ExecuteUpdateAsync(s => s.SetProperty(u => u.UserName, "Bob"));

        await new ManualMigrateNormalizedUsername().RunAsync(context, Substitute.For<ILogger<Program>>());
        context.ChangeTracker.Clear();

        var users = await context.AppUser.AsNoTracking().OrderBy(u => u.Id)
            .Select(u => new { u.Id, u.UserName, Normalized = EF.Property<string>(u, "NormalizedUserName") })
            .ToListAsync();
        Assert.Equal(["bob", $"Bob-{carol.Id}", "dave"], users.Select(u => u.UserName));
        Assert.Equal(["BOB", $"BOB-{carol.Id}", "DAVE"], users.Select(u => u.Normalized));
    }
}
