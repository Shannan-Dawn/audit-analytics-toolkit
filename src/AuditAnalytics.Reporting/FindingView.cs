using System.Globalization;
using AuditAnalytics.Core.Detection;
using AuditAnalytics.Core.Ledger;

namespace AuditAnalytics.Reporting;

/// <summary>A finding with the details of its entries, as shown in the working paper, the API and the UI.</summary>
public sealed record FindingView(
    int Number,
    double Score,
    IReadOnlyList<string> EntryIds,
    string Documents,
    string PostingDates,
    string Vendors,
    decimal Amount,
    string Description,
    string Reason)
{
    public static IReadOnlyList<FindingView> For(DetectorResult result, IReadOnlyDictionary<string, JournalEntry> entriesById)
    {
        ArgumentNullException.ThrowIfNull(result);
        ArgumentNullException.ThrowIfNull(entriesById);

        return result.Findings.Select((f, i) => Create(i + 1, f, entriesById)).ToList();
    }

    private static FindingView Create(int number, Finding finding, IReadOnlyDictionary<string, JournalEntry> entriesById)
    {
        var entries = finding.EntryIds.Select(id => entriesById[id]).ToList();

        // A sequence gap has no entries: the missing document itself is the finding.
        var documents = entries.Count > 0
            ? Join(entries.Select(e => string.Create(CultureInfo.InvariantCulture, $"{e.Series} {e.DocumentNumber}")))
            : finding.Document?.ToString() ?? string.Empty;

        return new FindingView(
            number,
            finding.Score,
            finding.EntryIds,
            documents,
            Join(entries.Select(e => e.PostingDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture))),
            Join(entries.Select(e => e.VendorId ?? string.Empty)),
            entries.Sum(e => e.Amount),
            entries.Count > 0 ? entries[0].Description : string.Empty,
            finding.Reason);
    }

    /// <summary>Distinct values in first-seen order, so three parts from one vendor show the vendor once.</summary>
    private static string Join(IEnumerable<string> values) =>
        string.Join(", ", values.Where(v => v.Length > 0).Distinct(StringComparer.Ordinal));
}
