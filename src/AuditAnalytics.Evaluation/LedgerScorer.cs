using AuditAnalytics.Core.Detection;
using AuditAnalytics.Core.Ledger;
using AuditAnalytics.Generator;
using AuditAnalytics.Generator.GroundTruth;

namespace AuditAnalytics.Evaluation;

/// <summary>Whether one anomaly group that was a positive for a detector was found.</summary>
public sealed record GroupOutcome(string AnomalyType, string? Variant, bool Detected);

/// <summary>Scores of one detector on one ledger (ADR-0018).</summary>
public sealed record DetectorScore
{
    public required string DetectorId { get; init; }
    public required int Findings { get; init; }
    public required int TruePositives { get; init; }
    public required int OwnTargetTruePositives { get; init; }
    public required int FalsePositives { get; init; }
    public required int Neutral { get; init; }
    public required IReadOnlyDictionary<string, int> FalsePositivesByCause { get; init; }
    public required IReadOnlyList<GroupOutcome> Positives { get; init; }
}

/// <summary>The seven entry-level detectors taken together.</summary>
public sealed record ToolkitScore(int Groups, int GroupsDetected, int FlaggedItems, int FlaggedAnomalyItems);

public sealed record LedgerScore(string Scenario, ulong Seed, int EntryCount, IReadOnlyList<DetectorScore> Detectors, ToolkitScore Toolkit);

/// <summary>The anomaly types each detector is meant to find (ADR-0018).</summary>
public static class DetectorTargets
{
    public static IReadOnlyDictionary<string, IReadOnlyList<string>> ByDetector { get; } = new Dictionary<string, IReadOnlyList<string>>
    {
        [DuplicateInvoiceDetector.Id] = [AnomalyTypes.DuplicateInvoice],
        [ThresholdHuggingDetector.Id] = [AnomalyTypes.ThresholdHugging],
        [SplitPurchaseDetector.Id] = [AnomalyTypes.SplitPurchase],
        [RoundAmountDetector.Id] = [AnomalyTypes.RoundAmount],
        [OffHoursPostingDetector.Id] = [AnomalyTypes.OffHoursPosting],
        [DocumentSequenceDetector.Id] = [AnomalyTypes.SequenceGap, AnomalyTypes.SequenceDuplicate],
        [AccountOutlierDetector.Id] = [AnomalyTypes.AccountOutlier],
        [BenfordDetector.Id] = [AnomalyTypes.FabricatedAmounts],
    };
}

/// <summary>Compares findings with the ground truth for one ledger. Only the harness ever sees both.</summary>
public static class LedgerScorer
{
    public const string Unlabelled = "unlabelled";

    public static LedgerScore Score(string scenario, GeneratedLedger ledger, IReadOnlyList<(IDetector Detector, DetectorResult Result)> runs)
    {
        var truth = new GroundTruthIndex(ledger);
        var detectorScores = runs
            .Where(r => r.Detector.Descriptor.Id != BenfordDetector.Id) // Benford is scored at ledger level
            .Select(r => ScoreDetector(r.Detector, r.Result, truth))
            .ToList();

        return new LedgerScore(scenario, ledger.Seed, ledger.Entries.Count, detectorScores, ScoreToolkit(runs.Select(r => r.Result), truth));
    }

    private static DetectorScore ScoreDetector(IDetector detector, DetectorResult result, GroundTruthIndex truth)
    {
        var targets = DetectorTargets.ByDetector[detector.Descriptor.Id];
        int tp = 0, ownTp = 0, fp = 0, neutral = 0;
        var causes = new SortedDictionary<string, int>(StringComparer.Ordinal);

        foreach (var finding in result.Findings)
        {
            var anomalyTypes = truth.AnomalyTypesHit(finding);
            if (anomalyTypes.Count > 0)
            {
                tp++;
                if (anomalyTypes.Overlaps(targets))
                {
                    ownTp++;
                }
            }
            else if (finding.EntryIds.Any(truth.IsCounterpart))
            {
                neutral++;
            }
            else
            {
                fp++;
                var cause = truth.LookalikeCause(finding);
                causes[cause] = causes.GetValueOrDefault(cause) + 1;
            }
        }

        var positives = truth.Groups
            .Where(g => targets.Contains(g.AnomalyType))
            .Select(g => (Group: g, InScope: g.EntryIds.Where(id => detector.IsInScope(truth.Entry(id))).ToHashSet(StringComparer.Ordinal)))
            .Where(x => x.Group.Gap is not null || x.InScope.Count > 0)
            .Select(x => new GroupOutcome(x.Group.AnomalyType, x.Group.Variant,
                x.Group.Gap is { } gap
                    ? result.Findings.Any(f => f.EntryIds.Count == 0 && f.Document == gap)
                    : result.Findings.Any(f => f.EntryIds.Any(x.InScope.Contains))))
            .ToList();

        return new DetectorScore
        {
            DetectorId = detector.Descriptor.Id,
            Findings = result.Findings.Count,
            TruePositives = tp,
            OwnTargetTruePositives = ownTp,
            FalsePositives = fp,
            Neutral = neutral,
            FalsePositivesByCause = causes,
            Positives = positives,
        };
    }

