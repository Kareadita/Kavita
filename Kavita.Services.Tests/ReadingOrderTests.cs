using Kavita.Models.Reading;
using Kavita.Services.Reading;

namespace Kavita.Services.Tests;

public class ReadingOrderTests
{
    private static readonly DateTime Now = new(2026, 12, 11, 21, 0, 0, DateTimeKind.Utc);

    private static ReadingOrderChapter Chapter(int id, int pagesRead, bool isSpecial = false, int pages = 10)
    {
        return new ReadingOrderChapter(id, id, isSpecial, pages, pagesRead);
    }

    private static ReadingOrderChapter[] Chapters(int count, params int[] read)
    {
        return Enumerable.Range(1, count).Select(id => Chapter(id, read.Contains(id) ? 10 : 0)).ToArray();
    }

    /// <summary>
    /// A session per chapter, read in the order given, a day apart
    /// </summary>
    private static Dictionary<int, DateTime> ReadInOrder(params int[] chapterIds)
    {
        return chapterIds
            .Select((id, i) => (id, i))
            .ToDictionary(x => x.id, x => Now.AddDays(x.i - chapterIds.Length));
    }

    [Fact]
    public void ContinuePoint_ReadInOrder_ReturnsNextUnread()
    {
        Assert.Equal(6, ReadingOrder.ContinuePoint(Chapters(10, 1, 2, 3, 4, 5), ReadInOrder(1, 2, 3, 4, 5)));
    }

    [Fact]
    public void ContinuePoint_RereadingSeries_ReturnsNextEvenIfRead()
    {
        // Read the whole series before, now re-reading: finished 3 last night, so 4 is next
        var chapters = Chapters(5, 1, 2, 3, 4, 5);
        var sessions = ReadInOrder(1, 2, 4, 5, 3);

        Assert.Equal(4, ReadingOrder.ContinuePoint(chapters, sessions));
    }

    [Fact]
    public void ContinuePoint_MarkingAnOldChapterRead_DoesNotMoveTheAnchor()
    {
        // Mark as read writes no session, only the progress row changes
        var chapters = Chapters(10, 1, 2, 3, 4, 5);

        Assert.Equal(6, ReadingOrder.ContinuePoint(chapters, ReadInOrder(1, 2, 3, 4, 5)));
    }

    [Fact]
    public void ContinuePoint_MarkingASkippedChapterRead_DoesNotMoveTheAnchor()
    {
        var chapters = Chapters(10, 1, 2, 3, 4, 5);

        Assert.Equal(6, ReadingOrder.ContinuePoint(chapters, ReadInOrder(1, 2, 4, 5)));
    }

    [Fact]
    public void ContinuePoint_ChaptersMarkedReadAfterAnchor_AreSteppedOver()
    {
        var chapters = Chapters(10, 1, 2, 3, 4, 5, 6, 7, 8);

        Assert.Equal(9, ReadingOrder.ContinuePoint(chapters, ReadInOrder(1, 2, 3, 4, 5)));
    }

    [Fact]
    public void ContinuePoint_OnlyMarkedRead_AnchorsOnFurthestWithProgress()
    {
        var chapters = Chapters(5, 1, 2, 3);

        Assert.Equal(4, ReadingOrder.ContinuePoint(chapters, new Dictionary<int, DateTime>()));
    }

    [Fact]
    public void ContinuePoint_AnchorIsLast_FallsBackToFirstUnfinishedNonSpecial()
    {
        var chapters = new[]
        {
            Chapter(1, 10),
            Chapter(2, 4),
            Chapter(3, 10, isSpecial: true),
        };

        Assert.Equal(2, ReadingOrder.ContinuePoint(chapters, ReadInOrder(1, 2, 3)));
    }

    [Fact]
    public void ContinuePoint_EverythingRead_StaysOnLastReadChapter()
    {
        var chapters = Chapters(3, 1, 2, 3);

        Assert.Equal(3, ReadingOrder.ContinuePoint(chapters, ReadInOrder(1, 2, 3)));
    }

    [Fact]
    public void ContinuePoint_EverythingRead_TrailingMarkedReadChapters_StaysOnLastSessionChapter()
    {
        var chapters = Chapters(3, 1, 2, 3);

        Assert.Equal(2, ReadingOrder.ContinuePoint(chapters, ReadInOrder(1, 2)));
    }

    [Fact]
    public void ContinuePoint_OlderPartlyReadChapter_LosesToNewerAnchor()
    {
        var chapters = new[]
        {
            Chapter(1, 4),
            Chapter(2, 10),
            Chapter(3, 10),
            Chapter(4, 10),
        };

        Assert.Equal(4, ReadingOrder.ContinuePoint(chapters, ReadInOrder(1, 4, 2, 3)));
    }

    [Fact]
    public void ContinuePoint_IgnoresMarkedUnreadChapters()
    {
        // 3 and 4 were read last, then marked unread: their sessions are the newest but they hold no pages
        var chapters = Chapters(4, 1, 2);

        Assert.Equal(3, ReadingOrder.ContinuePoint(chapters, ReadInOrder(1, 2, 3, 4)));
    }
}
