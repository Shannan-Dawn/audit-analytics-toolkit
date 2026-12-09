using AuditAnalytics.Core.Ledger;
using static AuditAnalytics.Core.Detection.DetectionHelpers;

namespace AuditAnalytics.Core.Detection;

/// <param name="Limits">The client's approval limits.</param>
/// <param name="WindowDays">Maximum days between the first and last invoice of a group.</param>
/// <param name="MinimumPartShare">Only invoices of at least this share of the limit can be parts of a split.</param>
public sealed record SplitPurchaseOptions(ApprovalLimits Limits, int WindowDays, decimal MinimumPartShare)
{
    public static SplitPurchaseOptions Default { get; } = new(ApprovalLimits.Default, 7, 0.30m);
}

/// <summary>Detector 4 (ADR-0016): several invoices below a limit that together exceed it.</summary>
public sealed class SplitPurchaseDetector(SplitPurchaseOptions options) : IDetector
{
    public const string Id = "SPLIT_PURCHASE";

    public DetectorDescriptor Descriptor { get; } = new()
    {
        Id = Id,
        Name = "Possible split purchases",
        Objective = "Identify one purchase that may have been booked as several smaller invoices to stay below an approval limit.",
        Population = "Purchase invoices (PI) with a vendor.",
        Assertions = [AuditAssertion.Occurrence],
        FindingIndicates = "A vendor issued several material invoices within a short period, each below a limit but together above it.",
        FindingDoesNotProve = "That the purchase was split on purpose. Frequent suppliers legitimately invoice several deliveries per week.",
        FollowUp = "Compare with purchase orders and delivery notes; ask whether it was one purchase; check who approved each part.",
        WhenNotToUse = "For high-frequency vendors (daily deliveries, utilities) unless reviewed separately; when the approval matrix is unknown.",
        Parameters = new Dictionary<string, string>
        {
            ["approval_limits"] = string.Join(", ", options.Limits.Limits.Select(Money)),
            ["window_days"] = Text($"{options.WindowDays} (between first and last document date)"),
            ["minimum_part"] = Text($"{Percent((double)options.MinimumPartShare)} of the limit"),
        },
    };

    public bool IsInScope(JournalEntry entry) => entry.Series == DocumentSeries.PI && entry.VendorId is not null;

    public DetectorResult Run(IReadOnlyList<JournalEntry> ledger)
    {
        var population = ledger.Where(IsInScope).ToList();
        var findings = new List<Finding>();
        var used = new HashSet<string>(StringComparer.Ordinal);

        // Highest limit first, so a group against 25,000 is not also reported in pieces against 5,000.
        foreach (var limit in options.Limits.Limits.OrderDescending())
        {
            foreach (var vendor in population.GroupBy(e => e.VendorId!, StringComparer.Ordinal))
            {
                var candidates = vendor
                    .Where(e => e.Amount >= limit * options.MinimumPartShare && e.Amount < limit && !used.Contains(e.EntryId))
                    .OrderBy(e => e.DocumentDate)
                    .ThenBy(e => e.EntryId, StringComparer.Ordinal)
                    .ToList();

                for (var i = 0; i < candidates.Count;)
                {
                    var window = candidates
                        .Skip(i)
                        .TakeWhile(e => e.DocumentDate.DayNumber - candidates[i].DocumentDate.DayNumber <= options.WindowDays)
                        .ToList();
                    var total = window.Sum(e => e.Amount);

                    if (window.Count >= 2 && total >= limit)
                    {
                        used.UnionWith(window.Select(e => e.EntryId));
                        findings.Add(new Finding(Id, window.Select(e => e.EntryId).ToList(), null, (double)(total / limit),
                            Text($"{window.Count} invoices from {vendor.Key} between {window[0].DocumentDate:yyyy-MM-dd} and {window[^1].DocumentDate:yyyy-MM-dd} total {Money(total)}, above the {Money(limit)} limit; each is below it.")));
                        i += window.Count;
                    }
                    else
                    {
                        i++;
                    }
                }
            }
        }

        return Result(Id, population, findings);
    }
}
