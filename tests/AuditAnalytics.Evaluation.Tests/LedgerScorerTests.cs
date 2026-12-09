using AuditAnalytics.Core.Detection;
using AuditAnalytics.Core.Ledger;
using AuditAnalytics.Generator;
using AuditAnalytics.Generator.GroundTruth;

namespace AuditAnalytics.Evaluation.Tests;

/// <summary>
/// Hand-built ledger and findings, so every count in ADR-0018 can be checked by reading the test.
/// </summary>
public sealed class LedgerScorerTests
{
    private static JournalEntry Entry(string id, DocumentSeries series = DocumentSeries.PI, int number = 1) => new()
    {
        EntryId = id,
        Series = series,
        DocumentNumber = number,
        PostingDate = new DateOnly(2025, 3, 3),
        DocumentDate = new DateOnly(2025, 3, 3),
        Description = "x",
        CreatedBy = "U01",
        Source = series == DocumentSeries.PI ? PostingSource.Manual : PostingSource.Automated,
        Lines = [new JournalLine(1, "611000", 10m, 0m), new JournalLine(2, "440000", 0m, 10m)],
    };

    private static GroundTruthRecord Label(string? id, string type, LabelKind kind, string? group, string? variant = null, DocumentSeries series = DocumentSeries.PI, int number = 1) =>
        new(id, series, number, type, kind, variant, group, "test");

    /// <summary>
    /// E1 threshold anomaly (G1); E2+E3 one split anomaly (G2); E4 original and E5 copy of a duplicate (G3),
    /// P1 the payment of the copy; E6 a benign round look-alike; E7 unlabelled; PI 99 a gap (G4).
    /// </summary>
    private static readonly GeneratedLedger _ledger = new(
        new GeneratorConfig(),
        Seed: 0,
        Entries: [Entry("E1"), Entry("E2"), Entry("E3"), Entry("E4"), Entry("E5"), Entry("E6"), Entry("E7"), Entry("P1", DocumentSeries.PP)],
        GroundTruth:
        [
            Label("E1", AnomalyTypes.ThresholdHugging, LabelKind.Anomaly, "G1", "easy"),
            Label("E2", AnomalyTypes.SplitPurchase, LabelKind.Anomaly, "G2", "hard"),
            Label("E3", AnomalyTypes.SplitPurchase, LabelKind.Anomaly, "G2", "hard"),
            Label("E4", AnomalyTypes.DuplicateInvoice, LabelKind.Counterpart, "G3", "easy"),
            Label("E5", AnomalyTypes.DuplicateInvoice, LabelKind.Anomaly, "G3", "easy"),
            Label("P1", AnomalyTypes.DuplicateInvoice, LabelKind.Anomaly, "G3", "easy", DocumentSeries.PP),
            Label("E6", AnomalyTypes.RoundAmount, LabelKind.BenignLookalike, null),
            Label(null, AnomalyTypes.SequenceGap, LabelKind.Anomaly, "G4", number: 99),
        ]);

    private static Finding F(string detector, params string[] ids) => new(detector, ids, null, 1, "r");

    private static Finding Gap(int number) => new(DocumentSequenceDetector.Id, [], new DocumentReference(DocumentSeries.PI, number), 1, "r");

    private static (IDetector, DetectorResult) Run(string id, Func<JournalEntry, bool> scope, params Finding[] findings) =>
        (new FakeDetector(id, scope), new DetectorResult { DetectorId = id, PopulationCount = 0, PopulationAmount = 0, Findings = findings });

    private static bool PurchaseInvoices(JournalEntry e) => e.Series == DocumentSeries.PI;

    [Fact]
    public void Findings_are_classified_as_true_false_or_neutral()
    {
        var id = ThresholdHuggingDetector.Id;
        var score = LedgerScorer.Score("test", _ledger,
        [
            Run(id, PurchaseInvoices,
                F(id, "E1"),   // own target type: true positive
                F(id, "E2"),   // another type's anomaly: still a true positive, not own target
                F(id, "E6"),   // benign round look-alike: false positive
                F(id, "E4"),   // only a counterpart: neutral
                F(id, "E7")),  // unlabelled: false positive
        ]).Detectors.Single();

        score.Findings.Should().Be(5);
        score.TruePositives.Should().Be(2);
        score.OwnTargetTruePositives.Should().Be(1);
        score.FalsePositives.Should().Be(2);
        score.Neutral.Should().Be(1);
        score.FalsePositivesByCause.Should().BeEquivalentTo(new Dictionary<string, int> { [AnomalyTypes.RoundAmount] = 1, ["unlabelled"] = 1 });
        score.Positives.Should().ContainSingle().Which.Should().Be(new GroupOutcome(AnomalyTypes.ThresholdHugging, "easy", Detected: true));
    }

