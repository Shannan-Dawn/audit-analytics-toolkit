using System.Globalization;
using System.Runtime.CompilerServices;
using AuditAnalytics.Core.Ledger;

namespace AuditAnalytics.Csv;

/// <summary>
/// Streams a ledger CSV into journal entries. Memory use grows with the number of
/// distinct entry ids (to detect non-contiguous lines), not with the file size.
/// Every rule violation throws <see cref="LedgerFormatException"/>; nothing is
/// silently skipped or "repaired".
/// </summary>
public static class LedgerCsvReader
{
    public static async IAsyncEnumerable<JournalEntry> ReadAsync(
        TextReader input,
        [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        var csv = new CsvRecordReader(input);

        var header = await csv.ReadRecordAsync(cancellationToken)
            ?? throw new LedgerFormatException(1, "the file is empty; expected a header row");
        var columns = ColumnIndex.FromHeader(header);

        var completedIds = new HashSet<string>(StringComparer.Ordinal);
        ParsedRow? first = null;
        var lines = new List<JournalLine>();

        while (await csv.ReadRecordAsync(cancellationToken) is { } fields)
        {
            var row = ParseRow(csv.RecordNumber, fields, columns);

            if (first is not null && row.Header.EntryId != first.Header.EntryId)
            {
                yield return Complete(first, lines, completedIds);
                first = null;
                lines = [];
            }

            if (first is null)
            {
                if (completedIds.Contains(row.Header.EntryId))
                {
                    throw new LedgerFormatException(row.Row, $"lines of entry '{row.Header.EntryId}' are not contiguous");
                }

                first = row;
            }
            else
            {
                EnsureSameHeader(first, row);
            }

            lines.Add(row.Line);
        }

        if (first is not null)
        {
            yield return Complete(first, lines, completedIds);
        }
    }

    private static JournalEntry Complete(ParsedRow first, List<JournalLine> lines, HashSet<string> completedIds)
    {
        var entry = first.Header with { Lines = lines };
        var errors = JournalEntryValidator.Validate(entry);
        if (errors.Count > 0)
        {
            throw new LedgerFormatException(first.Row, $"entry '{entry.EntryId}': {string.Join("; ", errors)}");
        }

        completedIds.Add(entry.EntryId);
        return entry;
    }

    private static ParsedRow ParseRow(int row, string[] fields, ColumnIndex columns)
    {
        if (fields.Length != columns.Count)
        {
            throw new LedgerFormatException(row,
                string.Create(CultureInfo.InvariantCulture, $"expected {columns.Count} fields but found {fields.Length}"));
        }

        string Text(string column) => fields[columns[column]];
        string? Optional(string column) => Text(column) is { Length: > 0 } value ? value : null;

        int Integer(string column) =>
            int.TryParse(Text(column), NumberStyles.None, CultureInfo.InvariantCulture, out var value)
                ? value
                : throw new LedgerFormatException(row, $"{column} '{Text(column)}' is not a whole number");

        DateOnly Date(string column) =>
            DateOnly.TryParseExact(Text(column), LedgerCsvFormat.DateFormat, CultureInfo.InvariantCulture, DateTimeStyles.None, out var value)
                ? value
                : throw new LedgerFormatException(row, $"{column} '{Text(column)}' is not a date in {LedgerCsvFormat.DateFormat} format");

        decimal Amount(string column)
        {
            var text = Text(column);
            if (!LedgerCsvFormat.AmountPattern().IsMatch(text))
            {
                throw new LedgerFormatException(row,
                    $"{column} '{text}' is not a plain amount (digits, optional '.' and up to two decimals, no thousands separators)");
            }

            return decimal.Parse(text, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture);
        }

        var seriesText = Text("series");
        if (!LedgerCsvFormat.TryParseSeries(seriesText, out var series))
        {
            throw new LedgerFormatException(row, $"series '{seriesText}' is not one of {string.Join(", ", Enum.GetNames<DocumentSeries>())}");
        }

        if (!LedgerCsvFormat.TryParseSource(Text("source"), out var source))
        {
            throw new LedgerFormatException(row, $"source '{Text("source")}' must be 'manual' or 'automated'");
        }

        var header = new JournalEntry
        {
            EntryId = Text("entry_id"),
            Series = series,
            DocumentNumber = Integer("document_number"),
            PostingDate = Date("posting_date"),
            DocumentDate = Date("document_date"),
            VendorId = Optional("vendor_id"),
            InvoiceNumber = Optional("invoice_number"),
            Description = Text("description"),
            CreatedBy = Text("created_by"),
            ApprovedBy = Optional("approved_by"),
            Source = source,
            Lines = [],
        };

        var line = new JournalLine(Integer("line_number"), Text("account"), Amount("debit"), Amount("credit"));
        return new ParsedRow(row, header, line);
    }

    private static void EnsureSameHeader(ParsedRow first, ParsedRow current)
    {
        var a = first.Header;
        var b = current.Header;
        (string Field, bool Same)[] checks =
        [
            ("series", a.Series == b.Series),
            ("document_number", a.DocumentNumber == b.DocumentNumber),
            ("posting_date", a.PostingDate == b.PostingDate),
            ("document_date", a.DocumentDate == b.DocumentDate),
            ("vendor_id", a.VendorId == b.VendorId),
            ("invoice_number", a.InvoiceNumber == b.InvoiceNumber),
            ("description", a.Description == b.Description),
            ("created_by", a.CreatedBy == b.CreatedBy),
            ("approved_by", a.ApprovedBy == b.ApprovedBy),
            ("source", a.Source == b.Source),
        ];

        var differing = checks.Where(c => !c.Same).Select(c => c.Field).ToArray();
        if (differing.Length > 0)
        {
            throw new LedgerFormatException(current.Row,
                $"entry '{a.EntryId}' has a different {string.Join(", ", differing)} than on its first line");
        }
    }

    private sealed record ParsedRow(int Row, JournalEntry Header, JournalLine Line);

    /// <summary>Maps required column names to their position. Extra columns are allowed and ignored.</summary>
    private sealed class ColumnIndex
    {
        private readonly Dictionary<string, int> _positions;

        private ColumnIndex(Dictionary<string, int> positions, int count)
        {
            _positions = positions;
            Count = count;
        }

        public int Count { get; }

        public int this[string column] => _positions[column];

        public static ColumnIndex FromHeader(string[] header)
        {
            if (header.Length == 1 && header[0].Contains(';', StringComparison.Ordinal))
            {
                throw new LedgerFormatException(1,
                    "the file looks semicolon-delimited (common in Excel exports with Belgian regional settings); " +
                    "export it with comma delimiters and '.' as decimal separator");
            }

            var duplicates = header.GroupBy(h => h, StringComparer.Ordinal).Where(g => g.Count() > 1).Select(g => g.Key).ToArray();
            if (duplicates.Length > 0)
            {
                throw new LedgerFormatException(1, $"duplicate column(s): {string.Join(", ", duplicates)}");
            }

            var missing = LedgerCsvFormat.Columns.Except(header, StringComparer.Ordinal).ToArray();
            if (missing.Length > 0)
            {
                throw new LedgerFormatException(1, $"missing column(s): {string.Join(", ", missing)}");
            }

            var positions = header.Select((name, i) => (name, i)).ToDictionary(p => p.name, p => p.i, StringComparer.Ordinal);
            return new ColumnIndex(positions, header.Length);
        }
    }
}
