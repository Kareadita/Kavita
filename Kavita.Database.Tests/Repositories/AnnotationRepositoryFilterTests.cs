using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Kavita.API.Database;
using Kavita.Common.Helpers;
using Kavita.Database.Extensions;
using Kavita.Database.Extensions.Filters.v3;
using Kavita.Models.Builders;
using Kavita.Models.DTOs.Filtering.v2;
using Kavita.Models.DTOs.Filtering.v2.FilterFields;
using Kavita.Models.DTOs.Filtering.v2.Requests;
using Kavita.Models.DTOs.Filtering.v2.SortFields;
using Kavita.Models.DTOs.Filtering.v3;
using Kavita.Models.Entities;
using Kavita.Models.Entities.User;
using Kavita.Services.Builders;
using Kavita.Services.Helpers.SmartFilter;
using Microsoft.EntityFrameworkCore;
using Xunit;
using Xunit.Abstractions;

namespace Kavita.Database.Tests.Repositories;

public class AnnotationRepositoryFilterTests(ITestOutputHelper outputHelper) : AbstractDbTest(outputHelper)
{
    private async Task<AnnotationTestData> Setup()
    {
        var (unitOfWork, context, _) = await CreateDatabase();

        var libA = new LibraryBuilder("A")
            .WithSeries(Series("Batman"))
            .WithSeries(Series("Superman"))
            .Build();
        var libB = new LibraryBuilder("B").WithSeries(Series("Hidden")).Build();
        context.Library.AddRange(libA, libB);
        await context.SaveChangesAsync();

        var reader = new AppUserBuilder("reader", "reader@example.com").WithLibrary(libA).Build();
        reader.UserPreferences.SocialPreferences.ViewOtherAnnotations = true;
        var sharer = new AppUserBuilder("sharer", "sharer@example.com").WithLibrary(libA).WithLibrary(libB).Build();
        sharer.UserPreferences.SocialPreferences.ShareAnnotations = true;
        var privateUser = new AppUserBuilder("private", "private@example.com").WithLibrary(libA).Build();
        context.AppUser.AddRange(reader, sharer, privateUser);
        await context.SaveChangesAsync();

        var batman = libA.Series.First(s => s.Name == "Batman");
        var superman = libA.Series.First(s => s.Name == "Superman");
        var hidden = libB.Series.First();

        context.AppUserAnnotation.AddRange(
            Annotation("Mine batman", reader.Id, batman, slot: 1),
            Annotation("Mine superman spoiler", reader.Id, superman, spoiler: true),
            Annotation("Shared batman", sharer.Id, batman, slot: 1, likes: [reader.Id]),
            Annotation("Shared hidden", sharer.Id, hidden),
            Annotation("Shared superman slot 2", sharer.Id, superman, slot: 2),
            Annotation("Private batman", privateUser.Id, batman));
        await context.SaveChangesAsync();

        return new AnnotationTestData(unitOfWork, reader.Id, batman.Id);
    }

    private static Series Series(string name)
    {
        return new SeriesBuilder(name)
            .WithVolume(new VolumeBuilder("1").WithChapter(new ChapterBuilder("1").Build()).Build())
            .Build();
    }

    private static AppUserAnnotation Annotation(string text, int userId, Series series, int slot = 0, bool spoiler = false,
        List<int>? likes = null)
    {
        var chapter = series.Volumes[0].Chapters[0];
        return new AppUserAnnotation
        {
            XPath = "/p[1]",
            SelectedText = text,
            LibraryId = series.LibraryId,
            SeriesId = series.Id,
            VolumeId = chapter.VolumeId,
            ChapterId = chapter.Id,
            AppUserId = userId,
            SelectedSlotIndex = slot,
            ContainsSpoiler = spoiler,
            Likes = likes ?? [],
        };
    }

    private static async Task<List<string>> RunV2(AnnotationTestData data, FilterCombination combination,
        params AnnotationFilterStatementDto[] statements)
    {
        var filter = new AnnotationFilterDto { Combination = combination, Statements = [.. statements] };
        return await Run(data, new FilterV3RequestDto { Filter = FilterV2ToV3Converter.Convert(filter) });
    }

    private static Task<List<string>> RunFilter(AnnotationTestData data, FilterCombination combination, params FilterNodeDto[] rules)
    {
        return Run(data, new FilterV3RequestDto
        {
            Filter = new FilterV3Dto
            {
                Entity = FilterEntityType.Annotation,
                Root = new FilterGroupDto { Op = combination, Children = [.. rules] },
            },
        });
    }

    private static async Task<List<string>> Run(AnnotationTestData data, FilterV3RequestDto request)
    {
        var result = await data.UnitOfWork.AnnotationRepository.GetAnnotationDtos(data.ReaderId, request, new UserParams());

        return result.Select(a => a.SelectedText).Order().ToList();
    }

    private static AnnotationFilterStatementDto Statement(AnnotationFilterField field, FilterComparison comparison, object value)
    {
        return new AnnotationFilterStatementDto { Field = field, Comparison = comparison, Value = value.ToString()! };
    }

    [Fact]
    public async Task V2_NoStatements_OwnAndSharedInVisibleLibraries()
    {
        var data = await Setup();

        Assert.Equal(["Mine batman", "Mine superman spoiler", "Shared batman", "Shared superman slot 2"], await RunV2(data, FilterCombination.And));
    }

    [Fact]
    public async Task V2_And_SeriesAndSelection_ReturnsBoth()
    {
        var data = await Setup();

        var texts = await RunV2(data, FilterCombination.And,
            Statement(AnnotationFilterField.Series, FilterComparison.Contains, data.BatmanId),
            Statement(AnnotationFilterField.Selection, FilterComparison.Matches, "Shared"));

        Assert.Equal(["Shared batman"], texts);
    }

