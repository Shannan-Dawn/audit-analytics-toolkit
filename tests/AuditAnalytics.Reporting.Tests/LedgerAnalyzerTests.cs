using System.Text.Json;
using AuditAnalytics.Core.Detection;
using AuditAnalytics.Core.Ledger;

namespace AuditAnalytics.Reporting.Tests;

public sealed class LedgerAnalyzerTests
{
    [Fact]
    public async Task Sample_ledger_runs_all_eight_tests_with_working_paper_references()
    {
        var analysis = await Sample.AnalyzeAsync();

        analysis.Tests.Select(t => t.Reference).Should().Equal(Enumerable.Range(1, 8).Select(i => $"JET-{i:00}"));
        analysis.Tests.Should().OnlyContain(t => t.IsApplicable);
        analysis.Ledger.FileName.Should().Be("ledger.csv");
        analysis.Ledger.EntryCount.Should().Be(analysis.EntriesById.Count);
    }

    [Fact]
    public async Task Results_equal_running_the_detectors_directly()
    {
        var analysis = await Sample.AnalyzeAsync();
        var entries = analysis.EntriesById.Values.OrderBy(e => e.EntryId, StringComparer.Ordinal).ToList();

        var direct = DetectorCatalog.Create(DetectorOptions.Default).Select(d => d.Run(entries).Findings.Count);

        analysis.Tests.Select(t => t.Result!.Findings.Count).Should().Equal(direct);
    }

    [Fact]
    public async Task File_hash_matches_the_hash_the_generator_recorded_in_the_manifest()
    {
        var manifestPath = Path.Combine(Path.GetDirectoryName(Sample.LedgerPath)!, "manifest.json");
        using var manifest = JsonDocument.Parse(await File.ReadAllTextAsync(manifestPath, TestContext.Current.CancellationToken));
        var expected = manifest.RootElement.GetProperty("sha256").GetProperty("ledger.csv").GetString();

        var analysis = await Sample.AnalyzeAsync();

        analysis.Ledger.Sha256.Should().Be(expected);
    }

    [Fact]
    public async Task Benford_is_not_applicable_without_purchase_invoices_and_the_other_tests_still_run()
    {
        var csv = Sample.Header + "\n" + Sample.Rows("JE-1", DocumentSeries.PP, 1, "120.00", "Payment");

        var analysis = await Sample.AnalyzeCsvAsync(csv);

        var benford = analysis.Tests.Single(t => t.Descriptor.Id == BenfordDetector.Id);
        benford.IsApplicable.Should().BeFalse();
        benford.NotApplicableReason.Should().Contain("purchase-invoice");
        analysis.Tests.Where(t => t != benford).Should().OnlyContain(t => t.IsApplicable);
    }

    [Fact]
    public async Task Malformed_csv_is_rejected_with_the_row_number()
    {
        var csv = Sample.Header + "\n" + Sample.Rows("JE-1", DocumentSeries.PI, 1, "1.234,50", "Belgian amount");

        var act = () => Sample.AnalyzeCsvAsync(csv);

        (await act.Should().ThrowAsync<AuditAnalytics.Csv.LedgerFormatException>()).Which.Row.Should().Be(2);
    }
}
