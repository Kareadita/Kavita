using System;
using System.Collections.Generic;
using System.Linq;
using Kavita.Models.Reading;

namespace Kavita.Services.Reading;

/// <summary>
/// Next, previous and continue over a series' chapters in reading order, see IChapterRepository.GetReadingOrderAsync
/// </summary>
public static class ReadingOrder
{
    /// <returns>-1 when the chapter is last or not in the list</returns>
    public static int Next(IList<ReadingOrderChapter> chapters, int chapterId)
    {
        var index = IndexOf(chapters, chapterId);
        return index >= 0 && index + 1 < chapters.Count ? chapters[index + 1].Id : -1;
    }

    /// <returns>-1 when the chapter is first or not in the list</returns>
    public static int Prev(IList<ReadingOrderChapter> chapters, int chapterId)
    {
        var index = IndexOf(chapters, chapterId);
        return index > 0 ? chapters[index - 1].Id : -1;
    }

    /// <summary>
    /// Picks up from the chapter read last: that chapter while it is unfinished, else the one after it, even when the
    /// one after was read before (a re-read). Chapters marked as read (no session) are skipped. An unread chapter before
    /// it comes first, such as one added to a volume already read. When everything is read, returns the last read chapter
    /// </summary>
    /// <param name="chapters">The chapters in reading order</param>
    /// <param name="lastReadByChapter">When each chapter was last read from reading sessions</param>
    /// <returns>-1 when there are no chapters</returns>
    public static int ContinuePoint(IList<ReadingOrderChapter> chapters, IReadOnlyDictionary<int, DateTime> lastReadByChapter)
    {
        if (chapters.Count == 0) return -1;

        var read = chapters.Where(c => c.PagesRead > 0).ToList();
        if (read.Count == 0) return chapters[0].Id;

        var anchor = read
            .Where(c => lastReadByChapter.ContainsKey(c.Id))
            .MaxBy(c => lastReadByChapter[c.Id]) ?? read[^1];
        var anchorIndex = IndexOf(chapters, anchor.Id);

        var unreadBefore = chapters.Take(anchorIndex).FirstOrDefault(c => c.PagesRead == 0);
        if (unreadBefore != null) return unreadBefore.Id;

        if (anchor.PagesRead < anchor.Pages) return anchor.Id;

        var next = chapters.Skip(anchorIndex + 1).FirstOrDefault(c => !IsOnlyMarkedRead(c, lastReadByChapter));
        if (next != null) return next.Id;

        var unfinished = chapters.FirstOrDefault(c => c.PagesRead < c.Pages && !c.IsSpecial)
                         ?? chapters.FirstOrDefault(c => c.PagesRead < c.Pages)
                         ?? anchor;
        return unfinished.Id;
    }

    private static bool IsOnlyMarkedRead(ReadingOrderChapter chapter, IReadOnlyDictionary<int, DateTime> lastReadByChapter)
    {
        return chapter.PagesRead >= chapter.Pages && !lastReadByChapter.ContainsKey(chapter.Id);
    }

    private static int IndexOf(IList<ReadingOrderChapter> chapters, int chapterId)
    {
        for (var i = 0; i < chapters.Count; i++)
        {
            if (chapters[i].Id == chapterId) return i;
        }

        return -1;
    }
}
