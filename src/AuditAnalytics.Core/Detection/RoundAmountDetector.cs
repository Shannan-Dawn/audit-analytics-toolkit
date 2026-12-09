using AuditAnalytics.Core.Ledger;
using static AuditAnalytics.Core.Detection.DetectionHelpers;

namespace AuditAnalytics.Core.Detection;

/// <param name="MinimumAmount">Smaller amounts are ignored: a round 200 is rarely meaningful.</param>
/// <param name="Unit">An amount is round when it is a multiple of this unit.</param>
public sealed record RoundAmountOptions(decimal MinimumAmount, decimal Unit)
{
    public static RoundAmountOptions Default { get; } = new(1_000m, 100m);
}

/// <summary>Detector 5 (ADR-0016): manual entries with round amounts, a typical sign of an estimate.</summary>
public sealed class RoundAmountDetector(RoundAmountOptions options) : IDetector
{
    public const string Id = "ROUND_AMOUNT";

    public DetectorDescriptor Descriptor { get; } = new()
    {
        Id = Id,
        Name = "Round amounts in manual entries",
        Objective = "Identify manual entries with round amounts, which often indicate estimates, plugs or invented figures.",
        Population = "Manual purchase invoices (PI) and manual journals (JV).",
        Assertions = [AuditAssertion.Accuracy],
        FindingIndicates = "The amount is likely an estimate or a figure that was not taken from a source document.",
        FindingDoesNotProve = "That the amount is wrong. Rent, fixed fees and accrual estimates are legitimately round.",
        FollowUp = "Ask for the basis of the estimate and recompute it; vouch to a contract or calculation.",
        WhenNotToUse = "For entities whose normal transactions are round (fixed fees, rent-heavy businesses, budgets), and for automated postings.",
        Parameters = new Dictionary<string, string>
        {
            ["minimum_amount"] = Money(options.MinimumAmount),
            ["unit"] = Money(options.Unit),
            ["score"] = "1.0 for multiples of 1,000; 0.5 otherwise",
        },
    };

    public bool IsInScope(JournalEntry entry) => IsManualPurchaseOrJournal(entry);

    public DetectorResult Run(IReadOnlyList<JournalEntry> ledger)
    {
        var population = ledger.Where(IsInScope).ToList();
        var findings = population
            .Where(e => e.Amount >= options.MinimumAmount && e.Amount % options.Unit == 0)
            .Select(e =>
            {
                var thousands = e.Amount % 1_000m == 0;
                return new Finding(Id, [e.EntryId], null, thousands ? 1.0 : 0.5,
                    $"Amount {Money(e.Amount)} is a multiple of {Money(thousands ? 1_000m : options.Unit)}.");
            });

        return Result(Id, population, findings);
    }
}
