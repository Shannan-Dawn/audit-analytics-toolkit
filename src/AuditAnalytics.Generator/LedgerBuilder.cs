using System.Globalization;
using AuditAnalytics.Core.Calendar;
using AuditAnalytics.Generator.MasterData;
using AuditAnalytics.Generator.Randomness;

namespace AuditAnalytics.Generator;

/// <summary>
/// Builds one ledger in a fixed order of steps. Each step draws from its own random
/// stream (derived from the seed), so for the same seed the clean base ledger is the
/// same whether or not anomalies are injected later.
/// </summary>
internal sealed partial class LedgerBuilder
{
    private static readonly string[] _apClerks = ["U01", "U02", "U03"];
    private static readonly string[] _accountants = ["U04", "U05"];
    private const string Controller = "U06";
    private const string Cfo = "U07";
    private const string Batch = "BATCH";

    private readonly GeneratorConfig _config;
    private readonly ulong _seed;
    private readonly int _year;
    private readonly IReadOnlyList<DateOnly> _workingDays;
    private readonly DateOnly _lastWorkingDay;
    private readonly List<EntryDraft> _drafts = [];
    private IReadOnlyList<Vendor> _vendors = [];
    private IReadOnlyList<Vendor> _recurringVendors = [];
    private int _groupCounter;

    public LedgerBuilder(GeneratorConfig config, ulong seed)
    {
        _config = config;
        _seed = seed;
        _year = config.FiscalYear;
        _workingDays = BelgianWorkingDays.InYear(_year);
        _lastWorkingDay = _workingDays[^1];
    }

    private enum Stage : ulong
    {
        MasterData = 1,
        Purchases,
        Sales,
        Payroll,
        Depreciation,
        Journals,
        Anomalies,
        SequenceAnomalies,
        Numbering,
    }

    public GeneratedLedger Build()
    {
        var anomalyRng = Rng(Stage.Anomalies);

        CreateMasterData();
        GeneratePurchaseInvoices();
        InjectNewPurchaseAnomalies(anomalyRng);   // threshold-hugging, splits, outliers
        AssignVendorInvoiceNumbers();             // after injection, so numbers follow document dates
        InjectDuplicateInvoices(anomalyRng);      // needs invoice numbers to copy
        InjectFabricatedAmounts(anomalyRng);
        GeneratePayments();                       // after all invoice changes, so every invoice is paid alike
        GenerateSalesInvoices();
        GeneratePayroll();
        GenerateDepreciation();
        GenerateManualJournals();
        InjectRoundAmountJournals(anomalyRng);
        InjectOffHoursPostings(anomalyRng);
        LabelNaturalNearLimitAmounts();
        return Finalise(Rng(Stage.Numbering));
    }

    /// <summary>Independent stream per stage: SplitMix64 mixes seed and stage into a new seed.</summary>
    private Xoshiro256StarStar Rng(Stage stage) =>
        new(new SplitMix64(_seed ^ ((ulong)stage * 0x9E3779B97F4A7C15UL)).Next());

    private void CreateMasterData()
    {
        var rng = Rng(Stage.MasterData);
        _vendors = VendorFactory.Create(_config, rng);
        _recurringVendors = VendorFactory.CreateRecurring(_config, rng);
    }

    private string? Approver(decimal amount) =>
        amount >= _config.CfoApprovalLimit ? Cfo
        : amount >= _config.SecondApproverLimit ? Controller
        : null;

    private string NextGroupId() => string.Create(CultureInfo.InvariantCulture, $"G{++_groupCounter:0000}");

    private static decimal ToAmount(double value) => Math.Max(1.00m, Math.Round((decimal)value, 2, MidpointRounding.ToEven));

    private DateOnly CapToYear(DateOnly date) => date > _lastWorkingDay ? _lastWorkingDay : date;
}
