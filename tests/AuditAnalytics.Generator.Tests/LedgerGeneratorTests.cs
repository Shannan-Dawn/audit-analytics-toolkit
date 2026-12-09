using AuditAnalytics.Core.Calendar;
using AuditAnalytics.Core.Ledger;
using AuditAnalytics.Generator.GroundTruth;

namespace AuditAnalytics.Generator.Tests;

public sealed class LedgerGeneratorTests
{
    // Generating a full default ledger takes well under a second, so tests use the real defaults.
    private static readonly GeneratedLedger _default = LedgerGenerator.Generate(GeneratorConfig.ForScenario("default"), seed: 1);

    private static IEnumerable<GroundTruthRecord> Anomalies(GeneratedLedger ledger, string type) =>
        ledger.GroundTruth.Where(g => g.AnomalyType == type && g.Kind == LabelKind.Anomaly);

    [Fact]
    public void Same_seed_and_config_give_identical_output()
    {
        var again = LedgerGenerator.Generate(GeneratorConfig.ForScenario("default"), seed: 1);

        again.Entries.Should().BeEquivalentTo(_default.Entries, o => o.WithStrictOrdering());
        again.GroundTruth.Should().Equal(_default.GroundTruth);
    }

    [Fact]
    public void Different_seeds_give_different_ledgers()
    {
        var other = LedgerGenerator.Generate(GeneratorConfig.ForScenario("default"), seed: 2);

        other.Entries.Select(e => e.Amount).Should().NotEqual(_default.Entries.Select(e => e.Amount));
    }

    [Fact]
    public void Every_entry_passes_the_integrity_rules()
    {
        _default.Entries.Should().OnlyContain(e => JournalEntryValidator.Validate(e).Count == 0);
    }

    [Fact]
    public void Entry_ids_are_unique_and_follow_posting_date()
    {
        _default.Entries.Select(e => e.EntryId).Should().OnlyHaveUniqueItems();
        _default.Entries.Select(e => e.PostingDate).Should().BeInAscendingOrder();
        _default.Entries.Should().OnlyContain(e => e.PostingDate.Year == 2025 && e.DocumentDate.Year == 2025);
    }

    [Fact]
    public void Default_ledger_has_the_documented_size()
    {
        // ADR-0012: about 12,000 entries and 25,000 lines.
        _default.Entries.Should().HaveCountGreaterThan(10_500).And.HaveCountLessThan(13_500);
    }

    [Fact]
    public void Injected_counts_match_the_config()
    {
        var counts = _default.Config.Anomalies;

        Anomalies(_default, AnomalyTypes.ThresholdHugging).Should().HaveCount(counts.ThresholdHugging);
        Anomalies(_default, AnomalyTypes.RoundAmount).Should().HaveCount(counts.RoundAmount);
        Anomalies(_default, AnomalyTypes.OffHoursPosting).Should().HaveCount(counts.OffHoursPosting);
        Anomalies(_default, AnomalyTypes.AccountOutlier).Should().HaveCount(counts.AccountOutlier);
        Anomalies(_default, AnomalyTypes.SequenceGap).Should().HaveCount(counts.SequenceGap);
        Anomalies(_default, AnomalyTypes.SequenceDuplicate).Should().HaveCount(counts.SequenceDuplicate);
        Anomalies(_default, AnomalyTypes.SplitPurchase).Select(g => g.GroupId).Distinct().Should().HaveCount(counts.SplitPurchase);
        Anomalies(_default, AnomalyTypes.DuplicateInvoice).Where(g => g.Series == DocumentSeries.PI).Should().HaveCount(counts.DuplicateInvoice);
    }

    [Fact]
    public void Clean_scenario_has_no_anomalies_but_does_have_lookalikes()
    {
        var clean = LedgerGenerator.Generate(GeneratorConfig.ForScenario("clean"), seed: 1);

        clean.GroundTruth.Should().NotContain(g => g.Kind == LabelKind.Anomaly);
        clean.GroundTruth.Should().Contain(g => g.Kind == LabelKind.BenignLookalike);
    }

    [Fact]
    public void Sequence_gaps_are_really_missing_from_the_series()
    {
        foreach (var gap in Anomalies(_default, AnomalyTypes.SequenceGap))
        {
            gap.EntryId.Should().BeNull();
            _default.Entries.Should().NotContain(e => e.Series == gap.Series && e.DocumentNumber == gap.DocumentNumber);
            _default.Entries.Should().Contain(e => e.Series == gap.Series && e.DocumentNumber == gap.DocumentNumber + 1);
        }
    }

    [Fact]
    public void Reused_document_numbers_appear_exactly_twice()
    {
        foreach (var reuse in Anomalies(_default, AnomalyTypes.SequenceDuplicate))
        {
            _default.Entries.Count(e => e.Series == reuse.Series && e.DocumentNumber == reuse.DocumentNumber).Should().Be(2);
        }
    }

    [Fact]
    public void Without_sequence_anomalies_every_series_is_numbered_one_to_n()
    {
        var clean = LedgerGenerator.Generate(GeneratorConfig.ForScenario("clean"), seed: 3);

        foreach (var series in clean.Entries.GroupBy(e => e.Series))
        {
            series.Select(e => e.DocumentNumber).Should().Equal(Enumerable.Range(1, series.Count()));
        }
    }

