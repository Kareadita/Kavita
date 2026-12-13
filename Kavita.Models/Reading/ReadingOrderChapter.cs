using System;

namespace Kavita.Models.Reading;
#nullable enable

/// <summary>
/// A chapter's place in its series' reading order with one user's progress on it
/// </summary>
/// <param name="LastReadingProgressUtc">When the user's progress row last changed, <see cref="DateTime.MinValue"/> without one</param>
public sealed record ReadingOrderChapter(int Id, int VolumeId, bool IsSpecial, int Pages, int PagesRead, DateTime LastReadingProgressUtc);
