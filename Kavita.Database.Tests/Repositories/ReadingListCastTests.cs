using System.Linq;
using System.Threading.Tasks;
using Kavita.Models.Builders;
using Kavita.Models.Entities.Enums;
using Kavita.Services.Builders;
using Xunit;
using Xunit.Abstractions;

namespace Kavita.Database.Tests.Repositories;

public class ReadingListCastTests(ITestOutputHelper output) : AbstractDbTest(output)
{
    [Fact]
    public async Task GetReadingListAllPeopleAsync_ReturnsUniquePeopleInNameOrderPerRole()
    {
        var (work, db) = await CreateDatabase();
        var zoe = new PersonBuilder("Zoe").Build();
        var ada = new PersonBuilder("Ada").Build();
        var first = new ChapterBuilder("1").WithPerson(zoe, PersonRole.Writer).Build();
        var second = new ChapterBuilder("2")
            .WithPerson(zoe, PersonRole.Writer)
            .WithPerson(zoe, PersonRole.Editor)
            .WithPerson(ada, PersonRole.Writer).Build();
        var volume = new VolumeBuilder("1").WithChapter(first).WithChapter(second).Build();
        var series = new SeriesBuilder("Series").WithVolume(volume).Build();
        var library = new LibraryBuilder("Library").WithSeries(series).Build();
        var user = new AppUserBuilder("reader", "reader@example.com").WithLibrary(library).Build();
        db.Add(user);
        await db.SaveChangesAsync();

        var list = new ReadingListBuilder("List").WithAppUserId(user.Id)
            .WithItem(new ReadingListItemBuilder(0, series.Id, volume.Id, first.Id).Build())
            .WithItem(new ReadingListItemBuilder(1, series.Id, volume.Id, second.Id).Build()).Build();
        db.ReadingList.Add(list);
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();

        var cast = await work.ReadingListRepository.GetReadingListAllPeopleAsync(list.Id, user.Id);

        Assert.Equal(new[] { "Ada", "Zoe" }, cast.Writers.Select(p => p.Name));
        Assert.Equal("Zoe", Assert.Single(cast.Editors).Name);
    }
}
