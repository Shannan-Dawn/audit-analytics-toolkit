using System.Globalization;
using AuditAnalytics.Core.Calendar;
using AuditAnalytics.Core.Ledger;
using static AuditAnalytics.Core.Detection.DetectionHelpers;

namespace AuditAnalytics.Core.Detection;

/// <summary>Detector 6 (ADR-0016): manual entries posted on a weekend or Belgian public holiday.</summary>
public sealed class OffHoursPostingDetector : IDetector
{
    public const string Id = "OFF_HOURS_POSTING";

    public DetectorDescriptor Descriptor { get; } = new()
    {
        Id = Id,
        Name = "Manual postings on weekends and public holidays",
        Objective = "Identify manual entries booked outside normal working days, a common criterion for journal-entry testing.",
        Population = "Manual entries (any series). Automated postings are excluded because batch jobs legitimately run at any time.",
        Assertions = [AuditAssertion.Occurrence],
        FindingIndicates = "Someone booked an entry by hand on a day the finance team normally does not work.",
        FindingDoesNotProve = "That the entry is wrong. Closing periods, deadlines and remote work produce legitimate off-hours postings.",
        FollowUp = "Ask the preparer why the entry was posted then; inspect supporting documents and approval.",
        WhenNotToUse = "When the source field (manual or automated) is unreliable, when the entity works weekends or shifts, or when posting dates are system dates in another time zone. Only Belgian national holidays are known to the test.",
        Parameters = new Dictionary<string, string> { ["calendar"] = "Monday-Friday, excluding Belgian national public holidays" },
    };

    public bool IsInScope(JournalEntry entry) => entry.Source == PostingSource.Manual;

    public DetectorResult Run(IReadOnlyList<JournalEntry> ledger)
    {
        var population = ledger.Where(IsInScope).ToList();
        var findings = population
            .Where(e => !BelgianWorkingDays.IsWorkingDay(e.PostingDate))
            .Select(e => new Finding(Id, [e.EntryId], null, 1.0, Reason(e.PostingDate)));

        return Result(Id, population, findings);
    }

    private static string Reason(DateOnly date)
    {
        var day = date.ToString("dddd yyyy-MM-dd", CultureInfo.InvariantCulture);
        return BelgianPublicHolidays.IsHoliday(date)
            ? $"Manual entry posted on {day}, a Belgian public holiday."
            : $"Manual entry posted on {day}.";
    }
}
