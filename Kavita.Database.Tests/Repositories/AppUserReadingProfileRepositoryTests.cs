using System.Linq;
using System.Threading.Tasks;
using Kavita.Models.Builders;
using Kavita.Models.Mappers;
using Microsoft.EntityFrameworkCore;
using Xunit;
using Xunit.Abstractions;

namespace Kavita.Database.Tests.Repositories;

public class AppUserReadingProfileRepositoryTests(ITestOutputHelper outputHelper) : AbstractDbTest(outputHelper)
{
    [Fact]
    public async Task GetProfilesDtoForUser_ProjectsAssignedAndLegacyJsonLists()
    {
        var (unitOfWork, context) = await CreateDatabase();
        var user = new AppUserBuilder("reader", "reader@example.com").Build();
        context.AppUser.Add(user);
        await context.SaveChangesAsync();

        var assigned = new AppUserReadingProfileBuilder(user.Id).WithName("Assigned").Build();
        assigned.DeviceIds = [4, 2];
        assigned.SeriesIds = [5];
        assigned.LibraryIds = [6];
        var legacy = new AppUserReadingProfileBuilder(user.Id).WithName("Legacy").Build();
        context.AppUserReadingProfiles.AddRange(assigned, legacy);
        await context.SaveChangesAsync();
        await context.Database.ExecuteSqlInterpolatedAsync(
            $"UPDATE AppUserReadingProfiles SET DeviceIds = NULL, SeriesIds = NULL, LibraryIds = NULL WHERE Id = {legacy.Id}");
        context.ChangeTracker.Clear();

        var profiles = await unitOfWork.AppUserReadingProfileRepository.GetProfilesDtoForUser(user.Id);
        var assignedDto = profiles.Single(profile => profile.Id == assigned.Id);
        Assert.Equal([4, 2], assignedDto.DeviceIds);
        Assert.Equal([5], assignedDto.SeriesIds);
        Assert.Equal([6], assignedDto.LibraryIds);

        var projectedLegacy = profiles.Single(profile => profile.Id == legacy.Id);
        var legacyEntity = await context.AppUserReadingProfiles.SingleAsync(profile => profile.Id == legacy.Id);
        var mappedLegacy = UserMapper.ToReadingProfileDto(legacyEntity);
        Assert.All(new[] { projectedLegacy, mappedLegacy }, profile =>
        {
            Assert.Empty(profile.DeviceIds);
            Assert.Empty(profile.SeriesIds);
            Assert.Empty(profile.LibraryIds);
        });
    }
}
