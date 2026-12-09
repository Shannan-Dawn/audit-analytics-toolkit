using AuditAnalytics.Core.Ledger;

namespace AuditAnalytics.Generator.GroundTruth;

/// <summary>How a labelled entry should be treated by the evaluation (ADR-0013).</summary>
public enum LabelKind
{
    /// <summary>An injected anomaly: a positive.</summary>
    Anomaly,

    /// <summary>
    /// The legitimate partner of a pair anomaly (the original of a duplicate invoice, the first
    /// user of a reused document number). Not a positive, but flagging it is not a false positive either.
    /// </summary>
    Counterpart,

    /// <summary>A legitimate entry that resembles an anomaly. A negative; listed to explain false positives.</summary>
    BenignLookalike,
}

public static class AnomalyTypes
{
    public const string DuplicateInvoice = "DUPLICATE_INVOICE";
    public const string ThresholdHugging = "THRESHOLD_HUGGING";
    public const string SplitPurchase = "SPLIT_PURCHASE";
    public const string RoundAmount = "ROUND_AMOUNT";
    public const string OffHoursPosting = "OFF_HOURS_POSTING";
    public const string SequenceGap = "SEQUENCE_GAP";
    public const string SequenceDuplicate = "SEQUENCE_DUPLICATE";
    public const string AccountOutlier = "ACCOUNT_OUTLIER";
    public const string FabricatedAmounts = "FABRICATED_AMOUNTS";
}

/// <summary>
/// One label. <see cref="EntryId"/> is null for <see cref="AnomalyTypes.SequenceGap"/>,
/// because the missing document has no entry; <see cref="Series"/> and
/// <see cref="DocumentNumber"/> identify it instead.
/// </summary>
public sealed record GroundTruthRecord(
    string? EntryId,
    DocumentSeries Series,
    int DocumentNumber,
    string AnomalyType,
    LabelKind Kind,
    string? Variant,
    string? GroupId,
    string Note);
