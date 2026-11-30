using System.Globalization;

namespace Cumba.Core.Timers;

/// <summary>
/// A countdown as the Mac writes it ("4:59", "1:29:59"), and when that text next changes, so
/// a view wakes once a second at most, on the second's edge.
/// </summary>
public static class CountdownText
{
    /// <summary>Whole seconds shown for what's left, rounded up: it reads 0:00 only at the end.</summary>
    public static long ShownSeconds(TimeSpan remaining) =>
        remaining.Ticks <= 0 ? 0 : (remaining.Ticks + TimeSpan.TicksPerSecond - 1) / TimeSpan.TicksPerSecond;

    /// <summary>Minutes and seconds, with hours in front from an hour up.</summary>
    public static string Format(TimeSpan remaining)
    {
        var total = ShownSeconds(remaining);
        var hours = total / 3600;
        var minutes = total / 60 % 60;
        var seconds = total % 60;
        return hours > 0
            ? string.Create(CultureInfo.InvariantCulture, $"{hours}:{minutes:00}:{seconds:00}")
            : string.Create(CultureInfo.InvariantCulture, $"{total / 60}:{seconds:00}");
    }

    /// <summary>How long until the shown seconds go down by one; null once it reads 0:00.</summary>
    public static TimeSpan? NextChange(TimeSpan remaining)
    {
        var shown = ShownSeconds(remaining);
        return shown == 0 ? null : TimeSpan.FromTicks(remaining.Ticks - (shown - 1) * TimeSpan.TicksPerSecond);
    }
}
