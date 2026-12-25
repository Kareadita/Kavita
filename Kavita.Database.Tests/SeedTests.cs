using System.Linq;
using System.Threading.Tasks;
using Kavita.Models.Builders;
using Kavita.Models.Entities;
using Kavita.Models.Entities.User;
using Xunit;
using Xunit.Abstractions;

namespace Kavita.Database.Tests;

public class SeedTests(ITestOutputHelper outputHelper) : AbstractDbTest(outputHelper)
{
    /// <summary>
    /// A new built-in item goes below the built-in item it follows by default, wherever the user moved that one
    /// </summary>
    [Fact]
    public async Task SideNavStreams_NewItem_FollowsMovedAllSeries()
    {
        var (unitOfWork, context, _) = await CreateDatabase();
        var user = new AppUserBuilder("reader", "reader@example.com").Build();
        user.SideNavStreams =
        [
            Stream("Manga", SideNavStreamType.Library, 0),
            Stream("all-series", SideNavStreamType.AllSeries, 1),
            Stream("bookmarks", SideNavStreamType.Bookmarks, 2),
            Stream("want-to-read", SideNavStreamType.WantToRead, 3),
            Stream("collections", SideNavStreamType.Collections, 4),
            Stream("reading-lists", SideNavStreamType.ReadingLists, 5),
            Stream("browse-authors", SideNavStreamType.BrowsePeople, 6),
        ];
        context.AppUser.Add(user);
        await context.SaveChangesAsync();

        await Seed.SeedDefaultSideNavStreams(unitOfWork);

        Assert.Equal(["Manga", "all-series", "browse-issues", "bookmarks", "want-to-read", "collections", "reading-lists", "browse-authors"],
            context.AppUserSideNavStream.OrderBy(s => s.Order).Select(s => s.Name));
    }

    private static AppUserSideNavStream Stream(string name, SideNavStreamType type, int order)
    {
        return new AppUserSideNavStream { Name = name, StreamType = type, Order = order, IsProvided = type != SideNavStreamType.Library, Visible = true };
    }
}
