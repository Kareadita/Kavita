using System.Linq;
using System.Threading.Tasks;
using Kavita.Database;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Kavita.Server.ManualMigrations.v0._9._2;

/// <summary>
/// NormalizedUsername was getting stale, update all users
/// </summary>
public class ManualMigrateNormalizedUsername : ManualMigration
{
    protected override string MigrationName => nameof(ManualMigrateNormalizedUsername);
    protected override async Task ExecuteAsync(DataContext context, ILogger logger)
    {
        await RenameDuplicateUsernames(context, logger);

        var updated = await context.AppUser
            .Where(u => u.UserName != null && u.NormalizedUserName != u.UserName.ToUpper())
            .ExecuteUpdateAsync(setters => setters
                .SetProperty(u => u.NormalizedUserName, u => u.UserName!.ToUpper()));

        logger.LogInformation("Fixed the normalized username on {Count} users", updated);
    }

    /// <summary>
    /// The old rename checked the stale normalized column, so two accounts could be renamed to the same name.
    /// The oldest account keeps the name, the others get "-{id}" appended.
    /// </summary>
    private static async Task RenameDuplicateUsernames(DataContext context, ILogger logger)
    {
        var users = await context.AppUser.AsNoTracking()
            .Where(u => u.UserName != null)
            .Select(u => new { u.Id, u.UserName })
            .ToListAsync();
        var taken = users.Select(u => u.UserName!.ToUpperInvariant()).ToHashSet();

        var duplicates = users
            .GroupBy(u => u.UserName!.ToUpperInvariant())
            .Where(g => g.Count() > 1)
            .SelectMany(g => g.OrderBy(u => u.Id).Skip(1));

        foreach (var user in duplicates)
        {
            var newName = $"{user.UserName}-{user.Id}";
            while (!taken.Add(newName.ToUpperInvariant()))
            {
                newName += "-";
            }

            await context.AppUser.Where(u => u.Id == user.Id)
                .ExecuteUpdateAsync(s => s
                    .SetProperty(u => u.UserName, newName)
                    .SetProperty(u => u.NormalizedUserName, newName.ToUpperInvariant()));

            logger.LogWarning("User {UserId} shared the username {UserName} with another account and was renamed to {NewUserName}. They log in with the new name",
                user.Id, user.UserName, newName);
        }
    }
}
