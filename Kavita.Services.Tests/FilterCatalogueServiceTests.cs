using System;
using System.IO.Abstractions;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Kavita.API.Database;
using Kavita.API.Store;
using Kavita.Models.DTOs.Filtering.v2;
using Kavita.Models.DTOs.Filtering.v3;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Logging;
using NSubstitute;
using Xunit;

namespace Kavita.Services.Tests;

public class FilterCatalogueServiceTests
{
    private static FilterCatalogueService CreateService(string locale = "en")
    {
        var unitOfWork = Substitute.For<IUnitOfWork>();
        unitOfWork.UserRepository.GetLocale(Arg.Any<int>(), Arg.Any<CancellationToken>()).Returns(locale);

        var cache = new MemoryCache(new MemoryCacheOptions());
        var directoryService = new DirectoryService(Substitute.For<ILogger<DirectoryService>>(), new FileSystem());
        var localization = new LocalizationService(directoryService, new MockHostingEnvironment(), cache, unitOfWork,
            Substitute.For<IUserContext>(), Substitute.For<ILogger<LocalizationService>>());

        return new FilterCatalogueService(unitOfWork, localization, cache);
    }

    [Theory]
    [InlineData("en")]
    [InlineData("de")]
    [InlineData("pt_BR")]
    [InlineData("zh_Hans")]
    public async Task Catalogue_EveryLabel_IsTranslatedOrEnglish(string locale)
    {
        var catalogue = await CreateService(locale).GetCatalogue(1, isAdmin: true);

        var labels = catalogue.Categories.Select(c => c.Label)
            .Concat(catalogue.Comparisons.Select(c => c.Label))
            .Concat(catalogue.Fields.Select(f => f.Label))
            .Concat(catalogue.Fields.Where(f => f.Hint != null).Select(f => f.Hint!))
            .Concat(catalogue.Fields.SelectMany(f => f.Options.Values).Select(o => o.Label))
            .Concat(catalogue.Sorts.Select(s => s.Label));

        Assert.DoesNotContain(labels, label => label.StartsWith("filter-"));
    }

    [Fact]
    public void ComparisonOrder_HasEveryComparisonOnce()
    {
        Assert.Equal(Enum.GetValues<FilterComparison>().Order(), FilterCatalogueService.ComparisonOrder.Order());
    }

    [Fact]
    public async Task Catalogue_FieldsGroupedByCategoryThenLabel()
    {
        var catalogue = await CreateService().GetCatalogue(1, isAdmin: true);

        var expected = catalogue.Fields
            .OrderBy(f => f.Category)
            .ThenBy(f => f.Label, StringComparer.InvariantCultureIgnoreCase)
            .Select(f => f.Key);
        Assert.Equal(expected, catalogue.Fields.Select(f => f.Key));
        Assert.Equal(catalogue.Fields.Select(f => f.Category).Distinct(), catalogue.Categories.Select(c => c.Value));
    }
}
