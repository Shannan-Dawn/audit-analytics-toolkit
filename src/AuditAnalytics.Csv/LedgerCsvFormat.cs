using System.Globalization;
using System.Text.RegularExpressions;
using AuditAnalytics.Core.Ledger;

namespace AuditAnalytics.Csv;

/// <summary>The ledger CSV contract from docs/DECISIONS.md ADR-0011, shared by reader and writer.</summary>
internal static partial class LedgerCsvFormat
{
    public const string DateFormat = "yyyy-MM-dd";

    public static readonly string[] Columns =
    [
        "entry_id", "series", "document_number", "line_number", "posting_date", "document_date",
        "account", "debit", "credit", "vendor_id", "invoice_number", "description",
        "created_by", "approved_by", "source",
    ];

    /// <summary>
    /// Plain amount: digits, optionally a dot and one or two decimals. Anything else
    /// (thousands separators, decimal comma, exponent, sign) is rejected instead of
    /// guessed, because a wrong guess turns 1.250 into 1.25.
    /// </summary>
    [GeneratedRegex(@"^(0|[1-9][0-9]*)(\.[0-9]{1,2})?$", RegexOptions.CultureInvariant)]
    public static partial Regex AmountPattern();

    public static string FormatAmount(decimal value) => value.ToString("0.00", CultureInfo.InvariantCulture);

    public static string FormatDate(DateOnly value) => value.ToString(DateFormat, CultureInfo.InvariantCulture);

    public static string FormatSource(PostingSource source) => source switch
    {
        PostingSource.Manual => "manual",
        PostingSource.Automated => "automated",
        _ => throw new ArgumentOutOfRangeException(nameof(source), source, null),
    };

    /// <summary>Exact, case-sensitive match on a series name; numeric strings like "3" are rejected.</summary>
    public static bool TryParseSeries(string text, out DocumentSeries series)
    {
        foreach (var candidate in Enum.GetValues<DocumentSeries>())
        {
            if (string.Equals(candidate.ToString(), text, StringComparison.Ordinal))
            {
                series = candidate;
                return true;
            }
        }

        series = default;
        return false;
    }

    public static bool TryParseSource(string text, out PostingSource source)
    {
        switch (text)
        {
            case "manual":
                source = PostingSource.Manual;
                return true;
            case "automated":
                source = PostingSource.Automated;
                return true;
            default:
                source = default;
                return false;
        }
    }
}
