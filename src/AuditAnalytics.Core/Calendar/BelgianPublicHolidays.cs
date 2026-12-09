namespace AuditAnalytics.Core.Calendar;

/// <summary>
/// Belgian national public holidays (ten per year). Regional holidays and
/// bank holidays are out of scope; see docs/DECISIONS.md ADR-0007.
/// </summary>
public static class BelgianPublicHolidays
{
    private const int FirstGregorianYear = 1583;
    private const int LastSupportedYear = 9999;

    /// <summary>
    /// Easter Sunday in the Gregorian calendar, using the anonymous Gregorian
    /// algorithm (Meeus/Jones/Butcher). Pure integer arithmetic, no lookup table.
    /// </summary>
    public static DateOnly EasterSunday(int year)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(year, FirstGregorianYear);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(year, LastSupportedYear);

        var a = year % 19;                 // position in the 19-year lunar cycle
        var b = year / 100;                // century
        var c = year % 100;                // year within the century
        var d = b / 4;
        var e = b % 4;
        var f = (b + 8) / 25;
        var g = (b - f + 1) / 3;
        var h = ((19 * a) + b - d - g + 15) % 30;   // days from 21 March to the Paschal full moon (approx.)
        var i = c / 4;
        var k = c % 4;
        var l = (32 + (2 * e) + (2 * i) - h - k) % 7; // days from the full moon to the next Sunday
        var m = (a + (11 * h) + (22 * l)) / 451;
        var month = (h + l - (7 * m) + 114) / 31;
        var day = ((h + l - (7 * m) + 114) % 31) + 1;

        return new DateOnly(year, month, day);
    }

    /// <summary>The ten national public holidays of <paramref name="year"/>, in date order.</summary>
    public static IReadOnlyList<DateOnly> ForYear(int year)
    {
        var easter = EasterSunday(year);

        DateOnly[] holidays =
        [
            new(year, 1, 1),        // New Year's Day
            easter.AddDays(1),      // Easter Monday
            new(year, 5, 1),        // Labour Day
            easter.AddDays(39),     // Ascension Day
            easter.AddDays(50),     // Whit Monday
            new(year, 7, 21),       // National Day
            new(year, 8, 15),       // Assumption
            new(year, 11, 1),       // All Saints' Day
            new(year, 11, 11),      // Armistice Day
            new(year, 12, 25),      // Christmas Day
        ];

        // Easter-based holidays can move relative to 1 May, so sort explicitly.
        Array.Sort(holidays);
        return holidays;
    }

    public static bool IsHoliday(DateOnly date) => ForYear(date.Year).Contains(date);
}
