namespace AuditAnalytics.Generator;

/// <summary>
/// Every modelling choice of the synthetic ledger (docs/DECISIONS.md ADR-0012, ADR-0013).
/// Values are fixed a priori and documented in docs/DATA_GENERATION.md; they are
/// not tuned to make detectors look good.
/// </summary>
public sealed record GeneratorConfig
{
    public string Scenario { get; init; } = "default";
    public int FiscalYear { get; init; } = 2025;

    public int VendorCount { get; init; } = 120;
    public int PurchaseInvoiceCount { get; init; } = 5_000;
    public int SalesInvoiceCount { get; init; } = 1_500;
    public int ManualJournalsPerMonth { get; init; } = 30;

    /// <summary>From this amount a purchase or manual journal needs the controller's approval. Illustrative value.</summary>
    public decimal SecondApproverLimit { get; init; } = 5_000m;

    /// <summary>From this amount the CFO must approve. Illustrative value.</summary>
    public decimal CfoApprovalLimit { get; init; } = 25_000m;

    public LookalikeSettings Lookalikes { get; init; } = new();
    public AnomalyCounts Anomalies { get; init; } = new();

    /// <summary>Share of injected anomalies that use the hard variant (0 = all easy, 1 = all hard).</summary>
    public double HardVariantShare { get; init; } = 0.5;

    /// <summary>
    /// Share of ordinary purchase invoices whose amount is replaced by a "human-invented" amount,
    /// for the ledger-level Benford evaluation. 0 in the standard scenarios.
    /// </summary>
    public double FabricatedAmountShare { get; init; }

    public static GeneratorConfig ForScenario(string scenario) => scenario switch
    {
        "clean" => new GeneratorConfig { Scenario = "clean", Anomalies = AnomalyCounts.None },
        "default" => new GeneratorConfig(),
        "hard" => new GeneratorConfig { Scenario = "hard", HardVariantShare = 1.0 },
        _ => throw new ArgumentException($"Unknown scenario '{scenario}'. Use clean, default or hard.", nameof(scenario)),
    };

    /// <summary>
    /// A ledger about one tenth of the full size, for the sample data in git and for quick demos.
    /// Anomaly counts are divided by five (at least one of each), so every type still appears.
    /// </summary>
    public GeneratorConfig Small() => this with
    {
        VendorCount = 30,
        PurchaseInvoiceCount = 500,
        SalesInvoiceCount = 150,
        ManualJournalsPerMonth = 5,
        Anomalies = Anomalies == AnomalyCounts.None ? AnomalyCounts.None : new AnomalyCounts
        {
            DuplicateInvoice = Fifth(Anomalies.DuplicateInvoice),
            ThresholdHugging = Fifth(Anomalies.ThresholdHugging),
            SplitPurchase = Fifth(Anomalies.SplitPurchase),
            RoundAmount = Fifth(Anomalies.RoundAmount),
            OffHoursPosting = Fifth(Anomalies.OffHoursPosting),
            SequenceGap = Fifth(Anomalies.SequenceGap),
            SequenceDuplicate = Fifth(Anomalies.SequenceDuplicate),
            AccountOutlier = Fifth(Anomalies.AccountOutlier),
        },
    };

    private static int Fifth(int count) => count == 0 ? 0 : Math.Max(1, count / 5);

    /// <summary>Fails loudly on settings that would produce a meaningless ledger.</summary>
    public void Validate()
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(FiscalYear, 2000);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(FiscalYear, 2100);
        ArgumentOutOfRangeException.ThrowIfLessThan(VendorCount, 10);
        ArgumentOutOfRangeException.ThrowIfLessThan(PurchaseInvoiceCount, 100);
        ArgumentOutOfRangeException.ThrowIfNegative(SalesInvoiceCount);
        ArgumentOutOfRangeException.ThrowIfNegative(ManualJournalsPerMonth);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(SecondApproverLimit);
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(CfoApprovalLimit, SecondApproverLimit);
        RequireShare(HardVariantShare, nameof(HardVariantShare));
        RequireShare(FabricatedAmountShare, nameof(FabricatedAmountShare));
        Lookalikes.Validate();
        Anomalies.Validate();
    }

    internal static void RequireShare(double value, string name)
    {
        if (value is < 0 or > 1 || double.IsNaN(value))
        {
            throw new ArgumentOutOfRangeException(name, value, "must be between 0 and 1");
        }
    }
}

/// <summary>Benign entries that resemble anomalies, so false positives can be measured (ADR-0012).</summary>
public sealed record LookalikeSettings
{
    /// <summary>Share of weeks in which the Friday sales-interface batch posts on Saturday.</summary>
    public double SaturdayBatchWeekShare { get; init; } = 0.15;

    /// <summary>Share of month-end accruals booked as a round estimate (multiple of 100 or 1,000).</summary>
    public double RoundAccrualShare { get; init; } = 0.30;

    /// <summary>Share of purchase invoices that are a legitimate one-off purchase 8-15x the usual size.</summary>
    public double OneOffLargePurchaseShare { get; init; } = 0.005;

    /// <summary>Vendors that invoice the same amount every month (rent, subscriptions).</summary>
    public int RecurringVendorCount { get; init; } = 3;

    internal void Validate()
    {
        GeneratorConfig.RequireShare(SaturdayBatchWeekShare, nameof(SaturdayBatchWeekShare));
        GeneratorConfig.RequireShare(RoundAccrualShare, nameof(RoundAccrualShare));
        GeneratorConfig.RequireShare(OneOffLargePurchaseShare, nameof(OneOffLargePurchaseShare));
        ArgumentOutOfRangeException.ThrowIfNegative(RecurringVendorCount);
    }
}

/// <summary>Number of injected anomalies per type (ADR-0013). A split purchase counts as one group.</summary>
public sealed record AnomalyCounts
{
    public static AnomalyCounts None { get; } = new()
    {
        DuplicateInvoice = 0,
        ThresholdHugging = 0,
        SplitPurchase = 0,
        RoundAmount = 0,
        OffHoursPosting = 0,
        SequenceGap = 0,
        SequenceDuplicate = 0,
        AccountOutlier = 0,
    };

    public int DuplicateInvoice { get; init; } = 25;
    public int ThresholdHugging { get; init; } = 20;
    public int SplitPurchase { get; init; } = 10;
    public int RoundAmount { get; init; } = 15;
    public int OffHoursPosting { get; init; } = 15;
    public int SequenceGap { get; init; } = 5;
    public int SequenceDuplicate { get; init; } = 5;
    public int AccountOutlier { get; init; } = 15;

    internal void Validate()
    {
        foreach (var count in new[] { DuplicateInvoice, ThresholdHugging, SplitPurchase, RoundAmount, OffHoursPosting, SequenceGap, SequenceDuplicate, AccountOutlier })
        {
            ArgumentOutOfRangeException.ThrowIfNegative(count);
        }
    }
}
