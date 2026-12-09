using AuditAnalytics.Core.Detection;
using AuditAnalytics.Generator;

namespace AuditAnalytics.Evaluation;

/// <summary>Everything that defines an evaluation run (ADR-0018). Defaults are the frozen protocol.</summary>
public sealed record EvaluationSettings
{
    public IReadOnlyList<ulong> Seeds { get; init; } = [.. Enumerable.Range(1001, 30).Select(s => (ulong)s)];
    public IReadOnlyList<string> Scenarios { get; init; } = ["clean", "default", "hard"];
    public IReadOnlyList<double> BenfordFabricatedShares { get; init; } = [0.0, 0.02, 0.05, 0.10, 0.20];

    /// <summary>Assumed review time per finding. An assumption, not a measurement.</summary>
    public double MinutesPerFinding { get; init; } = 10;

    public DetectorOptions Detectors { get; init; } = DetectorOptions.Default;

    /// <summary>Optional size reduction, only for fast tests of the harness itself.</summary>
    public Func<GeneratorConfig, GeneratorConfig> AdjustConfig { get; init; } = c => c;
}

public sealed record BenfordLedgerOutcome(double FabricatedShare, ulong Seed, int Amounts, double FirstDigitMad, BenfordConformity FirstDigit, double FirstTwoDigitsMad, BenfordConformity FirstTwoDigits);

public sealed record EvaluationRun(EvaluationSettings Settings, IReadOnlyList<LedgerScore> Ledgers, IReadOnlyList<BenfordLedgerOutcome> Benford);

public static class EvaluationRunner
{
    /// <summary>
    /// Generates every ledger, runs the detectors on its entries only, and scores the findings.
    /// Ledgers are processed in parallel, but results are stored by position, so the output
    /// does not depend on thread scheduling.
    /// </summary>
    public static EvaluationRun Run(EvaluationSettings settings)
    {
        var jobs = settings.Scenarios.SelectMany(s => settings.Seeds.Select(seed => (Scenario: s, Seed: seed))).ToArray();
        var ledgers = new LedgerScore[jobs.Length];
        Parallel.For(0, jobs.Length, i =>
        {
            var (scenario, seed) = jobs[i];
            var generated = LedgerGenerator.Generate(settings.AdjustConfig(GeneratorConfig.ForScenario(scenario)), seed);
            var detectors = DetectorCatalog.Create(settings.Detectors);
            var runs = detectors.Select(d => (d, d.Run(generated.Entries))).ToList();
            ledgers[i] = LedgerScorer.Score(scenario, generated, runs);
        });

        var benfordJobs = settings.BenfordFabricatedShares.SelectMany(share => settings.Seeds.Select(seed => (Share: share, Seed: seed))).ToArray();
        var benford = new BenfordLedgerOutcome[benfordJobs.Length];
        Parallel.For(0, benfordJobs.Length, i =>
        {
            var (share, seed) = benfordJobs[i];
            var config = settings.AdjustConfig(GeneratorConfig.ForScenario("clean") with { FabricatedAmountShare = share });
            var generated = LedgerGenerator.Generate(config, seed);
            var result = (BenfordResult)new BenfordDetector(settings.Detectors.Benford).Run(generated.Entries);
            benford[i] = new BenfordLedgerOutcome(share, seed, result.PopulationCount,
                result.FirstDigit.Mad, result.FirstDigit.Conformity, result.FirstTwoDigits.Mad, result.FirstTwoDigits.Conformity);
        });

        return new EvaluationRun(settings, ledgers, benford);
    }
}
