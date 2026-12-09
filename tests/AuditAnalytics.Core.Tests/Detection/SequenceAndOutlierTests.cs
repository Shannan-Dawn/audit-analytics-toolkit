using AuditAnalytics.Core.Detection;
using AuditAnalytics.Core.Ledger;
using static AuditAnalytics.Core.Tests.Detection.TestEntries;

namespace AuditAnalytics.Core.Tests.Detection;

public sealed class DocumentSequenceDetectorTests
{
    private readonly DocumentSequenceDetector _detector = new();

    [Fact]
    public void Missing_number_between_min_and_max_is_a_gap()
    {
        var result = _detector.Run(
        [
            Entry(1m, DocumentSeries.SI, number: 1),
            Entry(1m, DocumentSeries.SI, number: 2),
            Entry(1m, DocumentSeries.SI, number: 4),
        ]);

        var finding = result.Findings.Should().ContainSingle().Subject;
        finding.EntryIds.Should().BeEmpty();
        finding.Document.Should().Be(new DocumentReference(DocumentSeries.SI, 3));
        finding.Reason.Should().Be("Document number SI 3 is missing between SI 2 and SI 4.");
    }

    [Fact]
    public void Number_used_twice_is_a_reuse_listing_both_entries()
    {
        var result = _detector.Run(
        [
            Entry(1m, DocumentSeries.JV, number: 1, id: "A"),
            Entry(1m, DocumentSeries.JV, number: 2, id: "B"),
            Entry(1m, DocumentSeries.JV, number: 2, id: "C"),
            Entry(1m, DocumentSeries.JV, number: 3, id: "D"),
        ]);

        var finding = result.Findings.Should().ContainSingle().Subject;
        finding.EntryIds.Should().Equal("B", "C");
        finding.Document.Should().Be(new DocumentReference(DocumentSeries.JV, 2));
    }

    [Fact]
    public void Series_are_checked_independently_and_complete_series_give_nothing()
    {
        var result = _detector.Run(
        [
            Entry(1m, DocumentSeries.PI, number: 1),
            Entry(1m, DocumentSeries.PI, number: 2),
            Entry(1m, DocumentSeries.SI, number: 1),
            Entry(1m, DocumentSeries.SI, number: 2),
        ]);

        result.Findings.Should().BeEmpty();
        result.PopulationCount.Should().Be(4);
    }
}

public sealed class AccountOutlierDetectorTests
{
    private readonly AccountOutlierDetector _detector = new(AccountOutlierOptions.Default);

    /// <summary>
    /// 30 amounts: ten each of 100, 200 and 400, plus the test amount.
    /// On the log scale the median is ln 200 and the MAD is ln 2 (worked out in the test names),
    /// so the modified z-score of an amount x is 0.6745 * ln(x / 200) / ln 2.
    /// </summary>
    private static List<JournalEntry> Account(decimal extra) =>
    [
        .. Enumerable.Repeat(100m, 10).Select(a => Entry(a)),
        .. Enumerable.Repeat(200m, 10).Select(a => Entry(a)),
        .. Enumerable.Repeat(400m, 10).Select(a => Entry(a)),
        Entry(extra, id: "X"),
    ];

    [Theory]
    [InlineData("8000.00", true)]   // M = 0.6745 * log2(40)  = 3.59 > 3.5
    [InlineData("7000.00", false)]  // M = 0.6745 * log2(35)  = 3.46
    [InlineData("4.00", true)]      // M = 0.6745 * log2(1/50) = -3.81: unusually small also counts
    public void Flags_amounts_whose_modified_z_score_on_log_scale_exceeds_3_5(string amount, bool flagged)
    {
        var result = _detector.Run(Account(decimal.Parse(amount, System.Globalization.CultureInfo.InvariantCulture)));

        result.Findings.Any(f => f.EntryIds[0] == "X").Should().Be(flagged);
    }

    [Fact]
    public void Score_is_the_absolute_modified_z_score()
    {
        var result = _detector.Run(Account(100_000m));

        // 0.6745 * ln(500) / ln(2) = 6.047
        result.Findings.Single().Score.Should().BeApproximately(6.047, 0.001);
        result.Findings.Single().Reason.Should().StartWith("Amount 100,000.00 on account 611000 is 500.0x the account median of 200.00 (modified z-score 6.05");
    }

    [Fact]
    public void Accounts_with_fewer_than_30_entries_are_skipped_with_a_warning()
    {
        var entries = Enumerable.Range(0, 29).Select(_ => Entry(100m, account: "612000")).Append(Entry(1_000_000m, account: "612000")).Take(29).ToList();

        var result = _detector.Run(entries);

        result.Findings.Should().BeEmpty();
        result.Warnings.Should().ContainSingle().Which.Should().Contain("612000");
    }

    [Fact]
    public void Account_where_most_amounts_are_identical_is_skipped_with_a_warning()
    {
        var entries = Enumerable.Range(0, 40).Select(_ => Entry(250m)).Append(Entry(9_999m)).ToList();

        var result = _detector.Run(entries);

        result.Findings.Should().BeEmpty();
        result.Warnings.Should().ContainSingle().Which.Should().Contain("median absolute deviation is zero");
    }
}