    private static ToolkitScore ScoreToolkit(IEnumerable<DetectorResult> results, GroundTruthIndex truth)
    {
        var findings = results.SelectMany(r => r.Findings).ToList();
        var flaggedEntries = findings.SelectMany(f => f.EntryIds).ToHashSet(StringComparer.Ordinal);
        var flaggedGaps = findings.Where(f => f.EntryIds.Count == 0 && f.Document is not null).Select(f => f.Document!).ToHashSet();

        var counted = flaggedEntries.Where(id => truth.IsAnomaly(id) || !truth.IsCounterpart(id)).ToList();
        var anomalyItems = counted.Count(truth.IsAnomaly) + flaggedGaps.Count(truth.IsGap);

        var detected = truth.Groups.Count(g => g.Gap is { } gap
            ? flaggedGaps.Contains(gap)
            : g.EntryIds.Any(flaggedEntries.Contains));

        return new ToolkitScore(truth.Groups.Count, detected, counted.Count + flaggedGaps.Count, anomalyItems);
    }

    /// <summary>Ground truth reorganised for lookups by entry id, group and gap.</summary>
    private sealed class GroundTruthIndex
    {
        private readonly Dictionary<string, JournalEntry> _entries;
        private readonly Dictionary<string, List<GroundTruthRecord>> _labels;
        private readonly HashSet<DocumentReference> _gaps;

        public GroundTruthIndex(GeneratedLedger ledger)
        {
            _entries = ledger.Entries.ToDictionary(e => e.EntryId, StringComparer.Ordinal);
            _labels = ledger.GroundTruth
                .Where(g => g.EntryId is not null)
                .GroupBy(g => g.EntryId!, StringComparer.Ordinal)
                .ToDictionary(g => g.Key, g => g.ToList(), StringComparer.Ordinal);

            var gapRecords = ledger.GroundTruth.Where(g => g.AnomalyType == AnomalyTypes.SequenceGap && g.Kind == LabelKind.Anomaly).ToList();
            _gaps = gapRecords.Select(g => new DocumentReference(g.Series, g.DocumentNumber)).ToHashSet();

            // Fabricated amounts are a ledger-level scenario without groups; they are not entry-level anomalies.
            Groups = ledger.GroundTruth
                .Where(g => g.Kind == LabelKind.Anomaly && g.GroupId is not null && g.AnomalyType != AnomalyTypes.FabricatedAmounts)
                .GroupBy(g => g.GroupId!, StringComparer.Ordinal)
                .OrderBy(g => g.Key, StringComparer.Ordinal)
                .Select(g =>
                {
                    var first = g.First();
                    var gap = first.AnomalyType == AnomalyTypes.SequenceGap ? new DocumentReference(first.Series, first.DocumentNumber) : null;
                    return new AnomalyGroup(first.AnomalyType, first.Variant, g.Where(r => r.EntryId is not null).Select(r => r.EntryId!).ToList(), gap);
                })
                .ToList();
        }

        public IReadOnlyList<AnomalyGroup> Groups { get; }

        public JournalEntry Entry(string id) => _entries[id];

        public bool IsAnomaly(string id) => Labels(id).Any(l => l.Kind == LabelKind.Anomaly);

        public bool IsCounterpart(string id) => Labels(id).Any(l => l.Kind == LabelKind.Counterpart);

        public bool IsGap(DocumentReference reference) => _gaps.Contains(reference);

        public HashSet<string> AnomalyTypesHit(Finding finding)
        {
            var types = finding.EntryIds
                .SelectMany(Labels)
                .Where(l => l.Kind == LabelKind.Anomaly)
                .Select(l => l.AnomalyType)
                .ToHashSet(StringComparer.Ordinal);

            if (finding.EntryIds.Count == 0 && finding.Document is { } document && _gaps.Contains(document))
            {
                types.Add(AnomalyTypes.SequenceGap);
            }

            return types;
        }

        /// <summary>The look-alike type(s) that explain a false positive, or "unlabelled".</summary>
        public string LookalikeCause(Finding finding)
        {
            var types = finding.EntryIds
                .SelectMany(Labels)
                .Where(l => l.Kind == LabelKind.BenignLookalike)
                .Select(l => l.AnomalyType)
                .Distinct(StringComparer.Ordinal)
                .Order(StringComparer.Ordinal)
                .ToList();

            return types.Count == 0 ? Unlabelled : string.Join('+', types);
        }

        private List<GroundTruthRecord> Labels(string id) => _labels.TryGetValue(id, out var labels) ? labels : [];
    }

    private sealed record AnomalyGroup(string AnomalyType, string? Variant, IReadOnlyList<string> EntryIds, DocumentReference? Gap);
}
