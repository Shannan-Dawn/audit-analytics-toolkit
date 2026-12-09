using System.Globalization;
using AuditAnalytics.Core.Ledger;
using AuditAnalytics.Generator.GroundTruth;
using AuditAnalytics.Generator.Randomness;

namespace AuditAnalytics.Generator;

/// <summary>
/// Last step: order entries by posting date, assign entry ids and document numbers,
/// inject sequence anomalies, and convert drafts into ledger entries plus ground truth.
/// </summary>
internal sealed partial class LedgerBuilder
{
    private static readonly DocumentSeries[] _seriesWithSequenceAnomalies = [DocumentSeries.PI, DocumentSeries.SI, DocumentSeries.JV];

    private GeneratedLedger Finalise(Xoshiro256StarStar rng)
    {
        // Ties on the same posting date are broken randomly, so the position of an entry within
        // a day says nothing about whether it was injected.
        var ordered = _drafts
            .Select(d => (Draft: d, TieBreak: rng.NextUInt64()))
            .OrderBy(x => x.Draft.PostingDate)
            .ThenBy(x => x.TieBreak)
            .Select(x => x.Draft)
            .ToList();

        var (gaps, reusedPositions) = PlanSequenceAnomalies(ordered, Rng(Stage.SequenceAnomalies));

        var numbers = new Dictionary<EntryDraft, int>(ReferenceEqualityComparer.Instance);
        var gapRecords = new List<GroundTruthRecord>();

        foreach (var series in Enum.GetValues<DocumentSeries>())
        {
            var inSeries = ordered.Where(d => d.Series == series).ToList();
            var next = 1;
            for (var i = 0; i < inSeries.Count; i++)
            {
                if (gaps.Contains((series, i)))
                {
                    var group = NextGroupId();
                    gapRecords.Add(new GroundTruthRecord(null, series, next, AnomalyTypes.SequenceGap, LabelKind.Anomaly, null, group,
                        "document number skipped"));
                    next++;
                }

                if (reusedPositions.Contains((series, i)))
                {
                    var previous = inSeries[i - 1];
                    numbers[inSeries[i]] = numbers[previous];
                    var group = NextGroupId();
                    inSeries[i].Label(AnomalyTypes.SequenceDuplicate, LabelKind.Anomaly, "document number reused", groupId: group);
                    previous.Label(AnomalyTypes.SequenceDuplicate, LabelKind.Counterpart, "first use of a reused document number", groupId: group);
                    continue;
                }

                numbers[inSeries[i]] = next++;
            }
        }

        var entries = new List<JournalEntry>(ordered.Count);
        var groundTruth = new List<GroundTruthRecord>();

        for (var i = 0; i < ordered.Count; i++)
        {
            var draft = ordered[i];
            var entryId = string.Create(CultureInfo.InvariantCulture, $"JE-{i + 1:000000}");
            entries.Add(ToEntry(draft, entryId, numbers[draft]));
            groundTruth.AddRange(draft.Labels.Select(l =>
                new GroundTruthRecord(entryId, draft.Series, numbers[draft], l.AnomalyType, l.Kind, l.Variant, l.GroupId, l.Note)));
        }

        groundTruth.AddRange(gapRecords);
        return new GeneratedLedger(_config, _seed, entries, groundTruth);
    }

    /// <summary>Random positions in the PI, SI and JV series; never the first entry, never twice the same.</summary>
    private (HashSet<(DocumentSeries, int)> Gaps, HashSet<(DocumentSeries, int)> Reused) PlanSequenceAnomalies(
        List<EntryDraft> ordered, Xoshiro256StarStar rng)
    {
        var counts = ordered.GroupBy(d => d.Series).ToDictionary(g => g.Key, g => g.Count());
        var capacity = _seriesWithSequenceAnomalies.Sum(s => counts.TryGetValue(s, out var n) && n >= 3 ? n - 1 : 0);
        if (_config.Anomalies.SequenceGap + _config.Anomalies.SequenceDuplicate > capacity)
        {
            throw new InvalidOperationException("Not enough documents in the PI, SI and JV series for the requested sequence anomalies.");
        }

        var taken = new HashSet<(DocumentSeries, int)>();

        HashSet<(DocumentSeries, int)> Pick(int howMany)
        {
            var picked = new HashSet<(DocumentSeries, int)>();
            while (picked.Count < howMany)
            {
                var series = rng.Pick(_seriesWithSequenceAnomalies);
                if (!counts.TryGetValue(series, out var n) || n < 3)
                {
                    continue;
                }

                var position = (series, rng.NextInt(1, n));
                if (taken.Add(position))
                {
                    picked.Add(position);
                }
            }

            return picked;
        }

        return (Pick(_config.Anomalies.SequenceGap), Pick(_config.Anomalies.SequenceDuplicate));
    }

    private static JournalEntry ToEntry(EntryDraft draft, string entryId, int documentNumber) => new()
    {
        EntryId = entryId,
        Series = draft.Series,
        DocumentNumber = documentNumber,
        PostingDate = draft.PostingDate,
        DocumentDate = draft.DocumentDate,
        VendorId = draft.Vendor?.Id,
        InvoiceNumber = draft.InvoiceNumber,
        Description = draft.Description,
        CreatedBy = draft.CreatedBy,
        ApprovedBy = draft.ApprovedBy,
        Source = draft.Source,
        Lines =
        [
            new JournalLine(1, draft.DebitAccount, draft.Amount, 0m),
            new JournalLine(2, draft.CreditAccount, 0m, draft.Amount),
        ],
    };
}
