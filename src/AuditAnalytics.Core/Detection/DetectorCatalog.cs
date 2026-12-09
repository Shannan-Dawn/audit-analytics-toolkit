namespace AuditAnalytics.Core.Detection;

/// <summary>
/// Engagement-level settings. <see cref="ApprovalLimits"/> is shared by the threshold-hugging and
/// split-purchase detectors, so one change to the client's approval matrix updates both.
/// </summary>
public sealed record DetectorOptions
{
    public static DetectorOptions Default { get; } = new();

    public ApprovalLimits ApprovalLimits { get; init; } = ApprovalLimits.Default;
    public BenfordOptions Benford { get; init; } = BenfordOptions.Default;
    public DuplicateInvoiceOptions DuplicateInvoice { get; init; } = DuplicateInvoiceOptions.Default;
    public ThresholdHuggingOptions ThresholdHugging { get; init; } = ThresholdHuggingOptions.Default;
    public SplitPurchaseOptions SplitPurchase { get; init; } = SplitPurchaseOptions.Default;
    public RoundAmountOptions RoundAmount { get; init; } = RoundAmountOptions.Default;
    public AccountOutlierOptions AccountOutlier { get; init; } = AccountOutlierOptions.Default;
}

/// <summary>The eight detectors of ADR-0016, in catalogue order.</summary>
public static class DetectorCatalog
{
    public static IReadOnlyList<IDetector> Create(DetectorOptions options) =>
    [
        new BenfordDetector(options.Benford),
        new DuplicateInvoiceDetector(options.DuplicateInvoice),
        new ThresholdHuggingDetector(options.ThresholdHugging with { Limits = options.ApprovalLimits }),
        new SplitPurchaseDetector(options.SplitPurchase with { Limits = options.ApprovalLimits }),
        new RoundAmountDetector(options.RoundAmount),
        new OffHoursPostingDetector(),
        new DocumentSequenceDetector(),
        new AccountOutlierDetector(options.AccountOutlier),
    ];
}
