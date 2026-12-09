using System.Globalization;

namespace AuditAnalytics.Csv;

/// <summary>The input file breaks the ledger format. <see cref="Row"/> is the 1-based physical row (the header is row 1).</summary>
public sealed class LedgerFormatException : Exception
{
    public LedgerFormatException(int row, string reason)
        : base(string.Create(CultureInfo.InvariantCulture, $"Row {row}: {reason}"))
    {
        Row = row;
        Reason = reason;
    }

    public int Row { get; }

    public string Reason { get; }
}
