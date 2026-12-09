using AuditAnalytics.Core.Ledger;
using static AuditAnalytics.Core.Detection.DetectionHelpers;

namespace AuditAnalytics.Core.Detection;

/// <summary>Detector 7 (ADR-0016): gaps and reused numbers in each document series.</summary>
public sealed class DocumentSequenceDetector : IDetector
{
    public const string Id = "DOCUMENT_SEQUENCE";

    /// <summary>A series with more missing numbers than this share probably uses several number ranges.</summary>
    private const double ManyGapsShare = 0.01;

    public DetectorDescriptor Descriptor { get; } = new()
    {
        Id = Id,
        Name = "Gaps and reused numbers in document sequences",
        Objective = "Check that each document series is complete and that no number is used twice.",
        Population = "All entries, per document series.",
        Assertions = [AuditAssertion.Completeness, AuditAssertion.Occurrence],
        FindingIndicates = "A gap: a document number between the first and last number of the series was never posted. A reuse: two entries carry the same document number.",
        FindingDoesNotProve = "That a document was deleted or hidden. Voided documents, cancelled drafts and system restarts also leave gaps.",
        FollowUp = "For gaps, ask for the list of voided or cancelled documents and inspect them; for reuse, inspect both documents and the system's numbering settings.",
        WhenNotToUse = "When numbering restarts during the period, when one series uses several number ranges, or when the export covers only part of the period (gaps at the start or end cannot be detected).",
        Parameters = new Dictionary<string, string> { ["range"] = "from the lowest to the highest number seen in each series" },
    };

    public bool IsInScope(JournalEntry entry) => true;

    public DetectorResult Run(IReadOnlyList<JournalEntry> ledger)
    {
        var findings = new List<Finding>();
        var warnings = new List<string>();

        foreach (var series in ledger.GroupBy(e => e.Series).OrderBy(g => g.Key))
        {
            var byNumber = series
                .GroupBy(e => e.DocumentNumber)
                .OrderBy(g => g.Key)
                .ToList();

            foreach (var reused in byNumber.Where(g => g.Count() > 1))
            {
                var ids = reused.Select(e => e.EntryId).Order(StringComparer.Ordinal).ToList();
                findings.Add(new Finding(Id, ids, new DocumentReference(series.Key, reused.Key), 1.0,
                    Text($"Document number {series.Key} {reused.Key} is used by {ids.Count} entries.")));
            }

            var missing = 0;
            for (var i = 1; i < byNumber.Count; i++)
            {
                var previous = byNumber[i - 1].Key;
                var next = byNumber[i].Key;
                for (var n = previous + 1; n < next; n++, missing++)
                {
                    findings.Add(new Finding(Id, [], new DocumentReference(series.Key, n), 1.0,
                        Text($"Document number {series.Key} {n} is missing between {series.Key} {previous} and {series.Key} {next}.")));
                }
            }

            var range = byNumber[^1].Key - byNumber[0].Key + 1;
            if (missing > ManyGapsShare * range)
            {
                warnings.Add(Text($"Series {series.Key} misses {missing} of {range} numbers; it may use several number ranges, and each gap should not be followed up individually."));
            }
        }

        return Result(Id, ledger.ToList(), findings, warnings);
    }
}