    [Fact]
    public async Task V2_Or_SpoilerHiddenOrLiked_ReturnsEither()
    {
        var data = await Setup();

        var texts = await RunV2(data, FilterCombination.Or,
            Statement(AnnotationFilterField.Selection, FilterComparison.Matches, "superman"),
            Statement(AnnotationFilterField.LikedBy, FilterComparison.Contains, data.ReaderId));

        Assert.Equal(["Mine superman spoiler", "Shared batman", "Shared superman slot 2"], texts);
    }

    [Fact]
    public async Task V2_Spoiler_HidesSpoilers()
    {
        var data = await Setup();

        var texts = await RunV2(data, FilterCombination.And, Statement(AnnotationFilterField.Spoiler, FilterComparison.Equal, true));

        Assert.Equal(["Mine batman", "Shared batman", "Shared superman slot 2"], texts);
    }

    [Fact]
    public async Task V2_HighlightSlot_OnlyOwnAnnotations()
    {
        var data = await Setup();

        var texts = await RunV2(data, FilterCombination.And, Statement(AnnotationFilterField.HighlightSlot, FilterComparison.Contains, 1));

        Assert.Equal(["Mine batman"], texts);
    }

    [Fact]
    public async Task V3_HighlightSlotInOr_OnlyOwnSlots()
    {
        var data = await Setup();

        var texts = await RunFilter(data, FilterCombination.Or,
            AnnotationFieldKeys.Rule(AnnotationFilterField.HighlightSlot, FilterComparison.Contains, "1"),
            AnnotationFieldKeys.Rule(AnnotationFilterField.Selection, FilterComparison.Matches, "Shared batman"));

        Assert.Equal(["Mine batman", "Shared batman"], texts);
    }

    [Fact]
    public async Task V3_HighlightSlotNotContains_StillOnlyOwn()
    {
        var data = await Setup();

        var texts = await RunFilter(data, FilterCombination.And,
            AnnotationFieldKeys.Rule(AnnotationFilterField.HighlightSlot, FilterComparison.NotContains, "1"));

        Assert.Equal(["Mine superman spoiler"], texts);
    }

    [Fact]
    public async Task V3_SpoilerTrue_MatchesSpoilers()
    {
        var data = await Setup();

        var texts = await RunFilter(data, FilterCombination.And,
            AnnotationFieldKeys.Rule(AnnotationFilterField.Spoiler, FilterComparison.Equal, "true"));

        Assert.Equal(["Mine superman spoiler"], texts);
    }

    /// <summary>
    /// Each key is written as "title size text", with the text of the annotation the list has at the key's position
    /// </summary>
    [Theory]
    [InlineData(AnnotationSortField.Created, "2024-01 2 Mine batman, 2024-02 1 Shared batman, 2025-01 1 Shared superman slot 2",
        "2025-01 1 Shared superman slot 2, 2024-02 1 Shared batman, 2024-01 2 Mine superman spoiler")]
    [InlineData(AnnotationSortField.LastModified, "2024-01 2 Mine batman, 2024-02 1 Shared batman, 2025-01 1 Shared superman slot 2",
        "2025-01 1 Shared superman slot 2, 2024-02 1 Shared batman, 2024-01 2 Mine superman spoiler")]
    [InlineData(AnnotationSortField.Owner, "R 2 Mine batman, S 2 Shared batman", "S 2 Shared batman, R 2 Mine batman")]
    [InlineData(AnnotationSortField.Color, "", "")]
    public async Task JumpKeys_StartWhereTheListHasThem(AnnotationSortField field, string ascending, string descending)
    {
        var data = await Setup();
        var context = data.UnitOfWork.DataContext;
        await SetDate("Mine batman", new DateTime(2024, 1, 3));
        await SetDate("Mine superman spoiler", new DateTime(2024, 1, 20));
        await SetDate("Shared batman", new DateTime(2024, 2, 1));
        await SetDate("Shared superman slot 2", new DateTime(2025, 1, 1));
        // "S" sorts before "r" unless case is ignored
        await context.AppUser.Where(u => u.UserName == "sharer").ExecuteUpdateAsync(set => set.SetProperty(u => u.UserName, "Sharer"));

        Assert.Equal(ascending, await Keys(true));
        Assert.Equal(descending, await Keys(false));

        async Task<string> Keys(bool isAscending)
        {
            var request = new FilterV3RequestDto
            {
                Filter = new FilterV3Dto { Entity = FilterEntityType.Annotation, Sort = AnnotationFieldKeys.Sort(field, isAscending) },
            };
            var keys = await data.UnitOfWork.AnnotationRepository.GetFilterJumpKeysAsync(data.ReaderId, request);
            var rows = await data.UnitOfWork.AnnotationRepository.GetAnnotationDtos(data.ReaderId, request, new UserParams());

            return string.Join(", ", keys.Select(k => $"{k.Title} {k.Size} {rows[k.StartIndex].SelectedText}"));
        }

        Task SetDate(string text, DateTime date) => context.AppUserAnnotation
            .Where(a => a.SelectedText == text)
            .ExecuteUpdateAsync(set => set.SetProperty(a => a.CreatedUtc, date).SetProperty(a => a.LastModifiedUtc, date));
    }

    [Fact]
    public async Task JumpKeys_KnowEverySort()
    {
        var data = await Setup();

        foreach (var field in Enum.GetValues<AnnotationSortField>())
        {
            await data.UnitOfWork.DataContext.AppUserAnnotation.ToJumpKeysAsync(field, true, 0);
        }
    }

    private sealed record AnnotationTestData(IUnitOfWork UnitOfWork, int ReaderId, int BatmanId);
}
