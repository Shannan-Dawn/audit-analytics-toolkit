using System.Globalization;
using AuditAnalytics.Core.Ledger;

namespace AuditAnalytics.Core.Detection;

/// <summary>
/// An audit analytics test (ADR-0015). Implementations are pure functions of the ledger:
/// no randomness, no I/O, no access to ground truth. Same ledger in, same findings out.
/// </summary>
public interface IDetector
{
    DetectorDescriptor Descriptor { get; }

    /// <summary>Whether an entry belongs to this test's population (used by Run and by the evaluation).</summary>
    bool IsInScope(JournalEntry entry);

    DetectorResult Run(IReadOnlyList<JournalEntry> ledger);
}

/// <summary>Financial-statement assertions a test can give evidence about (classes of transactions).</summary>
public enum AuditAssertion
{
    Occurrence,
    Completeness,
    Accuracy,
    CutOff,
    Classification,
}

/// <summary>The audit framing of a test, printed in the working paper.</summary>
public sealed record DetectorDescriptor
{
    public required string Id { get; init; }
    public required string Name { get; init; }
    public required string Objective { get; init; }
    public required string Population { get; init; }
    public required IReadOnlyList<AuditAssertion> Assertions { get; init; }
    public required string FindingIndicates { get; init; }
    public required string FindingDoesNotProve { get; init; }
    public required string FollowUp { get; init; }
    public required string WhenNotToUse { get; init; }

    /// <summary>Parameter values used, as display strings (name to value).</summary>
    public required IReadOnlyDictionary<string, string> Parameters { get; init; }
}

/// <summary>A document identified by its business number, used for findings about missing documents.</summary>
public sealed record DocumentReference(DocumentSeries Series, int DocumentNumber)
{
    public override string ToString() => string.Create(CultureInfo.InvariantCulture, $"{Series} {DocumentNumber}");
}

/// <summary>
/// One item selected for follow-up. A lead, not a conclusion (ADR-0015).
/// <see cref="EntryIds"/> is empty when the finding is about a document that does not exist (a sequence gap).
/// </summary>
public sealed record Finding(
    string DetectorId,
    IReadOnlyList<string> EntryIds,
    DocumentReference? Document,
    double Score,
    string Reason);

/// <summary>The outcome of one test on one ledger.</summary>
public record DetectorResult
{
    public required string DetectorId { get; init; }

    /// <summary>Entries in the test's population scope.</summary>
    public required int PopulationCount { get; init; }

    /// <summary>Total amount of the entries in scope.</summary>
    public required decimal PopulationAmount { get; init; }

    /// <summary>Findings, ordered by descending score, then by first entry id or document.</summary>
    public required IReadOnlyList<Finding> Findings { get; init; }

    /// <summary>Reasons why the result may be unreliable for this ledger.</summary>
    public IReadOnlyList<string> Warnings { get; init; } = [];
}

/// <summary>Approval limits of the client's authorisation matrix. Defaults are illustrative (ADR-0016).</summary>
public sealed record ApprovalLimits(IReadOnlyList<decimal> Limits)
{
    public static ApprovalLimits Default { get; } = new([5_000m, 25_000m]);
}

/// <summary>Shared helpers for population scoping, ordering and number formatting.</summary>
public static class DetectionHelpers
{
    public static bool IsManualPurchaseOrJournal(JournalEntry e) =>
        e.Source == PostingSource.Manual && e.Series is DocumentSeries.PI or DocumentSeries.JV;

    public static DetectorResult Result(string detectorId, IReadOnlyCollection<JournalEntry> population, IEnumerable<Finding> findings, IReadOnlyList<string>? warnings = null) => new()
    {
        DetectorId = detectorId,
        PopulationCount = population.Count,
        PopulationAmount = population.Sum(e => e.Amount),
        Findings = Order(findings),
        Warnings = warnings ?? [],
    };

    /// <summary>Deterministic order: highest score first, then by first entry id, then by document.</summary>
    public static IReadOnlyList<Finding> Order(IEnumerable<Finding> findings) => findings
        .OrderByDescending(f => f.Score)
        .ThenBy(f => f.EntryIds.Count > 0 ? f.EntryIds[0] : string.Empty, StringComparer.Ordinal)
        .ThenBy(f => f.Document?.Series)
        .ThenBy(f => f.Document?.DocumentNumber)
        .ToList();

    /// <summary>Amount as "4,987.20": invariant culture, always two decimals.</summary>
    public static string Money(decimal amount) => amount.ToString("N2", CultureInfo.InvariantCulture);

    public static string Percent(double share) => share.ToString("0.0%", CultureInfo.InvariantCulture);

    public static string Text(FormattableString text) => FormattableString.Invariant(text);
}
