using AuditAnalytics.Core.Calendar;

namespace AuditAnalytics.Core.Tests.Calendar;

public sealed class BelgianWorkingDaysTests
{
    [Theory]
    [InlineData(2025, 6, 6, true)]    // Friday
    [InlineData(2025, 6, 7, false)]   // Saturday
    [InlineData(2025, 6, 8, false)]   // Sunday
    [InlineData(2025, 6, 9, false)]   // Whit Monday (holiday)
    [InlineData(2025, 6, 10, true)]   // Tuesday
    public void IsWorkingDay_excludes_weekends_and_public_holidays(int y, int m, int d, bool expected)
    {
        BelgianWorkingDays.IsWorkingDay(new DateOnly(y, m, d)).Should().Be(expected);
    }

    [Fact]
    public void OnOrAfter_skips_a_long_weekend()
    {
        // Saturday 7 June 2025 -> Sunday -> Whit Monday -> Tuesday 10 June.
        BelgianWorkingDays.OnOrAfter(new DateOnly(2025, 6, 7)).Should().Be(new DateOnly(2025, 6, 10));
    }

    [Fact]
    public void OnOrBefore_returns_the_day_itself_when_it_is_a_working_day()
    {
        BelgianWorkingDays.OnOrBefore(new DateOnly(2025, 6, 6)).Should().Be(new DateOnly(2025, 6, 6));
    }

    [Fact]
    public void AddWorkingDays_counts_only_working_days()
    {
        // Friday 6 June + 1 working day = Tuesday 10 June (weekend + Whit Monday skipped).
        BelgianWorkingDays.AddWorkingDays(new DateOnly(2025, 6, 6), 1).Should().Be(new DateOnly(2025, 6, 10));
        BelgianWorkingDays.AddWorkingDays(new DateOnly(2025, 6, 6), 0).Should().Be(new DateOnly(2025, 6, 6));
    }

    [Fact]
    public void LastWorkingDayOfMonth_handles_month_ending_on_a_weekend()
    {
        // 31 May 2025 is a Saturday.
        BelgianWorkingDays.LastOfMonth(2025, 5).Should().Be(new DateOnly(2025, 5, 30));
    }

    [Fact]
    public void Year_2025_has_252_working_days()
    {
        // 2025 has 261 weekdays. Nine of the ten holidays fall on a weekday
        // (1 Nov 2025 is a Saturday), so 261 - 9 = 252.
        BelgianWorkingDays.InYear(2025).Should().HaveCount(252);
    }
}
