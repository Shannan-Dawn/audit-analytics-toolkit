using AuditAnalytics.Core.Detection;
using AuditAnalytics.Core.Ledger;
using static AuditAnalytics.Core.Tests.Detection.TestEntries;

namespace AuditAnalytics.Core.Tests.Detection;

public sealed class ThresholdHuggingDetectorTests
{
    private readonly ThresholdHuggingDetector _detector = new(ThresholdHuggingOptions.Default);

    [Theory]
    [InlineData("4750.00", true)]   // exactly 95%: lower bound is inclusive
    [InlineData("4749.99", false)]
    [InlineData("4999.99", true)]
    [InlineData("5000.00", false)]  // at the limit: approval was required, nothing escaped
    [InlineData("24000.00", true)]  // 96% of the 25,000 limit
    public void Flags_manual_amounts_in_the_band_just_below_a_limit(string amount, bool flagged)
    {
        var result = _detector.Run([Entry(decimal.Parse(amount, System.Globalization.CultureInfo.InvariantCulture))]);

        result.Findings.Should().HaveCount(flagged ? 1 : 0);
    }

    [Fact]
    public void Ignores_automated_entries_and_other_series()
    {
        var result = _detector.Run([Entry(4_990m, DocumentSeries.SI), Entry(4_990m, DocumentSeries.PP)]);

        result.Findings.Should().BeEmpty();
        result.PopulationCount.Should().Be(0);
    }

    [Fact]
    public void Reason_states_amount_share_and_limit_and_closer_means_higher_score()
    {
        var result = _detector.Run([Entry(4_800m, id: "A"), Entry(4_990m, id: "B")]);

        result.Findings.Select(f => f.EntryIds.Single()).Should().Equal("B", "A");
        result.Findings[0].Reason.Should().Be("Amount 4,990.00 is 99.8% of the 5,000.00 approval limit.");
    }
}

public sealed class OffHoursPostingDetectorTests
{
    private readonly OffHoursPostingDetector _detector = new();

    [Fact]
    public void Flags_manual_entries_posted_on_weekends_and_holidays()
    {
        var result = _detector.Run(
        [
            Entry(100m, date: "2025-06-07", id: "SAT"),   // Saturday
            Entry(100m, date: "2025-06-09", id: "HOL"),   // Whit Monday
            Entry(100m, date: "2025-06-06", id: "FRI"),   // Friday
        ]);

        result.Findings.Select(f => f.EntryIds.Single()).Should().BeEquivalentTo(["SAT", "HOL"]);
        result.Findings.Single(f => f.EntryIds[0] == "HOL").Reason.Should().Be("Manual entry posted on Monday 2025-06-09, a Belgian public holiday.");
        result.Findings.Single(f => f.EntryIds[0] == "SAT").Reason.Should().Be("Manual entry posted on Saturday 2025-06-07.");
    }

    [Fact]
    public void Ignores_automated_entries()
    {
        var result = _detector.Run([Entry(100m, DocumentSeries.SI, date: "2025-06-07")]);

        result.Findings.Should().BeEmpty();
    }
}

public sealed class RoundAmountDetectorTests
{
    private readonly RoundAmountDetector _detector = new(RoundAmountOptions.Default);

    [Theory]
    [InlineData("3000.00", 1.0)]
    [InlineData("3100.00", 0.5)]
    public void Flags_round_amounts_and_scores_thousands_higher(string amount, double score)
    {
        var result = _detector.Run([Entry(decimal.Parse(amount, System.Globalization.CultureInfo.InvariantCulture), DocumentSeries.JV)]);

        result.Findings.Should().ContainSingle().Which.Score.Should().Be(score);
    }

    [Theory]
    [InlineData("3150.00")]  // not a multiple of 100
    [InlineData("900.00")]   // below the minimum amount
    [InlineData("1000.50")]  // has cents
    public void Does_not_flag_non_round_or_small_amounts(string amount)
    {
        var result = _detector.Run([Entry(decimal.Parse(amount, System.Globalization.CultureInfo.InvariantCulture), DocumentSeries.JV)]);

        result.Findings.Should().BeEmpty();
    }

    [Fact]
    public void Ignores_automated_entries()
    {
        _detector.Run([Entry(5_000m, DocumentSeries.DP)]).Findings.Should().BeEmpty();
    }
}
