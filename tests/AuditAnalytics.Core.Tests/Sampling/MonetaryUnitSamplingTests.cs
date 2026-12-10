using AuditAnalytics.Core.Sampling;

namespace AuditAnalytics.Core.Tests.Sampling;

/// <summary>
/// Reference values were computed independently: Poisson upper limits by bisection on the Poisson CDF
/// (they match the published AICPA table: 3.00, 4.75, 6.30, 7.76 at 95%), the rest by hand.
/// </summary>
public sealed class MonetaryUnitSamplingTests
{
    [Theory]
    [InlineData(0, 0.95, 2.9957)]
    [InlineData(1, 0.95, 4.7439)]
    [InlineData(2, 0.95, 6.2958)]
    [InlineData(3, 0.95, 7.7537)]
    [InlineData(0, 0.90, 2.3026)]
    [InlineData(3, 0.90, 6.6808)]
    public void Poisson_upper_limits_match_the_published_table(int errors, double confidence, double expected)
    {
        MonetaryUnitSampling.PoissonUpperLimit(errors, confidence).Should().BeApproximately(expected, 1e-4);
    }

    [Fact]
    public void Plan_uses_the_zero_error_reliability_factor()
    {
        var plan = MonetaryUnitSampling.Plan(1_000_000m, 50_000m, 0.95);

        plan.SampleSize.Should().Be(60); // ceil(1,000,000 x 2.9957 / 50,000) = ceil(59.91)
        plan.Interval.Should().BeApproximately(16_666.67m, 0.01m);
    }

    [Theory]
    [InlineData(0, 50_000, 0.95)]
    [InlineData(1_000, 0, 0.95)]
    [InlineData(1_000, 50, 1.0)]
    [InlineData(1_000, 50, 0.0)]
    public void Plan_rejects_invalid_inputs(double population, double tolerable, double confidence)
    {
        var act = () => MonetaryUnitSampling.Plan((decimal)population, (decimal)tolerable, confidence);

        act.Should().Throw<ArgumentOutOfRangeException>();
    }

    [Fact]
    public void Systematic_selection_hits_each_interval_once_and_selects_large_items_once()
    {
        // Population 100, n = 4 gives interval 25; start 10 selects monetary units 10, 35, 60 and 85.
        var plan = new MusPlan(100m, 0m, 0.95, 0, 4, 25m);
        MusItem[] items = [new("A", 5m), new("B", 40m), new("C", 15m), new("D", 30m), new("E", 10m)];
        // Cumulative ranges: A 0-5, B 5-45, C 45-60, D 60-90, E 90-100.

        var selected = MonetaryUnitSampling.Select(items, plan, randomStart: 10m);

        selected.Select(s => s.Item.Id).Should().Equal("B", "D");
        selected[0].Hits.Should().Be(2, "B (40) covers units 10 and 35");
        selected[0].IsKeyItem.Should().BeTrue("40 is at least the interval of 25");
        selected[1].Hits.Should().Be(2, "D covers units 60 and 85");
    }

    [Fact]
    public void Selection_rejects_a_random_start_outside_the_first_interval()
    {
        var plan = new MusPlan(100m, 0m, 0.95, 0, 4, 25m);

        var act = () => MonetaryUnitSampling.Select([new MusItem("A", 100m)], plan, randomStart: 25m);

        act.Should().Throw<ArgumentOutOfRangeException>();
    }

    [Fact]
    public void Selection_ignores_zero_and_negative_amounts()
    {
        var plan = new MusPlan(10m, 0m, 0.95, 0, 1, 10m);

        var selected = MonetaryUnitSampling.Select([new MusItem("neg", -50m), new MusItem("zero", 0m), new MusItem("A", 10m)], plan, randomStart: 0m);

        selected.Select(s => s.Item.Id).Should().Equal("A");
    }

    [Fact]
    public void No_misstatements_give_basic_precision_only()
    {
        var plan = MonetaryUnitSampling.Plan(1_000_000m, 50_000m, 0.95);

        var result = MonetaryUnitSampling.Evaluate(plan, []);

        result.UpperMisstatementLimit.Should().BeApproximately(49_928.87m, 0.01m);
        result.SupportsTolerable.Should().BeTrue();
    }

    [Fact]
    public void Taintings_are_projected_ranked_and_given_incremental_allowances()
    {
        var plan = MonetaryUnitSampling.Plan(1_000_000m, 50_000m, 0.95);
        MusMisstatement[] found =
        [
            new("small", BookValue: 1_000m, AuditedValue: 900m), // tainting 0.1
            new("half", BookValue: 500m, AuditedValue: 250m),     // tainting 0.5
            new("key", BookValue: 20_000m, AuditedValue: 18_000m), // >= interval: actual 2,000, not projected
        ];

        var result = MonetaryUnitSampling.Evaluate(plan, found);

        result.KnownMisstatement.Should().Be(2_000m);
        result.ProjectedMisstatement.Should().BeApproximately(10_000m, 0.01m);
        result.BasicPrecision.Should().BeApproximately(49_928.87m, 0.01m);
        result.IncrementalAllowance.Should().BeApproximately(7_154.32m, 0.01m);
        result.UpperMisstatementLimit.Should().BeApproximately(69_083.19m, 0.01m);
        result.SupportsTolerable.Should().BeFalse("69,083 exceeds the tolerable 50,000");
    }

    [Fact]
    public void Understatements_are_rejected_because_this_evaluation_covers_overstatements_only()
    {
        var plan = MonetaryUnitSampling.Plan(1_000_000m, 50_000m, 0.95);

        var act = () => MonetaryUnitSampling.Evaluate(plan, [new MusMisstatement("x", 100m, 120m)]);

        act.Should().Throw<ArgumentException>().WithMessage("*overstatement*");
    }
}
