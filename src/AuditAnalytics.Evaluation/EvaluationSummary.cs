using AuditAnalytics.Core.Detection;

namespace AuditAnalytics.Evaluation;

/// <summary>Mean and sample standard deviation over the ledgers where the metric is defined.</summary>
public sealed record Statistic(double Mean, double StandardDeviation, int Ledgers)
{
    public static Statistic? Of(IEnumerable<double> values)
    {
        var list = values.ToList();
        if (list.Count == 0)
        {
            return null;
        }

        var mean = list.Average();
        var sd = list.Count > 1 ? Math.Sqrt(list.Sum(v => (v - mean) * (v - mean)) / (list.Count - 1)) : 0.0;
        return new Statistic(mean, sd, list.Count);
    }
}

/// <summary>Recall for one anomaly type and variant ("easy", "hard", or "single" for types without variants).</summary>
public sealed record RecallSummary(string AnomalyType, string Variant, int Positives, int Detected, Statistic? PerLedger)
{
    public double? Pooled => Positives == 0 ? null : (double)Detected / Positives;
}

public sealed record DetectorSummary
{
    public required string Scenario { get; init; }
    public required string DetectorId { get; init; }
    public required Statistic FindingsPerLedger { get; init; }
    public required int TruePositives { get; init; }
    public required int OwnTargetTruePositives { get; init; }
    public required int FalsePositives { get; init; }
    public required int Neutral { get; init; }
    public required Statistic? Precision { get; init; }
    public required Statistic? Recall { get; init; }
    public required int Positives { get; init; }
    public required int Detected { get; init; }
    public required IReadOnlyList<RecallSummary> RecallByType { get; init; }
    public required Statistic FalsePositivesPer10000Entries { get; init; }
    public required Statistic ReviewHoursPerLedger { get; init; }
    public required IReadOnlyDictionary<string, int> FalsePositivesByCause { get; init; }

    public double? PooledPrecision => TruePositives + FalsePositives == 0 ? null : (double)TruePositives / (TruePositives + FalsePositives);
    public double? PooledRecall => Positives == 0 ? null : (double)Detected / Positives;
    public double? OwnTargetShare => TruePositives == 0 ? null : (double)OwnTargetTruePositives / TruePositives;
}

public sealed record ToolkitSummary(string Scenario, Statistic GroupsPerLedger, Statistic? Recall, Statistic? Precision, int Groups, int GroupsDetected, int FlaggedItems, int FlaggedAnomalyItems, Statistic ReviewHoursPerLedger)
{
    public double? PooledRecall => Groups == 0 ? null : (double)GroupsDetected / Groups;
    public double? PooledPrecision => FlaggedItems == 0 ? null : (double)FlaggedAnomalyItems / FlaggedItems;
}

public sealed record BenfordSummary(double FabricatedShare, int Ledgers, int FirstDigitAlarms, int FirstTwoDigitsAlarms, Statistic FirstDigitMad, Statistic FirstTwoDigitsMad, Statistic Amounts);

public sealed record EvaluationSummary(
    EvaluationSettings Settings,
    IReadOnlyList<DetectorSummary> Detectors,
    IReadOnlyList<ToolkitSummary> Toolkit,
    IReadOnlyList<BenfordSummary> Benford);

