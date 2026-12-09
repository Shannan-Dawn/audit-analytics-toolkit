using AuditAnalytics.Core.Ledger;

namespace AuditAnalytics.Core.Tests.Detection;

/// <summary>Builds small, readable two-line entries for detector tests.</summary>
internal static class TestEntries
{
    private static int _counter;

    public static JournalEntry Entry(
        decimal amount,
        DocumentSeries series = DocumentSeries.PI,
        string? date = null,
        PostingSource? source = null,
        string? vendor = null,
        string? invoice = null,
        string? documentDate = null,
        string account = "611000",
        int? number = null,
        string? id = null)
    {
        var n = Interlocked.Increment(ref _counter);
        var posting = DateOnly.Parse(date ?? "2025-06-04", System.Globalization.CultureInfo.InvariantCulture); // a Wednesday
        return new JournalEntry
        {
            EntryId = id ?? $"T{n:00000}",
            Series = series,
            DocumentNumber = number ?? n,
            PostingDate = posting,
            DocumentDate = documentDate is null ? posting : DateOnly.Parse(documentDate, System.Globalization.CultureInfo.InvariantCulture),
            VendorId = series is DocumentSeries.PI or DocumentSeries.PP ? vendor ?? "V001" : vendor,
            InvoiceNumber = series is DocumentSeries.PI or DocumentSeries.PP ? invoice ?? $"INV-{n}" : invoice,
            Description = "test",
            CreatedBy = "U01",
            Source = source ?? (series is DocumentSeries.PI or DocumentSeries.JV ? PostingSource.Manual : PostingSource.Automated),
            Lines = [new JournalLine(1, account, amount, 0m), new JournalLine(2, "440000", 0m, amount)],
        };
    }
}
