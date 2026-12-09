using AuditAnalytics.Core.Detection;
using AuditAnalytics.Core.Ledger;
using static AuditAnalytics.Core.Tests.Detection.TestEntries;

namespace AuditAnalytics.Core.Tests.Detection;

public sealed class DuplicateInvoiceDetectorTests
{
    private readonly DuplicateInvoiceDetector _detector = new(DuplicateInvoiceOptions.Default);

    [Theory]
    [InlineData("INV-1234", "INV-1234")]
    [InlineData("INV-1234", "inv 1234")]
    [InlineData("2025/0123", "2025.0123")]
    [InlineData("1234", "01234")]
    public void Same_vendor_and_same_normalised_reference_is_flagged(string first, string second)
    {
        var result = _detector.Run(
        [
            Entry(500m, vendor: "V1", invoice: first, id: "A"),
            Entry(730m, vendor: "V1", invoice: second, id: "B", documentDate: "2025-01-02"),
        ]);

        var finding = result.Findings.Should().ContainSingle().Subject;
        finding.EntryIds.Should().Equal("A", "B");
        finding.Score.Should().Be(1.0);
    }

    [Fact]
    public void Same_reference_at_another_vendor_is_not_a_duplicate()
    {
        var result = _detector.Run([Entry(500m, vendor: "V1", invoice: "X1"), Entry(500m, vendor: "V2", invoice: "X1")]);

        result.Findings.Should().BeEmpty();
    }

    [Theory]
    [InlineData("1004.99", "2025-03-31", true)]   // 0.499% apart, 30 days: both bounds inclusive
    [InlineData("1005.03", "2025-03-01", false)]  // 0.503% apart
    [InlineData("1000.00", "2025-04-01", false)]  // 31 days apart
    public void Different_reference_but_near_amount_and_date_is_flagged(string amount, string date, bool flagged)
    {
        var result = _detector.Run(
        [
            Entry(1_000m, vendor: "V1", invoice: "A-1", documentDate: "2025-03-01", id: "A"),
            Entry(decimal.Parse(amount, System.Globalization.CultureInfo.InvariantCulture), vendor: "V1", invoice: "B-2", documentDate: date, id: "B"),
        ]);

        result.Findings.Should().HaveCount(flagged ? 1 : 0);
        if (flagged)
        {
            result.Findings[0].Score.Should().Be(0.75);
        }
    }

    [Fact]
    public void Three_invoices_with_one_reference_form_one_finding()
    {
        var result = _detector.Run(
        [
            Entry(10m, vendor: "V1", invoice: "R-9", id: "A"),
            Entry(20m, vendor: "V1", invoice: "R9", id: "B"),
            Entry(30m, vendor: "V1", invoice: "r 9", id: "C"),
        ]);

        result.Findings.Should().ContainSingle().Which.EntryIds.Should().Equal("A", "B", "C");
    }

    [Fact]
    public void Only_purchase_invoices_are_in_scope()
    {
        var result = _detector.Run(
        [
            Entry(500m, DocumentSeries.PP, vendor: "V1", invoice: "X1"),
            Entry(500m, DocumentSeries.PP, vendor: "V1", invoice: "X1"),
        ]);

        result.Findings.Should().BeEmpty();
        result.PopulationCount.Should().Be(0);
    }

    [Theory]
    [InlineData("INV-00123", "INV00123")]
    [InlineData("00123", "123")]
    [InlineData(" f-001/2 ", "F0012")]
    public void Normalisation_keeps_letters_and_digits_uppercased_without_leading_zeros(string input, string expected)
    {
        DuplicateInvoiceDetector.Normalise(input).Should().Be(expected);
    }
}

public sealed class SplitPurchaseDetectorTests
{
    private readonly SplitPurchaseDetector _detector = new(SplitPurchaseOptions.Default);

    [Fact]
    public void Two_invoices_below_the_limit_that_together_exceed_it_are_flagged()
    {
        var result = _detector.Run(
        [
            Entry(3_000m, vendor: "V1", documentDate: "2025-03-03", id: "A"),
            Entry(3_000m, vendor: "V1", documentDate: "2025-03-10", id: "B"), // 7 days later: inside the window
        ]);

        var finding = result.Findings.Should().ContainSingle().Subject;
        finding.EntryIds.Should().Equal("A", "B");
        finding.Reason.Should().Be("2 invoices from V1 between 2025-03-03 and 2025-03-10 total 6,000.00, above the 5,000.00 limit; each is below it.");
    }

    [Fact]
    public void Invoices_more_than_seven_days_apart_are_not_combined()
    {
        var result = _detector.Run(
        [
            Entry(3_000m, vendor: "V1", documentDate: "2025-03-03"),
            Entry(3_000m, vendor: "V1", documentDate: "2025-03-11"),
        ]);

        result.Findings.Should().BeEmpty();
    }

    [Fact]
    public void Small_invoices_below_30_percent_of_the_limit_do_not_count()
    {
        var result = _detector.Run(
        [
            Entry(1_400m, vendor: "V1", documentDate: "2025-03-03"),
            Entry(4_000m, vendor: "V1", documentDate: "2025-03-04"),
        ]);

        result.Findings.Should().BeEmpty();
    }

    [Fact]
    public void Different_vendors_are_not_combined()
    {
        var result = _detector.Run(
        [
            Entry(3_000m, vendor: "V1", documentDate: "2025-03-03"),
            Entry(3_000m, vendor: "V2", documentDate: "2025-03-03"),
        ]);

        result.Findings.Should().BeEmpty();
    }

    [Fact]
    public void A_group_against_the_higher_limit_is_reported_once()
    {
        var result = _detector.Run(
        [
            Entry(12_000m, vendor: "V1", documentDate: "2025-03-03", id: "A"),
            Entry(18_000m, vendor: "V1", documentDate: "2025-03-04", id: "B"),
        ]);

        var finding = result.Findings.Should().ContainSingle().Subject;
        finding.Reason.Should().Contain("25,000.00 limit");
    }

    [Fact]
    public void Three_parts_in_one_window_form_one_finding()
    {
        var result = _detector.Run(
        [
            Entry(2_000m, vendor: "V1", documentDate: "2025-03-03", id: "A"),
            Entry(2_000m, vendor: "V1", documentDate: "2025-03-05", id: "B"),
            Entry(2_000m, vendor: "V1", documentDate: "2025-03-07", id: "C"),
        ]);

        result.Findings.Should().ContainSingle().Which.EntryIds.Should().Equal("A", "B", "C");
    }
}
