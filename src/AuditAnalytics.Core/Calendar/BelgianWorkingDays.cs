using System.Collections.Concurrent;
using System.Collections.Frozen;

namespace AuditAnalytics.Core.Calendar;

/// <summary>Working days: Monday to Friday, excluding Belgian national public holidays.</summary>
public static class BelgianWorkingDays
{
    private static readonly ConcurrentDictionary<int, FrozenSet<DateOnly>> _holidaysByYear = new();

    public static bool IsWorkingDay(DateOnly date) =>
        date.DayOfWeek is not (DayOfWeek.Saturday or DayOfWeek.Sunday)
        && !_holidaysByYear.GetOrAdd(date.Year, y => BelgianPublicHolidays.ForYear(y).ToFrozenSet()).Contains(date);

    public static DateOnly OnOrAfter(DateOnly date)
    {
        while (!IsWorkingDay(date))
        {
            date = date.AddDays(1);
        }

        return date;
    }

    public static DateOnly OnOrBefore(DateOnly date)
    {
        while (!IsWorkingDay(date))
        {
            date = date.AddDays(-1);
        }

        return date;
    }

    /// <summary>Moves forward by <paramref name="count"/> working days, starting from a working day.</summary>
    public static DateOnly AddWorkingDays(DateOnly start, int count)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(count);
        var date = OnOrAfter(start);
        for (var i = 0; i < count; i++)
        {
            date = OnOrAfter(date.AddDays(1));
        }

        return date;
    }

    public static DateOnly LastOfMonth(int year, int month) =>
        OnOrBefore(new DateOnly(year, month, DateTime.DaysInMonth(year, month)));

    public static DateOnly FirstOfMonth(int year, int month) => OnOrAfter(new DateOnly(year, month, 1));

    public static IReadOnlyList<DateOnly> InYear(int year)
    {
        var days = new List<DateOnly>(260);
        for (var d = new DateOnly(year, 1, 1); d.Year == year; d = d.AddDays(1))
        {
            if (IsWorkingDay(d))
            {
                days.Add(d);
            }
        }

        return days;
    }
}
