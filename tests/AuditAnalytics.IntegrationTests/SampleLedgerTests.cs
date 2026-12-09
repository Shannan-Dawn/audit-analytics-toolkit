using AuditAnalytics.Core.Detection;
using AuditAnalytics.Core.Ledger;
using AuditAnalytics.Csv;

namespace AuditAnalytics.IntegrationTests;

/// <summary>
/// End-to-end smoke test: read the committed sample ledger through the strict CSV reader and
/// run every detector. Checks plumbing and determinism, not detection quality (that is M3).
/// </summary>
public sealed class SampleLedgerTests
{
    private static async Task<List<JournalEntry>> LoadSampleAsync()
    {
        var path = Path.Combine(RepositoryRoot(), "data", "sample", "default-small-seed42", "ledger.csv");
        using var reader = new StreamReader(path);
        var entries = new List<JournalEntry>();
        await foreach (var entry in LedgerCsvReader.ReadAsync(reader, TestContext.Current.CancellationToken))
        {
            entries.Add(entry);
        }

        return entries;
    }

    [Fact]
    public async Task Every_detector_runs_on_the_sample_and_only_references_existing_entries()
    {
        var ledger = await LoadSampleAsync();
        var ids = ledger.Select(e => e.EntryId).ToHashSet(StringComparer.Ordinal);

        foreach (var detector in DetectorCatalog.Create(DetectorOptions.Default))
        {
            var result = detector.Run(ledger);

            result.DetectorId.Should().Be(detector.Descriptor.Id);
            result.PopulationCount.Should().BePositive(detector.Descriptor.Id);
            result.Findings.SelectMany(f => f.EntryIds).Should().OnlyContain(id => ids.Contains(id), detector.Descriptor.Id);
            result.Findings.Should().OnlyContain(f => f.DetectorId == detector.Descriptor.Id && !string.IsNullOrWhiteSpace(f.Reason));
        }
    }

    [Fact]
    public async Task Running_twice_gives_identical_findings_in_identical_order()
    {
        var ledger = await LoadSampleAsync();

        foreach (var detector in DetectorCatalog.Create(DetectorOptions.Default))
        {
            var first = detector.Run(ledger).Findings.Select(f => f.Reason).ToList();
            var second = detector.Run(ledger).Findings.Select(f => f.Reason).ToList();

            second.Should().Equal(first, detector.Descriptor.Id);
        }
    }

    private static string RepositoryRoot()
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
        {
            if (File.Exists(Path.Combine(dir.FullName, "AuditAnalytics.slnx")))
            {
                return dir.FullName;
            }
        }

        throw new InvalidOperationException("Repository root not found.");
    }
}