public static class EvaluationAggregator
{
    public static EvaluationSummary Summarise(EvaluationRun run)
    {
        var minutes = run.Settings.MinutesPerFinding;
        var detectorSummaries = new List<DetectorSummary>();
        var toolkitSummaries = new List<ToolkitSummary>();

        foreach (var scenario in run.Settings.Scenarios)
        {
            var ledgers = run.Ledgers.Where(l => l.Scenario == scenario).ToList();
            var detectorIds = ledgers[0].Detectors.Select(d => d.DetectorId).ToList();

            foreach (var id in detectorIds)
            {
                var perLedger = ledgers.Select(l => (Ledger: l, Score: l.Detectors.Single(d => d.DetectorId == id))).ToList();
                var scores = perLedger.Select(x => x.Score).ToList();
                var positives = scores.SelectMany(s => s.Positives).ToList();

                detectorSummaries.Add(new DetectorSummary
                {
                    Scenario = scenario,
                    DetectorId = id,
                    FindingsPerLedger = Statistic.Of(scores.Select(s => (double)s.Findings))!,
                    TruePositives = scores.Sum(s => s.TruePositives),
                    OwnTargetTruePositives = scores.Sum(s => s.OwnTargetTruePositives),
                    FalsePositives = scores.Sum(s => s.FalsePositives),
                    Neutral = scores.Sum(s => s.Neutral),
                    Precision = Statistic.Of(scores.Where(s => s.TruePositives + s.FalsePositives > 0)
                        .Select(s => (double)s.TruePositives / (s.TruePositives + s.FalsePositives))),
                    Recall = Statistic.Of(scores.Where(s => s.Positives.Count > 0)
                        .Select(s => (double)s.Positives.Count(p => p.Detected) / s.Positives.Count)),
                    Positives = positives.Count,
                    Detected = positives.Count(p => p.Detected),
                    RecallByType = RecallByType(scores),
                    FalsePositivesPer10000Entries = Statistic.Of(perLedger.Select(x => 10_000.0 * x.Score.FalsePositives / x.Ledger.EntryCount))!,
                    ReviewHoursPerLedger = Statistic.Of(scores.Select(s => s.Findings * minutes / 60))!,
                    FalsePositivesByCause = scores
                        .SelectMany(s => s.FalsePositivesByCause)
                        .GroupBy(p => p.Key, StringComparer.Ordinal)
                        .OrderByDescending(g => g.Sum(p => p.Value))
                        .ThenBy(g => g.Key, StringComparer.Ordinal)
                        .ToDictionary(g => g.Key, g => g.Sum(p => p.Value), StringComparer.Ordinal),
                });
            }

            var toolkit = ledgers.Select(l => l.Toolkit).ToList();
            toolkitSummaries.Add(new ToolkitSummary(
                scenario,
                Statistic.Of(toolkit.Select(t => (double)t.Groups))!,
                Statistic.Of(toolkit.Where(t => t.Groups > 0).Select(t => (double)t.GroupsDetected / t.Groups)),
                Statistic.Of(toolkit.Where(t => t.FlaggedItems > 0).Select(t => (double)t.FlaggedAnomalyItems / t.FlaggedItems)),
                toolkit.Sum(t => t.Groups),
                toolkit.Sum(t => t.GroupsDetected),
                toolkit.Sum(t => t.FlaggedItems),
                toolkit.Sum(t => t.FlaggedAnomalyItems),
                Statistic.Of(ledgers.Select(l => l.Detectors.Sum(d => d.Findings) * minutes / 60))!));
        }

        var benford = run.Benford
            .GroupBy(b => b.FabricatedShare)
            .OrderBy(g => g.Key)
            .Select(g => new BenfordSummary(
                g.Key,
                g.Count(),
                g.Count(b => b.FirstDigit == BenfordConformity.Nonconformity),
                g.Count(b => b.FirstTwoDigits == BenfordConformity.Nonconformity),
                Statistic.Of(g.Select(b => b.FirstDigitMad))!,
                Statistic.Of(g.Select(b => b.FirstTwoDigitsMad))!,
                Statistic.Of(g.Select(b => (double)b.Amounts))!))
            .ToList();

        return new EvaluationSummary(run.Settings, detectorSummaries, toolkitSummaries, benford);
    }

    private static List<RecallSummary> RecallByType(List<DetectorScore> scores) =>
        scores
            .SelectMany((s, ledger) => s.Positives.Select(p => (Ledger: ledger, Positive: p)))
            .GroupBy(x => (x.Positive.AnomalyType, Variant: x.Positive.Variant ?? "single"))
            .OrderBy(g => g.Key.AnomalyType, StringComparer.Ordinal)
            .ThenBy(g => g.Key.Variant, StringComparer.Ordinal)
            .Select(g => new RecallSummary(
                g.Key.AnomalyType,
                g.Key.Variant,
                g.Count(),
                g.Count(x => x.Positive.Detected),
                Statistic.Of(g.GroupBy(x => x.Ledger).Select(l => (double)l.Count(x => x.Positive.Detected) / l.Count()))))
            .ToList();
}
