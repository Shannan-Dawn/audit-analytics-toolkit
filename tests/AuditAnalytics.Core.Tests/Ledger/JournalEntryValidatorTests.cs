using AuditAnalytics.Core.Ledger;

namespace AuditAnalytics.Core.Tests.Ledger;

public sealed class JournalEntryValidatorTests
{
    private static JournalEntry Entry(params JournalLine[] lines) => new()
    {
        EntryId = "JE-000001",
        Series = DocumentSeries.PI,
        DocumentNumber = 1,
        PostingDate = new DateOnly(2025, 3, 3),
        DocumentDate = new DateOnly(2025, 3, 1),
        VendorId = "V001",
        InvoiceNumber = "INV-1",
        Description = "Office supplies",
        CreatedBy = "U01",
        ApprovedBy = null,
        Source = PostingSource.Manual,
        Lines = lines,
    };

    [Fact]
    public void Balanced_two_line_entry_is_valid()
    {
        var entry = Entry(
            new JournalLine(1, "611000", 1_250.00m, 0m),
            new JournalLine(2, "440000", 0m, 1_250.00m));

        JournalEntryValidator.Validate(entry).Should().BeEmpty();
        entry.Amount.Should().Be(1_250.00m);
    }

    [Fact]
    public void Unbalanced_entry_is_rejected_with_both_totals_in_the_message()
    {
        var entry = Entry(
            new JournalLine(1, "611000", 1_250.00m, 0m),
            new JournalLine(2, "440000", 0m, 1_249.99m));

        JournalEntryValidator.Validate(entry).Should().ContainSingle()
            .Which.Should().Contain("1250.00").And.Contain("1249.99");
    }

    [Fact]
    public void Line_with_both_debit_and_credit_is_rejected()
    {
        var entry = Entry(
            new JournalLine(1, "611000", 100m, 100m),
            new JournalLine(2, "440000", 0m, 0m));

        JournalEntryValidator.Validate(entry).Should().Contain(e => e.Contains("line 1", StringComparison.Ordinal));
    }

    [Fact]
    public void Negative_amounts_are_rejected()
    {
        var entry = Entry(
            new JournalLine(1, "611000", -100m, 0m),
            new JournalLine(2, "440000", 0m, -100m));

        JournalEntryValidator.Validate(entry).Should().NotBeEmpty();
    }

    [Fact]
    public void More_than_two_decimals_is_rejected()
    {
        var entry = Entry(
            new JournalLine(1, "611000", 10.005m, 0m),
            new JournalLine(2, "440000", 0m, 10.005m));

        JournalEntryValidator.Validate(entry).Should().Contain(e => e.Contains("decimals", StringComparison.Ordinal));
    }

    [Fact]
    public void Single_line_entry_is_rejected()
    {
        var entry = Entry(new JournalLine(1, "611000", 0m, 0m));

        JournalEntryValidator.Validate(entry).Should().Contain(e => e.Contains("at least two lines", StringComparison.Ordinal));
    }

    [Fact]
    public void Line_numbers_must_run_from_one_without_gaps()
    {
        var entry = Entry(
            new JournalLine(1, "611000", 50m, 0m),
            new JournalLine(3, "440000", 0m, 50m));

        JournalEntryValidator.Validate(entry).Should().Contain(e => e.Contains("line numbers", StringComparison.Ordinal));
    }

    [Fact]
    public void Missing_required_text_fields_are_rejected()
    {
        var entry = Entry(
            new JournalLine(1, "611000", 50m, 0m),
            new JournalLine(2, " ", 0m, 50m)) with
        { Description = "", CreatedBy = "" };

        JournalEntryValidator.Validate(entry).Should().HaveCount(3);
    }
}
