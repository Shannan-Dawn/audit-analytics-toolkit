using AuditAnalytics.Core.Ledger;

namespace AuditAnalytics.Csv.Tests;

public sealed class LedgerCsvTests
{
    private const string Header =
        "entry_id,series,document_number,line_number,posting_date,document_date,account,debit,credit," +
        "vendor_id,invoice_number,description,created_by,approved_by,source";

    private static readonly JournalEntry _purchase = new()
    {
        EntryId = "JE-000001",
        Series = DocumentSeries.PI,
        DocumentNumber = 1,
        PostingDate = new DateOnly(2025, 3, 3),
        DocumentDate = new DateOnly(2025, 3, 1),
        VendorId = "V001",
        InvoiceNumber = "INV-1",
        Description = "Repairs, building \"north\"", // comma and quotes must survive
        CreatedBy = "U01",
        ApprovedBy = "U06",
        Source = PostingSource.Manual,
        Lines = [new JournalLine(1, "611000", 6_250.10m, 0m), new JournalLine(2, "440000", 0m, 6_250.10m)],
    };

    private static readonly JournalEntry _depreciation = new()
    {
        EntryId = "JE-000002",
        Series = DocumentSeries.DP,
        DocumentNumber = 1,
        PostingDate = new DateOnly(2025, 3, 31),
        DocumentDate = new DateOnly(2025, 3, 31),
        Description = "Monthly depreciation",
        CreatedBy = "BATCH",
        Source = PostingSource.Automated,
        Lines = [new JournalLine(1, "630000", 9_789.00m, 0m), new JournalLine(2, "240900", 0m, 9_789.00m)],
    };

    private static async Task<List<JournalEntry>> ReadAllAsync(string csv)
    {
        using var reader = new StringReader(csv);
        var result = new List<JournalEntry>();
        await foreach (var entry in LedgerCsvReader.ReadAsync(reader, TestContext.Current.CancellationToken))
        {
            result.Add(entry);
        }

        return result;
    }

    private static Task<List<JournalEntry>> ReadLinesAsync(params string[] dataLines) =>
        ReadAllAsync(Header + "\n" + string.Join('\n', dataLines) + "\n");

    [Fact]
    public async Task Written_ledger_reads_back_identically()
    {
        await using var writer = new StringWriter();
        await LedgerCsvWriter.WriteAsync([_purchase, _depreciation], writer, TestContext.Current.CancellationToken);

        var entries = await ReadAllAsync(writer.ToString());

        entries.Should().BeEquivalentTo([_purchase, _depreciation], o => o.WithStrictOrdering());
    }

    [Fact]
    public async Task Writer_uses_invariant_format_with_two_decimals_and_iso_dates()
    {
        await using var writer = new StringWriter();
        await LedgerCsvWriter.WriteAsync([_purchase], writer, TestContext.Current.CancellationToken);

        var lines = writer.ToString().Split('\n');

        lines[0].Should().Be(Header);
        lines[1].Should().Be(
            "JE-000001,PI,1,1,2025-03-03,2025-03-01,611000,6250.10,0.00,V001,INV-1,\"Repairs, building \"\"north\"\"\",U01,U06,manual");
    }

    [Theory]
    [InlineData("1250,00")]  // Belgian decimal comma
    [InlineData("1.250,00")] // Belgian thousands separator
    [InlineData("1,250.00")] // US thousands separator
    [InlineData("12.5e2")]
    [InlineData("-5.00")]
    public async Task Ambiguous_or_localised_amounts_are_rejected_not_guessed(string amount)
    {
        var act = () => ReadLinesAsync(
            $"JE-1,JV,1,1,2025-01-02,2025-01-02,611000,\"{amount}\",0.00,,,x,U04,,manual",
            $"JE-1,JV,1,2,2025-01-02,2025-01-02,492000,0.00,\"{amount}\",,,x,U04,,manual");

        (await act.Should().ThrowAsync<LedgerFormatException>())
            .Which.Row.Should().Be(2);
    }

    [Fact]
    public async Task Non_iso_date_is_rejected()
    {
        var act = () => ReadLinesAsync(
            "JE-1,JV,1,1,03/04/2025,2025-01-02,611000,1.00,0.00,,,x,U04,,manual",
            "JE-1,JV,1,2,2025-01-02,2025-01-02,492000,0.00,1.00,,,x,U04,,manual");

        (await act.Should().ThrowAsync<LedgerFormatException>())
            .WithMessage("*posting_date*yyyy-MM-dd*");
    }

    [Fact]
    public async Task Unbalanced_entry_is_rejected_with_the_row_of_its_first_line()
    {
        var act = () => ReadLinesAsync(
            "JE-1,JV,1,1,2025-01-02,2025-01-02,611000,100.00,0.00,,,x,U04,,manual",
            "JE-1,JV,1,2,2025-01-02,2025-01-02,492000,0.00,99.99,,,x,U04,,manual");

        (await act.Should().ThrowAsync<LedgerFormatException>())
            .Where(e => e.Row == 2 && e.Message.Contains("does not balance", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Lines_of_one_entry_must_be_contiguous()
    {
        var act = () => ReadLinesAsync(
            "JE-1,JV,1,1,2025-01-02,2025-01-02,611000,1.00,0.00,,,x,U04,,manual",
            "JE-1,JV,1,2,2025-01-02,2025-01-02,492000,0.00,1.00,,,x,U04,,manual",
            "JE-2,JV,2,1,2025-01-02,2025-01-02,611000,1.00,0.00,,,x,U04,,manual",
            "JE-2,JV,2,2,2025-01-02,2025-01-02,492000,0.00,1.00,,,x,U04,,manual",
            "JE-1,JV,1,3,2025-01-02,2025-01-02,492000,0.00,1.00,,,x,U04,,manual");

        (await act.Should().ThrowAsync<LedgerFormatException>())
            .Where(e => e.Row == 6 && e.Message.Contains("contiguous", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Header_fields_must_be_identical_across_an_entrys_lines()
    {
        var act = () => ReadLinesAsync(
            "JE-1,JV,1,1,2025-01-02,2025-01-02,611000,1.00,0.00,,,x,U04,,manual",
            "JE-1,JV,1,2,2025-01-03,2025-01-02,492000,0.00,1.00,,,x,U04,,manual");

        (await act.Should().ThrowAsync<LedgerFormatException>())
            .Where(e => e.Row == 3 && e.Message.Contains("posting_date", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Semicolon_delimited_file_gets_a_helpful_error()
    {
        var act = () => ReadAllAsync(Header.Replace(',', ';') + "\n");

        (await act.Should().ThrowAsync<LedgerFormatException>())
            .WithMessage("*semicolon*");
    }

    [Fact]
    public async Task Missing_column_is_rejected_and_named()
    {
        var act = () => ReadAllAsync(Header.Replace(",approved_by", "", StringComparison.Ordinal) + "\n");

        (await act.Should().ThrowAsync<LedgerFormatException>())
            .WithMessage("*approved_by*");
    }

    [Fact]
    public async Task Unknown_series_is_rejected()
    {
        var act = () => ReadLinesAsync(
            "JE-1,XX,1,1,2025-01-02,2025-01-02,611000,1.00,0.00,,,x,U04,,manual",
            "JE-1,XX,1,2,2025-01-02,2025-01-02,492000,0.00,1.00,,,x,U04,,manual");

        (await act.Should().ThrowAsync<LedgerFormatException>())
            .WithMessage("*series*");
    }
}
