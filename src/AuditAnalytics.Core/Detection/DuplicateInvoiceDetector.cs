using AuditAnalytics.Core.Ledger;
using static AuditAnalytics.Core.Detection.DetectionHelpers;

namespace AuditAnalytics.Core.Detection;

/// <param name="AmountTolerance">Rule B: maximum relative difference between two amounts (0.005 = 0.5%).</param>
/// <param name="DateWindowDays">Rule B: maximum number of days between the two document dates.</param>
public sealed record DuplicateInvoiceOptions(decimal AmountTolerance, int DateWindowDays)
{
    public static DuplicateInvoiceOptions Default { get; } = new(0.005m, 30);
}

/// <summary>
/// Detector 2 (ADR-0016): possible duplicate purchase invoices from the same vendor.
/// Rule A: same normalised invoice number. Rule B: different number, but amount and date close.
/// </summary>
public sealed class DuplicateInvoiceDetector(DuplicateInvoiceOptions options) : IDetector
{
    public const string Id = "DUPLICATE_INVOICE";
    private const double SameReferenceScore = 1.0;
    private const double NearMatchScore = 0.75;

    public DetectorDescriptor Descriptor { get; } = new()
    {
        Id = Id,
        Name = "Possible duplicate purchase invoices",
        Objective = "Identify invoices that may have been recorded (and paid) twice.",
        Population = "Purchase invoices (PI) with a vendor and an invoice number.",
        Assertions = [AuditAssertion.Occurrence],
        FindingIndicates = "Two or more invoices from one vendor look like the same document: the same reference after normalisation (rule A), or nearly the same amount and date (rule B).",
        FindingDoesNotProve = "That the vendor was paid twice. Recurring monthly invoices, instalments and corrected re-issues look alike.",
        FollowUp = "Vouch both invoices to the source documents; check for a credit note, a reversal or recovery of an overpayment; check the payment run.",
        WhenNotToUse = "For vendors that legitimately invoice identical amounts often (subscriptions, rent, utilities with fixed instalments) without reviewing those separately; when invoice numbers are not captured.",
        Parameters = new Dictionary<string, string>
        {
            ["rule_a"] = "same vendor and same invoice number after normalisation (uppercase, letters and digits only, leading zeros removed)",
            ["rule_b_amount_tolerance"] = Percent((double)options.AmountTolerance),
            ["rule_b_date_window_days"] = Text($"{options.DateWindowDays}"),
        },
    };

    public bool IsInScope(JournalEntry entry) => entry.Series == DocumentSeries.PI && entry.VendorId is not null && entry.InvoiceNumber is not null;

    public DetectorResult Run(IReadOnlyList<JournalEntry> ledger)
    {
        var population = ledger.Where(IsInScope).ToList();
        var findings = new List<Finding>();

        foreach (var vendor in population.GroupBy(e => e.VendorId!, StringComparer.Ordinal))
        {
            var invoices = vendor.ToList();
            findings.AddRange(SameReference(vendor.Key, invoices));
            findings.AddRange(NearMatches(vendor.Key, invoices));
        }

        return Result(Id, population, findings);
    }

    /// <summary>Uppercase, letters and digits only, leading zeros removed: "inv-00123" becomes "INV00123", "00123" becomes "123".</summary>
    public static string Normalise(string invoiceNumber) =>
        new string(invoiceNumber.Where(char.IsAsciiLetterOrDigit).Select(char.ToUpperInvariant).ToArray()).TrimStart('0');

    private static IEnumerable<Finding> SameReference(string vendorId, List<JournalEntry> invoices) =>
        invoices
            .GroupBy(e => Normalise(e.InvoiceNumber!), StringComparer.Ordinal)
            .Where(g => g.Count() > 1)
            .Select(g =>
            {
                var ids = g.Select(e => e.EntryId).Order(StringComparer.Ordinal).ToList();
                return new Finding(Id, ids, null, SameReferenceScore,
                    Text($"{ids.Count} invoices from {vendorId} share invoice number {g.First().InvoiceNumber} after normalisation (amounts {string.Join(", ", g.Select(e => Money(e.Amount)))})."));
            });

    private IEnumerable<Finding> NearMatches(string vendorId, List<JournalEntry> invoices)
    {
        // Sorted by amount, the amounts within tolerance of invoice i form a contiguous run after i.
        var byAmount = invoices.OrderBy(e => e.Amount).ThenBy(e => e.EntryId, StringComparer.Ordinal).ToList();

        for (var i = 0; i < byAmount.Count; i++)
        {
            var a = byAmount[i];
            for (var j = i + 1; j < byAmount.Count && byAmount[j].Amount - a.Amount <= options.AmountTolerance * byAmount[j].Amount; j++)
            {
                var b = byAmount[j];
                var days = Math.Abs(a.DocumentDate.DayNumber - b.DocumentDate.DayNumber);
                if (days > options.DateWindowDays
                    || string.Equals(Normalise(a.InvoiceNumber!), Normalise(b.InvoiceNumber!), StringComparison.Ordinal))
                {
                    continue; // too far apart, or already reported by rule A
                }

                var (first, second) = string.CompareOrdinal(a.EntryId, b.EntryId) < 0 ? (a, b) : (b, a);
                yield return new Finding(Id, [first.EntryId, second.EntryId], null, NearMatchScore,
                    Text($"Invoices {first.InvoiceNumber} ({Money(first.Amount)}) and {second.InvoiceNumber} ({Money(second.Amount)}) from {vendorId} are {days} days apart with amounts within {Percent((double)options.AmountTolerance)}."));
            }
        }
    }
}
