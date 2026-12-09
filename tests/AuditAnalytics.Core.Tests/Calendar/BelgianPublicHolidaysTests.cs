using AuditAnalytics.Core.Calendar;

namespace AuditAnalytics.Core.Tests.Calendar;

public sealed class BelgianPublicHolidaysTests
{
    // Reference Easter dates, including the edge cases of the algorithm's
    // range in recent history (earliest 22 March is rare; 2008 is 23 March,
    // 2038 is 25 April, the latest possible date).
    [Theory]
    [InlineData(2008, 3, 23)]
    [InlineData(2011, 4, 24)]
    [InlineData(2024, 3, 31)]
    [InlineData(2025, 4, 20)]
    [InlineData(2026, 4, 5)]
    [InlineData(2038, 4, 25)]
    public void EasterSunday_matches_known_dates(int year, int month, int day)
    {
        BelgianPublicHolidays.EasterSunday(year).Should().Be(new DateOnly(year, month, day));
    }

    [Fact]
    public void ForYear_2025_returns_the_ten_national_holidays()
    {
        var expected = new[]
        {
            new DateOnly(2025, 1, 1),   // New Year's Day
            new DateOnly(2025, 4, 21),  // Easter Monday (Easter + 1)
            new DateOnly(2025, 5, 1),   // Labour Day
            new DateOnly(2025, 5, 29),  // Ascension Day (Easter + 39)
            new DateOnly(2025, 6, 9),   // Whit Monday (Easter + 50)
            new DateOnly(2025, 7, 21),  // National Day
            new DateOnly(2025, 8, 15),  // Assumption
            new DateOnly(2025, 11, 1),  // All Saints' Day
            new DateOnly(2025, 11, 11), // Armistice Day
            new DateOnly(2025, 12, 25), // Christmas Day
        };

        BelgianPublicHolidays.ForYear(2025).Should().Equal(expected);
    }

    [Theory]
    [InlineData(2025, 6, 9, true)]   // Whit Monday
    [InlineData(2025, 6, 10, false)] // ordinary Tuesday
    [InlineData(2025, 12, 26, false)] // Boxing Day is not a Belgian public holiday
    public void IsHoliday_recognises_holidays_only(int year, int month, int day, bool expected)
    {
        BelgianPublicHolidays.IsHoliday(new DateOnly(year, month, day)).Should().Be(expected);
    }

    [Theory]
    [InlineData(1582)]
    [InlineData(10000)]
    public void EasterSunday_rejects_years_outside_the_Gregorian_range(int year)
    {
        var act = () => BelgianPublicHolidays.EasterSunday(year);

        act.Should().Throw<ArgumentOutOfRangeException>();
    }
}
