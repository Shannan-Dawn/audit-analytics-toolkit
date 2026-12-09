namespace AuditAnalytics.Core.Ledger;

/// <summary>Document series; each has its own sequential numbering per fiscal year.</summary>
public enum DocumentSeries
{
    /// <summary>Purchase invoice.</summary>
    PI,

    /// <summary>Payment to a vendor.</summary>
    PP,

    /// <summary>Sales invoice.</summary>
    SI,

    /// <summary>Payroll.</summary>
    PR,

    /// <summary>Depreciation.</summary>
    DP,

    /// <summary>Manual journal voucher.</summary>
    JV,
}

public enum PostingSource
{
    Manual,
    Automated,
}

/// <summary>One debit or credit line of a journal entry. Exactly one of the two amounts is positive.</summary>
public sealed record JournalLine(int LineNumber, string Account, decimal Debit, decimal Credit);

/// <summary>
/// A journal entry (document): the unit of analysis for every detector.
/// <see cref="EntryId"/> is the system's unique key; <see cref="Series"/> plus
/// <see cref="DocumentNumber"/> is the business document number, which can have
/// gaps or be reused, and that is exactly what the sequence test looks for.
/// </summary>
public sealed record JournalEntry
{
    public required string EntryId { get; init; }
    public required DocumentSeries Series { get; init; }
    public required int DocumentNumber { get; init; }
    public required DateOnly PostingDate { get; init; }
    public required DateOnly DocumentDate { get; init; }
    public string? VendorId { get; init; }
    public string? InvoiceNumber { get; init; }
    public required string Description { get; init; }
    public required string CreatedBy { get; init; }
    public string? ApprovedBy { get; init; }
    public required PostingSource Source { get; init; }
    public required IReadOnlyList<JournalLine> Lines { get; init; }

    /// <summary>The entry's amount: its total debit (equal to total credit when balanced).</summary>
    public decimal Amount => Lines.Sum(l => l.Debit);
}
