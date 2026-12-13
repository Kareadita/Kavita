using Kavita.Models.Reading;
using Kavita.Services.Reading;

namespace Kavita.Services.Tests;

public class ReadingOrderTests
{
    private static readonly DateTime Now = new(2026, 12, 11, 21, 0, 0, DateTimeKind.Utc);

    private static ReadingOrderChapter Chapter(int id, int pagesRead, DateTime? readAt = null, bool isSpecial = false, int pages = 10)
    {
        return new ReadingOrderChapter(id, id, isSpecial, pages, pagesRead, readAt ?? DateTime.MinValue);
    }

    [Fact]
    public void ContinuePoint_BulkMarkAsRead_AnchorsOnLastInReadingOrder()
    {
        // Mark volumes 1-3 as read stamps them microseconds apart, here in the reverse of reading order
        var chapters = new[]
        {
            Chapter(1, 10, Now.AddTicks(30)),
            Chapter(2, 10, Now.AddTicks(20)),
            Chapter(3, 10, Now.AddTicks(10)),
            Chapter(4, 0),
            Chapter(5, 0),
        };

        Assert.Equal(4, ReadingOrder.ContinuePoint(chapters));
    }

    [Fact]
    public void ContinuePoint_AnchorIsLast_FallsBackToFirstUnfinishedNonSpecial()
    {
        var chapters = new[]
        {
            Chapter(1, 10, Now.AddDays(-30)),
            Chapter(2, 4, Now.AddDays(-30)),
            Chapter(3, 10, Now, isSpecial: true),
        };

        Assert.Equal(2, ReadingOrder.ContinuePoint(chapters));
    }

    [Fact]
    public void ContinuePoint_OlderPartlyReadChapter_LosesToNewerAnchor()
    {
        var chapters = new[]
        {
            Chapter(1, 4, Now.AddDays(-300)),
            Chapter(2, 10, Now.AddDays(-1)),
            Chapter(3, 10, Now),
            Chapter(4, 10, Now.AddDays(-300)),
        };

        Assert.Equal(4, ReadingOrder.ContinuePoint(chapters));
    }

    [Fact]
    public void ContinuePoint_IgnoresMarkedUnreadRows()
    {
        // Volumes 3 and 4 were just marked unread: their rows are the newest but hold no pages
        var chapters = new[]
        {
            Chapter(1, 10, Now.AddDays(-30)),
            Chapter(2, 10, Now.AddDays(-29)),
            Chapter(3, 0, Now),
            Chapter(4, 0, Now),
        };

        Assert.Equal(3, ReadingOrder.ContinuePoint(chapters));
    }
}