    [Fact]
    public void Threshold_hugging_amounts_sit_just_below_a_limit_without_extra_approval()
    {
        var limits = new[] { _default.Config.SecondApproverLimit, _default.Config.CfoApprovalLimit };
        var entries = _default.Entries.ToDictionary(e => e.EntryId);

        foreach (var label in Anomalies(_default, AnomalyTypes.ThresholdHugging))
        {
            var entry = entries[label.EntryId!];
            limits.Should().Contain(l => entry.Amount >= l * 0.90m && entry.Amount < l);
        }
    }

    [Fact]
    public void Split_parts_are_each_below_the_limit_but_together_above_it()
    {
        var entries = _default.Entries.ToDictionary(e => e.EntryId);
        var limits = new[] { _default.Config.SecondApproverLimit, _default.Config.CfoApprovalLimit };

        foreach (var group in Anomalies(_default, AnomalyTypes.SplitPurchase).GroupBy(g => g.GroupId))
        {
            var parts = group.Select(g => entries[g.EntryId!]).ToList();
            parts.Select(p => p.VendorId).Distinct().Should().ContainSingle();
            limits.Should().Contain(l => parts.TrueForAll(p => p.Amount < l) && parts.Sum(p => p.Amount) > l);
        }
    }

    [Fact]
    public void Easy_duplicates_copy_vendor_invoice_number_and_amount()
    {
        var entries = _default.Entries.ToDictionary(e => e.EntryId);
        var pairs = _default.GroundTruth
            .Where(g => g.AnomalyType == AnomalyTypes.DuplicateInvoice && g.Series == DocumentSeries.PI && g.Variant == "easy")
            .GroupBy(g => g.GroupId);

        pairs.Should().NotBeEmpty();
        foreach (var pair in pairs)
        {
            var copy = entries[pair.Single(g => g.Kind == LabelKind.Anomaly).EntryId!];
            var original = entries[pair.Single(g => g.Kind == LabelKind.Counterpart).EntryId!];
            (copy.VendorId, copy.InvoiceNumber, copy.Amount).Should().Be((original.VendorId, original.InvoiceNumber, original.Amount));
        }
    }

    [Fact]
    public void Hard_duplicates_differ_in_invoice_number_but_not_in_vendor()
    {
        var entries = _default.Entries.ToDictionary(e => e.EntryId);
        var pairs = _default.GroundTruth
            .Where(g => g.AnomalyType == AnomalyTypes.DuplicateInvoice && g.Series == DocumentSeries.PI && g.Variant == "hard")
            .GroupBy(g => g.GroupId);

        pairs.Should().NotBeEmpty();
        foreach (var pair in pairs)
        {
            var copy = entries[pair.Single(g => g.Kind == LabelKind.Anomaly).EntryId!];
            var original = entries[pair.Single(g => g.Kind == LabelKind.Counterpart).EntryId!];
            copy.VendorId.Should().Be(original.VendorId);
            copy.InvoiceNumber.Should().NotBe(original.InvoiceNumber);
            Math.Abs(copy.Amount - original.Amount).Should().BeLessThanOrEqualTo(1.00m);
        }
    }

    [Fact]
    public void Off_hours_anomalies_are_manual_entries_on_non_working_days()
    {
        var entries = _default.Entries.ToDictionary(e => e.EntryId);

        foreach (var label in Anomalies(_default, AnomalyTypes.OffHoursPosting))
        {
            var entry = entries[label.EntryId!];
            entry.Source.Should().Be(PostingSource.Manual);
            BelgianWorkingDays.IsWorkingDay(entry.PostingDate).Should().BeFalse();
        }
    }

    [Fact]
    public void Clean_manual_entries_are_posted_on_working_days_only()
    {
        var clean = LedgerGenerator.Generate(GeneratorConfig.ForScenario("clean"), seed: 1);

        clean.Entries.Where(e => e.Source == PostingSource.Manual)
            .Should().OnlyContain(e => BelgianWorkingDays.IsWorkingDay(e.PostingDate));
    }

    [Fact]
    public void Approval_follows_the_limits()
    {
        foreach (var entry in _default.Entries.Where(e => e.Source == PostingSource.Manual))
        {
            var expected = entry.Amount >= 25_000m ? "U07" : entry.Amount >= 5_000m ? "U06" : null;
            entry.ApprovedBy.Should().Be(expected, because: $"{entry.EntryId} has amount {entry.Amount}");
        }
    }

    [Fact]
    public void Fabricated_amount_share_labels_roughly_that_share_of_invoices()
    {
        var config = GeneratorConfig.ForScenario("clean") with { FabricatedAmountShare = 0.10 };
        var ledger = LedgerGenerator.Generate(config, seed: 4);

        var fabricated = Anomalies(ledger, AnomalyTypes.FabricatedAmounts).Count();

        // About 10% of ~5,000 ordinary invoices; 400-600 is a band of more than 4 standard deviations.
        fabricated.Should().BeInRange(400, 600);
    }

    [Fact]
    public void Invalid_config_is_rejected()
    {
        var bad = new GeneratorConfig { HardVariantShare = 1.5 };

        var act = () => LedgerGenerator.Generate(bad, seed: 1);

        act.Should().Throw<ArgumentOutOfRangeException>().WithParameterName("HardVariantShare");
    }
}
