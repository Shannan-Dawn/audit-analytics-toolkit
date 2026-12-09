using AuditAnalytics.Core.Ledger;
using static AuditAnalytics.Core.Detection.DetectionHelpers;

namespace AuditAnalytics.Core.Detection;

/// <param name="Limits">The client's approval limits.</param>
/// <param name="BandShare">Width of the band below each limit, as a share of the limit (0.05 = 95%-100%).</param>
public sealed record ThresholdHuggingOptions(ApprovalLimits Limits, decimal BandShare)
{
    public static ThresholdHuggingOptions Default { get; } = new(ApprovalLimits.Default, 0.05m);
}

/// <summary>Detector 3 (ADR-0016): manual amounts just below an approval limit.</summary>
public sealed class ThresholdHuggingDetector(ThresholdHuggingOptions options) : IDetector
{
    public const string Id = "THRESHOLD_HUGGING";

    public DetectorDescriptor Descriptor { get; } = new()
    {
        Id = Id,
        Name = "Amounts just below an approval limit",
        Objective = "Identify manual entries that may have been sized to avoid an additional approval.",
        Population = "Manual purchase invoices (PI) and manual journals (JV).",
        Assertions = [AuditAssertion.Occurrence],
        FindingIndicates = "The amount sits in the band just below a limit, where splitting or adjusting amounts to escape approval would show up.",
        FindingDoesNotProve = "That approval was avoided on purpose. Many genuine purchases fall just below a limit by chance.",
        FollowUp = "Inspect approval evidence and the purchase order; check whether related invoices from the same vendor exist around the same date.",
        WhenNotToUse = "When the approval matrix is unknown or differs per entity or department, or when limits changed during the period.",
        Parameters = new Dictionary<string, string>
        {
            ["approval_limits"] = string.Join(", ", options.Limits.Limits.Select(Money)),
            ["band"] = $"{Percent((double)(1 - options.BandShare))} to 100% of a limit (upper bound excluded)",
        },
    };

    public bool IsInScope(JournalEntry entry) => IsManualPurchaseOrJournal(entry);

    public DetectorResult Run(IReadOnlyList<JournalEntry> ledger)
    {
        var population = ledger.Where(IsInScope).ToList();
        var findings = new List<Finding>();

        foreach (var entry in population)
        {
            var limit = options.Limits.Limits.FirstOrDefault(l => entry.Amount >= l * (1 - options.BandShare) && entry.Amount < l);
            if (limit > 0)
            {
                var share = (double)(entry.Amount / limit);
                findings.Add(new Finding(Id, [entry.EntryId], null, share,
                    $"Amount {Money(entry.Amount)} is {Percent(share)} of the {Money(limit)} approval limit."));
            }
        }

        return Result(Id, population, findings);
    }
}
