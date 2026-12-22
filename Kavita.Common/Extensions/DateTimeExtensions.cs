using System;

#nullable enable

namespace Kavita.Common.Extensions;

public static class DateTimeExtensions
{
    /// <summary>
    /// <para>Truncates a DateTime to a specified resolution.</para>
    /// <para>A convenient source for resolution is TimeSpan.TicksPerXXXX constants.</para>
    /// </summary>
    /// <param name="date">The DateTime object to truncate</param>
    /// <param name="resolution">e.g. to round to nearest second, TimeSpan.TicksPerSecond</param>
    /// <returns>Truncated DateTime</returns>
    public static DateTime Truncate(this DateTime date, long resolution)
    {
        return new DateTime(date.Ticks - (date.Ticks % resolution), date.Kind);
    }

    public static DateTime StartOfWeek(this DateTime dt, DayOfWeek startOfWeek)
    {
        int diff = (7 + (dt.DayOfWeek - startOfWeek)) % 7;
        return dt.AddDays(-1 * diff).Date;
    }

    public static DateTime StartOfMonth(this DateTime date)
    {
        return new DateTime(date.Year, date.Month, 1, 0, 0, 0, date.Kind);
    }

    public static DateTime ToUtcSafe(this DateTime dateTime, TimeZoneInfo? timeZone = null)
    {
        if (dateTime.Kind == DateTimeKind.Utc) return dateTime;

        timeZone ??= TimeZoneInfo.Local;
        var wallClock = DateTime.SpecifyKind(dateTime, DateTimeKind.Unspecified);

        if (!timeZone.IsInvalidTime(wallClock))
        {
            return TimeZoneInfo.ConvertTimeToUtc(wallClock, timeZone);
        }

        // Default to simply offset
        return DateTime.SpecifyKind(wallClock - timeZone.GetUtcOffset(wallClock), DateTimeKind.Utc);
    }
}
