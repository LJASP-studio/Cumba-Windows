namespace Cumba.Core.Ics;

/// <summary>The dates one period of a rule gives: a day, a week, a month or a year.</summary>
public sealed partial class RecurrenceRule
{
    /// <summary>How many periods lie between DTSTART's and the target's.</summary>
    private long PeriodIndex(DateTime start, DateTime target) => Frequency switch
    {
        Frequency.Daily => (long)(target.Date - start.Date).TotalDays / Interval,
        Frequency.Weekly => (long)(WeekOf(target) - WeekOf(start)).TotalDays / 7 / Interval,
        Frequency.Monthly => ((target.Year - start.Year) * 12L + target.Month - start.Month) / Interval,
        _ => (target.Year - start.Year) / (long)Interval,
    };

    /// <summary>The dates of one period, sorted; null past the calendar's end.</summary>
    private List<DateTime>? Dates(DateTime start, long period)
    {
        var steps = period * Interval;
        List<DateTime> dates;
        switch (Frequency)
        {
            case Frequency.Daily:
            {
                if (steps > 2_000_000)
                {
                    return null;
                }
                var day = start.Date.AddDays(steps);
                if (day.Year > 9000)
                {
                    return null;
                }
                dates = MatchesFilters(day) ? [day] : [];
                break;
            }
            case Frequency.Weekly:
            {
                if (steps > 300_000)
                {
                    return null;
                }
                var week = WeekOf(start).AddDays(7 * steps);
                if (week.Year > 9000)
                {
                    return null;
                }
                var days = ByDay.Count > 0 ? ByDay.Select(d => d.Day).Distinct() : [start.DayOfWeek];
                dates = days.Select(d => week.AddDays(((int)d - (int)WeekStart + 7) % 7))
                    .Where(d => ByMonth.Count == 0 || ByMonth.Contains(d.Month))
                    .ToList();
                break;
            }
            case Frequency.Monthly:
            {
                var index = start.Year * 12L + start.Month - 1 + steps;
                if (index / 12 > 9000)
                {
                    return null;
                }
                var month = new DateTime((int)(index / 12), (int)(index % 12) + 1, 1);
                dates = ByMonth.Count > 0 && !ByMonth.Contains(month.Month) ? [] : InMonth(month, start.Day);
                break;
            }
            default:
            {
                var year = start.Year + steps;
                if (year > 9000)
                {
                    return null;
                }
                dates = InYear((int)year, start);
                break;
            }
        }
        dates.Sort();
        return BySetPos.Count > 0 ? SetPositions(dates.Distinct().ToList()) : dates.Distinct().ToList();
    }

    /// <summary>DAILY limits by BYMONTH, BYMONTHDAY and BYDAY (ordinals don't apply to days).</summary>
    private bool MatchesFilters(DateTime day) =>
        (ByMonth.Count == 0 || ByMonth.Contains(day.Month))
        && (ByMonthDay.Count == 0 || ByMonthDay.Any(d => IsMonthDay(day, d)))
        && (ByDay.Count == 0 || ByDay.Any(d => d.Day == day.DayOfWeek));

    /// <summary>A month's dates: BYMONTHDAY (limited by BYDAY), else BYDAY, else DTSTART's day.</summary>
    private List<DateTime> InMonth(DateTime month, int startDay)
    {
        var next = month.AddMonths(1);
        if (ByMonthDay.Count > 0)
        {
            return MonthDays(month)
                .Where(d => ByDay.Count == 0 || ByDay.Any(w => w.Day == d.DayOfWeek))
                .ToList();
        }
        if (ByDay.Count > 0)
        {
            return ByDay.SelectMany(w => Weekdays(month, next, w)).ToList();
        }
        return startDay <= DateTime.DaysInMonth(month.Year, month.Month) ? [month.AddDays(startDay - 1)] : [];
    }

    /// <summary>A year's dates: in BYMONTH's months (or DTSTART's), or BYDAY across the whole year.</summary>
    private List<DateTime> InYear(int year, DateTime start)
    {
        if (ByMonth.Count == 0 && ByMonthDay.Count == 0 && ByDay.Count > 0)
        {
            var january = new DateTime(year, 1, 1);
            return ByDay.SelectMany(w => Weekdays(january, january.AddYears(1), w)).ToList();
        }
        var months = ByMonth.Count > 0 ? ByMonth : [start.Month];
        return months.Distinct().SelectMany(m => InMonth(new DateTime(year, m, 1), start.Day)).ToList();
    }

    private IEnumerable<DateTime> MonthDays(DateTime month)
    {
        var length = DateTime.DaysInMonth(month.Year, month.Month);
        foreach (var d in ByMonthDay)
        {
            var day = d > 0 ? d : length + d + 1;
            if (day >= 1 && day <= length)
            {
                yield return month.AddDays(day - 1);
            }
        }
    }

    private static bool IsMonthDay(DateTime day, int value)
    {
        var length = DateTime.DaysInMonth(day.Year, day.Month);
        return value > 0 ? day.Day == value : day.Day == length + value + 1;
    }

    /// <summary>Every such weekday from <paramref name="from"/> up to <paramref name="until"/>, or the nth one.</summary>
    private static IEnumerable<DateTime> Weekdays(DateTime from, DateTime until, WeekdayNum weekday)
    {
        var all = new List<DateTime>();
        for (var d = from.AddDays(((int)weekday.Day - (int)from.DayOfWeek + 7) % 7); d < until; d = d.AddDays(7))
        {
            all.Add(d);
        }
        if (weekday.Ordinal == 0)
        {
            return all;
        }
        var index = weekday.Ordinal > 0 ? weekday.Ordinal - 1 : all.Count + weekday.Ordinal;
        return index >= 0 && index < all.Count ? [all[index]] : [];
    }

    /// <summary>BYSETPOS: the nth (or nth from the end) of a period's sorted dates.</summary>
    private List<DateTime> SetPositions(List<DateTime> dates)
    {
        var picked = new List<DateTime>();
        foreach (var position in BySetPos)
        {
            var index = position > 0 ? position - 1 : dates.Count + position;
            if (index >= 0 && index < dates.Count)
            {
                picked.Add(dates[index]);
            }
        }
        return picked.Distinct().Order().ToList();
    }

    private DateTime WeekOf(DateTime day) => day.Date.AddDays(-(((int)day.DayOfWeek - (int)WeekStart + 7) % 7));
}
