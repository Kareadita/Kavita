using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Kavita.API.OpenTelemetry;
using Kavita.API.Services;
using Kavita.API.Services.Plus;
using Kavita.Models.Entities.User;
using Kavita.API.Services.SignalR;
using Kavita.Database.Tests;
using Kavita.Models.Builders;
using Kavita.Models.DTOs.Collection;
using Kavita.Models.DTOs.KavitaPlus.ExternalMetadata;
using Kavita.Models.Entities;
using Kavita.Models.Entities.Enums;
using Kavita.Models.Entities.Enums.KavitaPlus;
using Kavita.Services.Plus;
using Microsoft.Extensions.Logging;
using NSubstitute;
using Xunit.Abstractions;

namespace Kavita.Services.Tests;

/// <summary>
/// Repro for #5005: the same series appears in two MAL stacks, synced in one DbContext (as Sync() does) with the real audit service.
/// </summary>
public class SmartCollectionSyncSharedSeriesTests(ITestOutputHelper outputHelper) : AbstractDbTest(outputHelper)
{
    [Fact]
    public async Task SeriesInTwoStacks_IsAddedToBoth_InOneSync()
    {
        var (unitOfWork, context, _) = await CreateDatabase();

        var library = new LibraryBuilder("Manga").Build();
        var shared = new SeriesBuilder("My Dear Lass").WithFormat(MangaFormat.Archive).Build();
        shared.MalId = 999;
        library.Series.Add(shared);
        context.Library.Add(library);
        await unitOfWork.CommitAsync();

        var user = new AppUserBuilder("Amelia", "amelia@localhost").WithLibrary(library).Build();
        user.Collections = new List<AppUserCollection>
        {
            new AppUserCollectionBuilder("A").WithSource(ScrobbleProvider.Mal).WithSourceUrl("https://myanimelist.net/stacks/1").Build(),
            new AppUserCollectionBuilder("B").WithSource(ScrobbleProvider.Mal).WithSourceUrl("https://myanimelist.net/stacks/2").Build(),
        };
        unitOfWork.UserRepository.Add(user);
        await unitOfWork.CommitAsync();

        var audit = new KavitaPlusAuditService(unitOfWork, Substitute.For<ILogger<KavitaPlusAuditService>>(), Substitute.For<IKavitaPlusMetrics>());
        var service = new SmartCollectionSyncService(unitOfWork, Substitute.For<ILogger<SmartCollectionSyncService>>(),
            Substitute.For<IEventHub>(), Substitute.For<ILicenseService>(), audit, Substitute.For<ICompositeCoverService>(), Substitute.For<IKavitaPlusApiService>());

        // Same load as Sync(): all collections + Items tracked in one context
        var collections = (await unitOfWork.CollectionTagRepository.GetAllCollectionsForSyncing(DateTime.UtcNow.AddDays(1))).ToList();
        Assert.Equal(2, collections.Count);

        var stack = new SeriesCollectionDto
        {
            Title = "x", Summary = "", TotalItems = 1,
            Series = [new ExternalMetadataIdsDto { SeriesName = "Fuzoroi no Renri", PlusMediaFormat = PlusMediaFormat.Manga, MalId = 999 }]
        };

        foreach (var c in collections)
        {
            var result = await service.LinkSeriesToCollection(c, stack);
            Assert.Equal(0, result.MissingCount);
            Assert.Single(c.Items);

            // Throwing code in sync
            unitOfWork.CollectionTagRepository.Update(c);
            await unitOfWork.CommitAsync();
            await unitOfWork.CollectionTagRepository.UpdateCollectionAgeRating(c);
        }
    }
}