    [Fact]
    public void A_split_group_counts_once_and_is_detected_when_one_part_is_flagged()
    {
        var id = SplitPurchaseDetector.Id;
        var score = LedgerScorer.Score("test", _ledger, [Run(id, PurchaseInvoices, F(id, "E3"))]).Detectors.Single();

        score.Positives.Should().ContainSingle().Which.Should().Be(new GroupOutcome(AnomalyTypes.SplitPurchase, "hard", Detected: true));
    }

    [Fact]
    public void Undetected_group_is_a_miss()
    {
        var id = SplitPurchaseDetector.Id;
        var score = LedgerScorer.Score("test", _ledger, [Run(id, PurchaseInvoices)]).Detectors.Single();

        score.Positives.Should().ContainSingle().Which.Detected.Should().BeFalse();
        score.Findings.Should().Be(0);
    }

    [Fact]
    public void Duplicate_group_is_a_positive_through_its_in_scope_invoice_and_flagging_the_pair_is_one_true_positive()
    {
        var id = DuplicateInvoiceDetector.Id;
        var score = LedgerScorer.Score("test", _ledger, [Run(id, PurchaseInvoices, F(id, "E4", "E5"))]).Detectors.Single();

        score.TruePositives.Should().Be(1);
        score.Neutral.Should().Be(0);
        score.Positives.Should().ContainSingle().Which.Detected.Should().BeTrue();
    }

    [Fact]
    public void Group_whose_anomaly_entries_are_all_out_of_scope_is_not_a_positive()
    {
        var id = DuplicateInvoiceDetector.Id;
        var paymentsOnly = LedgerScorer.Score("test", _ledger, [Run(id, e => e.Series == DocumentSeries.PP)]).Detectors.Single();
        var invoicesNotCopy = LedgerScorer.Score("test", _ledger, [Run(id, e => e.EntryId == "E4")]).Detectors.Single();

        paymentsOnly.Positives.Should().ContainSingle(); // P1 is an anomaly entry and in this scope
        invoicesNotCopy.Positives.Should().BeEmpty();     // only the counterpart is in scope
    }

    [Fact]
    public void Gap_findings_are_matched_on_document_reference()
    {
        var score = LedgerScorer.Score("test", _ledger, [Run(DocumentSequenceDetector.Id, _ => true, Gap(99), Gap(50))]).Detectors.Single();

        score.TruePositives.Should().Be(1);
        score.OwnTargetTruePositives.Should().Be(1);
        score.FalsePositives.Should().Be(1);
        score.Positives.Should().ContainSingle().Which.Should().Be(new GroupOutcome(AnomalyTypes.SequenceGap, null, Detected: true));
    }

    [Fact]
    public void Toolkit_union_counts_each_flagged_entry_once_and_ignores_counterpart_only_entries()
    {
        var score = LedgerScorer.Score("test", _ledger,
        [
            Run(ThresholdHuggingDetector.Id, PurchaseInvoices, F(ThresholdHuggingDetector.Id, "E1"), F(ThresholdHuggingDetector.Id, "E7")),
            Run(RoundAmountDetector.Id, PurchaseInvoices, F(RoundAmountDetector.Id, "E1"), F(RoundAmountDetector.Id, "E4")),
            Run(DocumentSequenceDetector.Id, _ => true, Gap(99)),
        ]).Toolkit;

        // Flagged items: E1 (anomaly), E7 (not), gap PI 99 (anomaly). E4 is counterpart-only and excluded.
        score.FlaggedItems.Should().Be(3);
        score.FlaggedAnomalyItems.Should().Be(2);
        // Groups G1..G4; detected: G1 (E1) and G4 (gap).
        score.Groups.Should().Be(4);
        score.GroupsDetected.Should().Be(2);
    }

    private sealed class FakeDetector(string id, Func<JournalEntry, bool> scope) : IDetector
    {
        public DetectorDescriptor Descriptor { get; } = new()
        {
            Id = id,
            Name = id,
            Objective = "-",
            Population = "-",
            Assertions = [AuditAssertion.Occurrence],
            FindingIndicates = "-",
            FindingDoesNotProve = "-",
            FollowUp = "-",
            WhenNotToUse = "-",
            Parameters = new Dictionary<string, string>(),
        };

        public bool IsInScope(JournalEntry entry) => scope(entry);

        public DetectorResult Run(IReadOnlyList<JournalEntry> ledger) => throw new NotSupportedException();
    }
}
