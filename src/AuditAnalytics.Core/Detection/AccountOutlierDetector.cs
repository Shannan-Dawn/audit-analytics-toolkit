using AuditAnalytics.Core.Ledger;
using static AuditAnalytics.Core.Detection.DetectionHelpers;

namespace AuditAnalytics.Core.Detection;

/// <param name="MinimumEntries">Accounts with fewer purchase invoices are skipped: the median is not stable.</param>
/// <param name="Threshold">Absolute modified z-score above which an amount is flagged (Iglewicz &amp; Hoaglin, 1993).</param>
public sealed record AccountOutlierOptions(int MinimumEntries, double Threshold)
{
    public static AccountOutlierOptions Default { get; } = new(30, 3.5);
}

/// <summary>
/// Detector 8 (ADR-0016): purchase invoices whose amount is unusual for their account.
/// Uses the modified z-score M = 0.6745 (x - median) / MAD on ln(amount), where MAD is the
/// median absolute deviation (NIST e-Handbook 1.3.5.17). Median and MAD are robust: the
/// outliers being searched for barely move them, unlike the mean and standard deviation.
/// </summary>
public sealed class AccountOutlierDetector(AccountOutlierOptions options) : IDetector
{
    public const string Id = "ACCOUNT_OUTLIER";

    /// <summary>0.6745 makes the MAD comparable to a standard deviation for normally distributed data.</summary>
    private const double Consistency = 0.6745;

    public DetectorDescriptor Descriptor { get; } = new()
    {
        Id = Id,
        Name = "Unusual amounts per account",
        Objective = "Identify purchase invoices that are far larger (or smaller) than what their expense account usually sees.",
        Population = Text($"Purchase invoices (PI), grouped by debit account; accounts with at least {options.MinimumEntries} invoices."),
        Assertions = [AuditAssertion.Accuracy, AuditAssertion.Occurrence],
        FindingIndicates = "The amount is statistically unusual for the account, on a log scale: a possible keying error, mis-coding or an unusual transaction.",
        FindingDoesNotProve = "That the amount is wrong. One-off large purchases are legitimate, and in accounts with very spread-out amounts even a 5x jump is not unusual and will not be flagged.",
        FollowUp = "Vouch to the invoice and contract; check that the account coding is right; ask the budget holder.",
        WhenNotToUse = "For accounts with few entries or mixed kinds of spend, and when amounts are not right-skewed (the log scale assumes they are).",
        Parameters = new Dictionary<string, string>
        {
            ["scale"] = "natural logarithm of the amount",
            ["threshold"] = Text($"|modified z-score| > {options.Threshold}"),
            ["minimum_entries_per_account"] = Text($"{options.MinimumEntries}"),
        },
    };

    public bool IsInScope(JournalEntry entry) => entry.Series == DocumentSeries.PI;

    public DetectorResult Run(IReadOnlyList<JournalEntry> ledger)
    {
        var population = ledger.Where(IsInScope).ToList();
        var findings = new List<Finding>();
        var warnings = new List<string>();

        foreach (var account in population.GroupBy(DebitAccount, StringComparer.Ordinal).OrderBy(g => g.Key, StringComparer.Ordinal))
        {
            var entries = account.ToList();
            if (entries.Count < options.MinimumEntries)
            {
                warnings.Add(Text($"Account {account.Key} skipped: {entries.Count} invoices, fewer than {options.MinimumEntries}."));
                continue;
            }

            var logs = entries.Select(e => Math.Log((double)e.Amount)).ToList();
            var median = Median(logs);
            var mad = Median(logs.Select(x => Math.Abs(x - median)));
            if (mad == 0)
            {
                warnings.Add(Text($"Account {account.Key} skipped: the median absolute deviation is zero (most amounts are identical)."));
                continue;
            }

            var medianAmount = (decimal)Math.Exp(median);
            for (var i = 0; i < entries.Count; i++)
            {
                var m = Consistency * (logs[i] - median) / mad;
                if (Math.Abs(m) > options.Threshold)
                {
                    var e = entries[i];
                    findings.Add(new Finding(Id, [e.EntryId], null, Math.Abs(m),
                        Text($"Amount {Money(e.Amount)} on account {account.Key} is {(double)(e.Amount / medianAmount):0.0}x the account median of {Money(medianAmount)} (modified z-score {m:0.00}, threshold {options.Threshold}).")));
                }
            }
        }

        return Result(Id, population, findings, warnings);
    }

    /// <summary>The account of the largest debit line: the expense side of a purchase invoice.</summary>
    private static string DebitAccount(JournalEntry e) => e.Lines.MaxBy(l => l.Debit)!.Account;

    private static double Median(IEnumerable<double> values)
    {
        var sorted = values.Order().ToArray();
        var mid = sorted.Length / 2;
        return sorted.Length % 2 == 1 ? sorted[mid] : (sorted[mid - 1] + sorted[mid]) / 2;
    }
}
