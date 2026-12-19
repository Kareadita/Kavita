using Kavita.Common.Extensions;

namespace Kavita.Common.Tests.Extensions;

public class DateTimeExtensionsTests
{
    private static readonly TimeZoneInfo NewYork = TimeZoneInfo.FindSystemTimeZoneById("America/New_York");

    [Fact]
    public void ToUtcSafe_DoesNotThrow_InSpringForwardGap()
    {
        // 2025-03-09 02:00 EST jumps to 03:00 EDT, so 02:30 never happened
        var inGap = new DateTime(2025, 3, 9, 2, 30, 0, DateTimeKind.Unspecified);
        Assert.True(NewYork.IsInvalidTime(inGap));
        Assert.Throws<ArgumentException>(() => TimeZoneInfo.ConvertTimeToUtc(inGap, NewYork));

        var result = inGap.ToUtcSafe(NewYork);

        // Pre-jump offset (-05:00) is used, landing on 03:30 EDT
        Assert.Equal(new DateTime(2025, 3, 9, 7, 30, 0, DateTimeKind.Utc), result);
        Assert.Equal(DateTimeKind.Utc, result.Kind);
    }
}
