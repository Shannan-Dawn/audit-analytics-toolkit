using AuditAnalytics.Core.Ledger;
using static AuditAnalytics.Core.Detection.DetectionHelpers;

namespace AuditAnalytics.Core.Detection;

/// <param name="MinimumAmount">Smaller amounts are excluded (their first two digits are partly cents).</param>
/// <param name="SpikeZ">A first-two-digits combination with z above this, and more than expected, is a spike (2.576 = 1% two-sided).</param>
/// <param name="SmallPopulation">Below this count a warning is shown. A rule of thumb of this tool, not a sourced threshold.</param>
public sealed record BenfordOptions(decimal MinimumAmount, double SpikeZ, int SmallPopulation)
{
    public static BenfordOptions Default { get; } = new(10m, 2.576, 1_000);
}

/// <summary>Population-level result: both digit tests and the spikes to drill into. No entry-level findings.</summary>
public sealed record BenfordResult : DetectorResult
{
    public required BenfordTest FirstDigit { get; init; }
    public required BenfordTest FirstTwoDigits { get; init; }
    public required IReadOnlyList<BenfordRow> Spikes { get; init; }
}

/// <summary>Detector 1 (ADR-0016): first-digit and first-two-digits Benford tests on purchase-invoice amounts.</summary>
public sealed class BenfordDetector(BenfordOptions options) : IDetector
{
    public const string Id = "BENFORD";

    /// <summary>One amount making up more than this share of the population suggests fixed or assigned values.</summary>
    private const double DominantAmountShare = 0.05;

    public DetectorDescriptor Descriptor { get; } = new()
    {
        Id = Id,
        Name = "Benford's law: first digit and first two digits",
        Objective = "Screen the population of purchase-invoice amounts for digit patterns that differ from Benford's law, which naturally occurring amounts often follow.",
        Population = Text($"Purchase-invoice (PI) amounts of at least {Money(options.MinimumAmount)}. Payments are excluded because they repeat invoice amounts."),
        Assertions = [AuditAssertion.Occurrence, AuditAssertion.Accuracy],
        FindingIndicates = "Nonconformity (MAD) means the population as a whole has an unusual digit pattern. Spikes show which first-two-digit combinations are over-represented and are the starting point for selecting items.",
        FindingDoesNotProve = "That any individual amount is wrong or invented. Conformity also does not prove the absence of errors: a small number of manipulated amounts barely changes the distribution.",
        FollowUp = "Drill down into the spike combinations (e.g. all amounts starting with 49), look for a common cause (a vendor, a user, a price list), and select items to vouch.",
        WhenNotToUse = "Assigned numbers (invoice or account numbers), amounts with built-in minimums or maximums, narrow ranges (less than about two orders of magnitude), fixed prices or recurring amounts, and small samples. The tool warns about small samples, narrow ranges and dominant amounts.",
        Parameters = new Dictionary<string, string>
        {
            ["minimum_amount"] = Money(options.MinimumAmount),
            ["mad_thresholds_first_digit"] = "0.006 / 0.012 / 0.015 (ADR-0010, provisional)",
            ["mad_thresholds_first_two_digits"] = "0.0012 / 0.0018 / 0.0022 (ADR-0010, provisional)",
            ["spike_z"] = Text($"{options.SpikeZ}"),
        },
    };

    public bool IsInScope(JournalEntry entry) => entry.Series == DocumentSeries.PI && entry.Amount >= options.MinimumAmount;

    public DetectorResult Run(IReadOnlyList<JournalEntry> ledger)
    {
        var population = ledger.Where(IsInScope).ToList();
        var warnings = Warnings(population);

        if (population.Count == 0)
        {
            throw new DetectorNotApplicableException("The Benford test needs at least one purchase-invoice amount of 10.00 or more.");
        }

        var firstDigit = BenfordStatistics.Analyse(population.Select(e => BenfordStatistics.LeadingDigits(e.Amount, 1)).ToList(), 1);
        var firstTwo = BenfordStatistics.Analyse(population.Select(e => BenfordStatistics.LeadingDigits(e.Amount, 2)).ToList(), 2);
        var spikes = firstTwo.Rows
            .Where(r => r.Z > options.SpikeZ && r.Actual > r.Expected)
            .OrderByDescending(r => r.Z)
            .ToList();

        return new BenfordResult
        {
            DetectorId = Id,
            PopulationCount = population.Count,
            PopulationAmount = population.Sum(e => e.Amount),
            Findings = [],
            Warnings = warnings,
            FirstDigit = firstDigit,
            FirstTwoDigits = firstTwo,
            Spikes = spikes,
        };
    }

    private List<string> Warnings(List<JournalEntry> population)
    {
        var warnings = new List<string>();
        if (population.Count < options.SmallPopulation)
        {
            warnings.Add(Text($"Only {population.Count} amounts, fewer than {options.SmallPopulation:N0}: digit frequencies are noisy and conclusions are weak."));
        }

        if (population.Count == 0)
        {
            return warnings;
        }

        var sorted = population.Select(e => e.Amount).Order().ToArray();
        var p5 = sorted[(int)(0.05 * (sorted.Length - 1))];
        var p95 = sorted[(int)(0.95 * (sorted.Length - 1))];
        if (p95 < 100 * p5)
        {
            warnings.Add(Text($"90% of amounts lie between {Money(p5)} and {Money(p95)}, less than two orders of magnitude: Benford's law is not expected to hold."));
        }

        var dominant = population.CountBy(e => e.Amount).MaxBy(p => p.Value);
        if (dominant.Value > DominantAmountShare * population.Count)
        {
            warnings.Add(Text($"The amount {Money(dominant.Key)} occurs {dominant.Value} times ({Percent((double)dominant.Value / population.Count)}): fixed or recurring amounts distort the digit distribution."));
        }

        return warnings;
    }
}
