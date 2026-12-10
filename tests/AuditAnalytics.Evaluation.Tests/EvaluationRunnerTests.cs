using AuditAnalytics.Generator;

namespace AuditAnalytics.Evaluation.Tests;

/// <summary>Runs the real harness on small ledgers and few seeds; checks behaviour, not detection quality.</summary>
public sealed class EvaluationRunnerTests
{
    private static readonly EvaluationSettings _small = new()
    {
        Seeds = [1UL, 2UL, 3UL],
        BenfordFabricatedShares = [0.0, 0.5],
        AdjustConfig = c => c.Small(),
    };

    private static readonly EvaluationRun _run = EvaluationRunner.Run(_small);
    private static readonly EvaluationSummary _summary = EvaluationAggregator.Summarise(_run);

    [Fact]
    public void Every_scenario_and_seed_is_scored_for_the_seven_entry_level_detectors()
    {
        _run.Ledgers.Should().HaveCount(9);
        _run.Ledgers.Should().OnlyContain(l => l.Detectors.Count == 7);
        _run.Benford.Should().HaveCount(6);
    }

    [Fact]
    public void Clean_ledgers_have_no_true_positives_and_no_positives()
    {
        var clean = _run.Ledgers.Where(l => l.Scenario == "clean").SelectMany(l => l.Detectors).ToList();

        clean.Should().OnlyContain(d => d.TruePositives == 0 && d.Positives.Count == 0);
    }

    [Fact]
    public void Output_is_identical_across_runs_despite_parallel_execution()
    {
        var again = EvaluationAggregator.Summarise(EvaluationRunner.Run(_small));

        EvaluationReportWriter.Markdown(again).Should().Be(EvaluationReportWriter.Markdown(_summary));
        EvaluationReportWriter.Json(again).Should().Be(EvaluationReportWriter.Json(_summary));
    }

    [Fact]
    public void Half_invented_amounts_trigger_a_first_digit_alarm()
    {
        _summary.Benford.Single(b => b.FabricatedShare == 0.5).FirstDigitAlarms.Should().Be(3);
    }

    [Fact]
    public void Markdown_states_the_command_and_the_review_time_assumption()
    {
        var markdown = EvaluationReportWriter.Markdown(_summary);

        markdown.Should().Contain(EvaluationReportWriter.Command);
        markdown.Should().Contain("Review time is an assumption: 10 minutes per finding");
    }

    [Fact]
    public void Statistic_uses_the_sample_standard_deviation()
    {
        var s = Statistic.Of([1.0, 2.0, 3.0, 4.0])!;

        s.Mean.Should().Be(2.5);
        s.StandardDeviation.Should().BeApproximately(1.290994, 1e-6); // sqrt(5/3)
        Statistic.Of([]).Should().BeNull();
    }

    [Theory]
    [InlineData(0.00669768831061332, "0.00669768831061")]
    [InlineData(0.006697688310613319, "0.00669768831061")]
    [InlineData(0.5, "0.5")]
    [InlineData(126.29999999999998, "126.3")]
    public void Json_doubles_keep_twelve_significant_digits_so_last_bit_platform_differences_vanish(double value, string expected)
    {
        var json = System.Text.Json.JsonSerializer.Serialize(value, new System.Text.Json.JsonSerializerOptions { Converters = { new TwelveSignificantDigitsConverter() } });

        json.Should().Be(expected);
    }
}
