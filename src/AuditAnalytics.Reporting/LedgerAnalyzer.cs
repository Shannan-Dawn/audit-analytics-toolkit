using System.Security.Cryptography;
using System.Text;
using AuditAnalytics.Core.Detection;
using AuditAnalytics.Core.Ledger;
using AuditAnalytics.Csv;

namespace AuditAnalytics.Reporting;

/// <summary>What the working paper records about the tested file, so findings can be tied to exactly that file.</summary>
public sealed record LedgerFacts(
    string FileName,
    string Sha256,
    int EntryCount,
    DateOnly? FirstPostingDate,
    DateOnly? LastPostingDate,
    decimal TotalDebit);

/// <summary>One test on one ledger: either a result, or the reason it could not be performed.</summary>
public sealed record TestOutcome(string Reference, DetectorDescriptor Descriptor, DetectorResult? Result, string? NotApplicableReason)
{
    public bool IsApplicable => Result is not null;
}

/// <summary>A complete analysis of one ledger. Holds the entries so reports can show entry details.</summary>
public sealed record LedgerAnalysis(LedgerFacts Ledger, IReadOnlyList<TestOutcome> Tests, IReadOnlyDictionary<string, JournalEntry> EntriesById);

/// <summary>Reads a ledger CSV and runs every detector on it (ADR-0019). Stateless; never sees ground truth.</summary>
public static class LedgerAnalyzer
{
    public static async Task<LedgerAnalysis> AnalyzeAsync(Stream csv, string fileName, DetectorOptions options, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(csv);

        using var buffer = new MemoryStream();
        await csv.CopyToAsync(buffer, cancellationToken);
        var sha256 = Convert.ToHexStringLower(SHA256.HashData(buffer.GetBuffer().AsSpan(0, (int)buffer.Length)));
        buffer.Position = 0;

        var entries = new List<JournalEntry>();
        using (var reader = new StreamReader(buffer, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true)))
        {
            await foreach (var entry in LedgerCsvReader.ReadAsync(reader, cancellationToken))
            {
                entries.Add(entry);
            }
        }

        return Analyze(entries, fileName, sha256, options);
    }

    public static LedgerAnalysis Analyze(IReadOnlyList<JournalEntry> entries, string fileName, string sha256, DetectorOptions options)
    {
        ArgumentNullException.ThrowIfNull(entries);

        var facts = new LedgerFacts(
            Path.GetFileName(fileName),
            sha256,
            entries.Count,
            entries.Count == 0 ? null : entries.Min(e => e.PostingDate),
            entries.Count == 0 ? null : entries.Max(e => e.PostingDate),
            entries.Sum(e => e.Amount));

        var tests = DetectorCatalog.Create(options)
            .Select((detector, i) => Run(detector, $"JET-{i + 1:00}", entries))
            .ToList();

        var byId = entries.ToDictionary(e => e.EntryId, StringComparer.Ordinal);
        return new LedgerAnalysis(facts, tests, byId);
    }

    private static TestOutcome Run(IDetector detector, string reference, IReadOnlyList<JournalEntry> entries)
    {
        try
        {
            return new TestOutcome(reference, detector.Descriptor, detector.Run(entries), null);
        }
        catch (DetectorNotApplicableException ex)
        {
            return new TestOutcome(reference, detector.Descriptor, null, ex.Message);
        }
    }
}
