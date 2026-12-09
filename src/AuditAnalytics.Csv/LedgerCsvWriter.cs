using System.Globalization;
using AuditAnalytics.Core.Ledger;

namespace AuditAnalytics.Csv;

/// <summary>Writes entries in the ledger CSV format, one row per journal line.</summary>
public static class LedgerCsvWriter
{
    public static async Task WriteAsync(IEnumerable<JournalEntry> entries, TextWriter output, CancellationToken cancellationToken)
    {
        var csv = new CsvRecordWriter(output);
        await csv.WriteRecordAsync(LedgerCsvFormat.Columns, cancellationToken);

        foreach (var entry in entries)
        {
            foreach (var line in entry.Lines)
            {
                await csv.WriteRecordAsync(
                [
                    entry.EntryId,
                    entry.Series.ToString(),
                    entry.DocumentNumber.ToString(CultureInfo.InvariantCulture),
                    line.LineNumber.ToString(CultureInfo.InvariantCulture),
                    LedgerCsvFormat.FormatDate(entry.PostingDate),
                    LedgerCsvFormat.FormatDate(entry.DocumentDate),
                    line.Account,
                    LedgerCsvFormat.FormatAmount(line.Debit),
                    LedgerCsvFormat.FormatAmount(line.Credit),
                    entry.VendorId ?? string.Empty,
                    entry.InvoiceNumber ?? string.Empty,
                    entry.Description,
                    entry.CreatedBy,
                    entry.ApprovedBy ?? string.Empty,
                    LedgerCsvFormat.FormatSource(entry.Source),
                ], cancellationToken);
            }
        }

        await output.FlushAsync(cancellationToken);
    }
}
