using AuditAnalytics.Core.Ledger;
using AuditAnalytics.Generator.GroundTruth;
using AuditAnalytics.Generator.MasterData;

namespace AuditAnalytics.Generator;

/// <summary>
/// A mutable entry under construction. Every generated entry has exactly two lines
/// (one debit, one credit), so a draft only needs two accounts and one amount.
/// Entry ids and document numbers are assigned at the very end, in posting-date
/// order, so they cannot reveal which entries were injected.
/// </summary>
internal sealed class EntryDraft
{
    public required DocumentSeries Series { get; init; }
    public required PostingSource Source { get; init; }
    public required string DebitAccount { get; init; }
    public required string CreditAccount { get; init; }
    public required decimal Amount { get; set; }
    public required DateOnly DocumentDate { get; set; }
    public required DateOnly PostingDate { get; set; }
    public required string Description { get; init; }
    public required string CreatedBy { get; init; }
    public string? ApprovedBy { get; set; }
    public Vendor? Vendor { get; init; }
    public string? InvoiceNumber { get; set; }

    public List<DraftLabel> Labels { get; } = [];

    public bool HasAnomaly => Labels.Exists(l => l.Kind == LabelKind.Anomaly);

    public bool HasLabelOfKind(LabelKind kind) => Labels.Exists(l => l.Kind == kind);

    public void Label(string anomalyType, LabelKind kind, string note, string? variant = null, string? groupId = null) =>
        Labels.Add(new DraftLabel(anomalyType, kind, variant, groupId, note));
}

internal sealed record DraftLabel(string AnomalyType, LabelKind Kind, string? Variant, string? GroupId, string Note);
