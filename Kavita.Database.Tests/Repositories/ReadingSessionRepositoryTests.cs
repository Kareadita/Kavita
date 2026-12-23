using System;
using System.Linq;
using System.Threading.Tasks;
using Kavita.Models.Builders;
using Kavita.Models.Entities.Progress;
using Kavita.Services.Builders;
using Xunit;
using Xunit.Abstractions;

namespace Kavita.Database.Tests.Repositories;

public class ReadingSessionRepositoryTests(ITestOutputHelper outputHelper) : AbstractDbTest(outputHelper)
{
    [Fact]
    public async Task GetAllReadingSessionAsync_ProjectsOrderedActivityAndNames()
    {
        var (unitOfWork, context) = await CreateDatabase();
        var user = new AppUserBuilder("reader", "reader@example.com").Build();
        var chapter = new ChapterBuilder("1").Build();
        chapter.Title = "Internal chapter title";
        chapter.TitleName = "Chapter display name";
        var volume = new VolumeBuilder("1").WithChapter(chapter).Build();
        var series = new SeriesBuilder("Example series").WithVolume(volume).Build();
        var library = new LibraryBuilder("Example library").WithSeries(series).Build();
        var start = new DateTime(2026, 12, 1, 12, 0, 0, DateTimeKind.Utc);

        var session = new AppUserReadingSession
        {
            AppUser = user,
            StartTimeUtc = start,
            ActivityData =
            [
                new AppUserReadingSessionActivityData
                {
                    Chapter = chapter,
                    Volume = volume,
                    Series = series,
                    Library = library,
                    StartTimeUtc = start,
                    EndTimeUtc = start.AddMinutes(5),
                },
                new AppUserReadingSessionActivityData
                {
                    Chapter = chapter,
                    Volume = volume,
                    Series = series,
                    Library = library,
                    StartTimeUtc = start.AddMinutes(5),
                    EndTimeUtc = start.AddMinutes(10),
                    TotalWords = 1200,
                    ClientInfo = new ClientInfoData { Browser = "eReader" },
                },
            ],
        };
        var inactive = new AppUserReadingSession { AppUser = user, StartTimeUtc = start, IsActive = false };

        context.AppUserReadingSession.AddRange(session, inactive);
        await context.SaveChangesAsync();
        context.ChangeTracker.Clear();

        var active = Assert.Single(await unitOfWork.ReadingSessionRepository.GetAllReadingSessionAsync());
        Assert.Equal(session.Id, active.Id);
        Assert.Equal(user.UserName, active.Username);
        Assert.Collection(active.ActivityData,
            recent =>
            {
                Assert.Equal(library.Name, recent.LibraryName);
                Assert.Equal(series.Name, recent.SeriesName);
                Assert.Equal(chapter.TitleName, recent.ChapterTitle);
                Assert.Equal(1200, recent.TotalWords);
                Assert.Equal("eReader", recent.ClientInfo?.Browser);
            },
            earlier => Assert.Null(earlier.ClientInfo));

        var all = await unitOfWork.ReadingSessionRepository.GetAllReadingSessionAsync(isActiveOnly: false);
        Assert.Empty(all.Single(item => item.Id == inactive.Id).ActivityData);
        Assert.Empty(context.ChangeTracker.Entries());
    }
}
