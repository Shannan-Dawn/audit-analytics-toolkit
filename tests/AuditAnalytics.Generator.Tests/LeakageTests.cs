using AuditAnalytics.Core.Ledger;
using AuditAnalytics.Generator.GroundTruth;

namespace AuditAnalytics.Generator.Tests;

/// <summary>
/// ADR-0013: an injected entry must not be recognisable by side features that are not
/// the anomaly itself (user, description wording, position in the numbering, posting lag).
/// Checks are aggregated over several seeds so random variation does not hide or fake a leak.
/// </summary>
public sealed class LeakageTests
{
    private const int Seeds = 10;

    private static readonly IReadOnlyList<(JournalEntry Entry, bool Injected, double Position)> _manualEntries = BuildSample();

    private static List<(JournalEntry, bool, double)> BuildSample()
    {
        var sample = new List<(JournalEntry, bool, double)>();
        for (var seed = 100UL; seed < 100 + Seeds; seed++)
        {
            var ledger = LedgerGenerator.Generate(GeneratorConfig.ForScenario("default"), seed);

            // Off-hours anomalies are excluded: their posting date *is* the anomaly.
            var injected = ledger.GroundTruth
                .Where(g => g.Kind == LabelKind.Anomaly && g.EntryId is not null && g.AnomalyType != AnomalyTypes.OffHoursPosting)
                .Select(g => g.EntryId!)
                .ToHashSet(StringComparer.Ordinal);
            var maxNumber = ledger.Entries.GroupBy(e => e.Series).ToDictionary(g => g.Key, g => g.Max(e => e.DocumentNumber));

            sample.AddRange(ledger.Entries
                .Where(e => e.Source == PostingSource.Manual)
                .Select(e => (e, injected.Contains(e.EntryId), (double)e.DocumentNumber / maxNumber[e.Series])));
        }

        return sample;
    }

    private static string Template(JournalEntry e) => e.Series == DocumentSeries.PI
        ? e.Description.Split(" - ")[0]                    // "Repair works - Arden Supplies 012 BV" -> "Repair works"
        : string.Join(' ', e.Description.Split(' ').Where(w => !char.IsDigit(w[0])));

    [Theory]
    [InlineData(DocumentSeries.PI)]
    [InlineData(DocumentSeries.JV)]
    public void Injected_entries_use_the_same_users_in_similar_proportions(DocumentSeries series)
    {
        var clean = _manualEntries.Where(x => x.Entry.Series == series && !x.Injected).ToList();
        var injected = _manualEntries.Where(x => x.Entry.Series == series && x.Injected).ToList();

        foreach (var user in clean.Select(x => x.Entry.CreatedBy).Distinct())
        {
            var cleanShare = clean.Count(x => x.Entry.CreatedBy == user) / (double)clean.Count;
            var injectedShare = injected.Count(x => x.Entry.CreatedBy == user) / (double)injected.Count;

            // PI: ~1,000 injected entries, so a 6-point band is about 4 standard deviations.
            // JV: ~150 injected entries, so the band is wider.
            injectedShare.Should().BeApproximately(cleanShare, series == DocumentSeries.PI ? 0.06 : 0.15, $"user {user}");
        }

        injected.Select(x => x.Entry.CreatedBy).Should().BeSubsetOf(clean.Select(x => x.Entry.CreatedBy));
    }

    [Theory]
    [InlineData(DocumentSeries.PI)]
    [InlineData(DocumentSeries.JV)]
    public void Injected_entries_use_only_description_templates_that_clean_entries_also_use(DocumentSeries series)
    {
        var cleanTemplates = _manualEntries.Where(x => x.Entry.Series == series && !x.Injected).Select(x => Template(x.Entry)).ToHashSet();

        _manualEntries.Where(x => x.Entry.Series == series && x.Injected)
            .Select(x => Template(x.Entry))
            .Should().OnlyContain(t => cleanTemplates.Contains(t));
    }

    [Theory]
    [InlineData(DocumentSeries.PI)]
    [InlineData(DocumentSeries.JV)]
    public void Injected_entries_are_spread_over_the_numbering_like_clean_ones(DocumentSeries series)
    {
        var injectedPositions = _manualEntries.Where(x => x.Entry.Series == series && x.Injected).Select(x => x.Position).ToList();

        // Uniform positions have mean 0.5 and standard deviation ~0.29; with >= 150 entries the mean
        // stays within 0.1 of 0.5 unless injected entries cluster (e.g. appended at the end).
        injectedPositions.Average().Should().BeApproximately(0.5, 0.1);
    }

    [Fact]
    public void Injected_purchase_invoices_have_the_same_posting_lag_as_clean_ones()
    {
        static double MeanLag(IEnumerable<JournalEntry> entries) =>
            entries.Average(e => e.PostingDate.DayNumber - e.DocumentDate.DayNumber);

        var clean = _manualEntries.Where(x => x.Entry.Series == DocumentSeries.PI && !x.Injected).Select(x => x.Entry);
        var injected = _manualEntries.Where(x => x.Entry.Series == DocumentSeries.PI && x.Injected).Select(x => x.Entry);

        MeanLag(injected).Should().BeApproximately(MeanLag(clean), 0.5);
    }
}
