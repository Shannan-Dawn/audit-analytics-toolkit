using AuditAnalytics.Core.Detection;
using AuditAnalytics.Core.Ledger;
using static AuditAnalytics.Core.Tests.Detection.TestEntries;

namespace AuditAnalytics.Core.Tests.Detection;

/// <summary>
/// Reference values were computed independently from the textbook formulas:
/// expected share log10(1 + 1/d); MAD = mean |actual - expected|;
/// chi-square = sum N (actual - expected)^2 / expected;
/// z = (|actual - expected| - 1/(2N)) / sqrt(expected (1 - expected) / N).
/// </summary>
public sealed class BenfordStatisticsTests
{
    [Theory]
    [InlineData("10.00", 1, 1)]
    [InlineData("9.99", 1, 9)]
    [InlineData("4987.20", 1, 4)]
    [InlineData("4987.20", 2, 49)]
    [InlineData("10.50", 2, 10)]
    [InlineData("100000.00", 2, 10)]
    public void Leading_digits_are_read_from_the_decimal_text_not_from_floating_point(string amount, int digits, int expected)
    {
        BenfordStatistics.LeadingDigits(decimal.Parse(amount, System.Globalization.CultureInfo.InvariantCulture), digits).Should().Be(expected);
    }

    [Fact]
    public void Expected_shares_follow_log10_of_one_plus_one_over_d()
    {
        BenfordStatistics.Expected(1).Should().BeApproximately(0.30103, 1e-5);
        BenfordStatistics.Expected(9).Should().BeApproximately(0.04576, 1e-5);
        BenfordStatistics.Expected(10).Should().BeApproximately(0.041393, 1e-6);
        BenfordStatistics.Expected(99).Should().BeApproximately(0.004365, 1e-6);
    }

    [Fact]
    public void Uniform_first_digits_give_the_hand_computed_MAD_and_chi_square()
    {
        // 900 amounts, 100 starting with each digit 1-9.
        var digits = Enumerable.Range(1, 9).SelectMany(d => Enumerable.Repeat(d, 100)).ToList();

        var test = BenfordStatistics.Analyse(digits, firstDigits: 1);

        test.Count.Should().Be(900);
        test.Mad.Should().BeApproximately(0.059717, 1e-6);
        test.ChiSquare.Should().BeApproximately(361.528, 1e-3);
        test.DegreesOfFreedom.Should().Be(8);
        test.PValue.Should().BeLessThan(1e-6);
        test.Conformity.Should().Be(BenfordConformity.Nonconformity);
    }

    [Fact]
    public void Z_statistic_uses_the_continuity_correction()
    {
        // 400 of 1,000 amounts start with 1 (expected 301).
        var digits = Enumerable.Repeat(1, 400).Concat(Enumerable.Repeat(2, 600)).ToList();

        var test = BenfordStatistics.Analyse(digits, firstDigits: 1);

        test.Rows.Single(r => r.Digits == 1).Z.Should().BeApproximately(6.7884, 1e-4);
    }

    [Fact]
    public void Z_is_never_negative_when_the_difference_is_smaller_than_the_correction()
    {
        var digits = Enumerable.Range(1, 9).SelectMany(d => Enumerable.Repeat(d, 1)).ToList();

        var test = BenfordStatistics.Analyse(digits, firstDigits: 1);

        test.Rows.Should().OnlyContain(r => r.Z >= 0);
    }

    [Theory]
    [InlineData(15.507, 8, 0.05)]   // chi-square table, 5% critical value, df = 8
    [InlineData(3.841, 1, 0.05)]    // df = 1
    [InlineData(20.090, 8, 0.01)]   // 1% critical value, df = 8
    public void Chi_square_p_value_matches_published_critical_values(double statistic, int df, double expected)
    {
        BenfordStatistics.ChiSquarePValue(statistic, df).Should().BeApproximately(expected, 0.0005);
    }

    [Theory]
    [InlineData(0.0059, 1, BenfordConformity.Close)]
    [InlineData(0.0060, 1, BenfordConformity.Acceptable)]          // a value on a cutoff falls in the worse band
    [InlineData(0.0120, 1, BenfordConformity.MarginallyAcceptable)]
    [InlineData(0.0150, 1, BenfordConformity.Nonconformity)]
    [InlineData(0.0011, 2, BenfordConformity.Close)]
    [InlineData(0.0017, 2, BenfordConformity.Acceptable)]
    [InlineData(0.0021, 2, BenfordConformity.MarginallyAcceptable)]
    [InlineData(0.0023, 2, BenfordConformity.Nonconformity)]
    public void Conformity_uses_the_ADR_0010_thresholds(double mad, int firstDigits, BenfordConformity expected)
    {
        BenfordStatistics.Classify(mad, firstDigits).Should().Be(expected);
    }
}

public sealed class BenfordDetectorTests
{
    private readonly BenfordDetector _detector = new(BenfordOptions.Default);

    [Fact]
    public void A_ledger_without_purchase_invoices_is_reported_as_not_applicable()
    {
        var ledger = new List<JournalEntry> { Entry(250.00m, DocumentSeries.PP), Entry(9.99m) };

        var act = () => _detector.Run(ledger);

        act.Should().Throw<DetectorNotApplicableException>().WithMessage("*purchase-invoice*");
    }

    [Fact]
    public void Population_is_purchase_invoices_of_at_least_ten_and_gives_no_entry_level_findings()
    {
        var ledger = new List<JournalEntry>
        {
            Entry(9.99m),
            Entry(10.00m),
            Entry(250.00m),
            Entry(250.00m, DocumentSeries.PP),
        };

        var result = (BenfordResult)_detector.Run(ledger);

        result.PopulationCount.Should().Be(2);
        result.FirstDigit.Count.Should().Be(2);
        result.Findings.Should().BeEmpty();
    }

    [Fact]
    public void Small_population_produces_a_warning()
    {
        var result = _detector.Run([.. Enumerable.Range(1, 50).Select(i => Entry(i * 37.5m))]);

        result.Warnings.Should().Contain(w => w.Contains("fewer than 1,000", StringComparison.Ordinal));
    }

    [Fact]
    public void Narrow_range_and_one_dominant_amount_produce_warnings()
    {
        // 1,200 amounts between 100 and 199, and one value repeated 100 times.
        var ledger = Enumerable.Range(0, 1_100).Select(i => Entry(100m + (i % 100)))
            .Concat(Enumerable.Repeat(150m, 100).Select(a => Entry(a)))
            .ToList();

        var result = _detector.Run(ledger);

        result.Warnings.Should().Contain(w => w.Contains("orders of magnitude", StringComparison.Ordinal));
        result.Warnings.Should().Contain(w => w.Contains("150.00", StringComparison.Ordinal));
    }

    [Fact]
    public void Over_represented_first_two_digits_are_listed_as_spikes()
    {
        // A Benford-like base plus 300 extra amounts starting with 49 (just below 5,000).
        var baseAmounts = Enumerable.Range(0, 3_000).Select(i => Math.Round(10m * (decimal)Math.Pow(10, (i + 0.5) / 1_000.0), 2));
        var ledger = baseAmounts.Concat(Enumerable.Repeat(4_950m, 300)).Select(a => Entry(a)).ToList();

        var result = (BenfordResult)_detector.Run(ledger);

        result.Spikes.Should().Contain(r => r.Digits == 49);
        result.Spikes.Should().OnlyContain(r => r.Z > 2.576 && r.Actual > r.Expected);
    }
}
