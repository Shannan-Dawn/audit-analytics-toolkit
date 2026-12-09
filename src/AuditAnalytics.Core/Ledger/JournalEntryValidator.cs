using System.Globalization;

namespace AuditAnalytics.Core.Ledger;

/// <summary>
/// Data-integrity rules every entry must satisfy before any audit test runs
/// (docs/DECISIONS.md ADR-0011). Returns all problems, not just the first,
/// so a user can fix a file in one pass.
/// </summary>
public static class JournalEntryValidator
{
    public static IReadOnlyList<string> Validate(JournalEntry entry)
    {
        var errors = new List<string>();

        RequireText(entry.EntryId, "entry_id", errors);
        RequireText(entry.Description, "description", errors);
        RequireText(entry.CreatedBy, "created_by", errors);

        if (entry.Lines.Count < 2)
        {
            errors.Add("an entry needs at least two lines");
            return errors;
        }

        if (!entry.Lines.Select(l => l.LineNumber).Order().SequenceEqual(Enumerable.Range(1, entry.Lines.Count)))
        {
            errors.Add("line numbers must run from 1 to the number of lines without gaps or repeats");
        }

        foreach (var line in entry.Lines)
        {
            ValidateLine(line, errors);
        }

        var totalDebit = entry.Lines.Sum(l => l.Debit);
        var totalCredit = entry.Lines.Sum(l => l.Credit);
        if (totalDebit != totalCredit)
        {
            errors.Add(string.Create(
                CultureInfo.InvariantCulture,
                $"entry does not balance: debit {totalDebit:0.00} vs credit {totalCredit:0.00}"));
        }

        return errors;
    }

    private static void ValidateLine(JournalLine line, List<string> errors)
    {
        var where = string.Create(CultureInfo.InvariantCulture, $"line {line.LineNumber}");

        if (string.IsNullOrWhiteSpace(line.Account))
        {
            errors.Add($"{where}: account is required");
        }

        if (line.Debit < 0 || line.Credit < 0)
        {
            errors.Add($"{where}: amounts cannot be negative");
        }
        else if ((line.Debit > 0) == (line.Credit > 0))
        {
            errors.Add($"{where}: exactly one of debit or credit must be positive");
        }

        if (decimal.Round(line.Debit, 2) != line.Debit || decimal.Round(line.Credit, 2) != line.Credit)
        {
            errors.Add($"{where}: amounts can have at most two decimals");
        }
    }

    private static void RequireText(string value, string field, List<string> errors)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            errors.Add($"{field} is required");
        }
    }
}
