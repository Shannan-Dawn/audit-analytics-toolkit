using AuditAnalytics.Core.Detection;
using AuditAnalytics.Core.Ledger;
using ClosedXML.Excel;

namespace AuditAnalytics.Reporting.Tests;

public sealed class WorkingPaperTests
{
    private static readonly WorkingPaperContext _context = new("A. Auditor", new DateOnly(2026, 12, 9));

    private static XLWorkbook Excel(LedgerAnalysis analysis)
    {
        var stream = new MemoryStream();
        ExcelWorkingPaper.Write(analysis, _context, stream);
        stream.Position = 0;
        return new XLWorkbook(stream);
    }

    [Fact]
    public async Task Excel_has_cover_summary_and_one_sheet_per_test()
    {
        using var workbook = Excel(await Sample.AnalyzeAsync());

        workbook.Worksheets.Select(w => w.Name).Should().Equal(
            ["Cover", "Summary", .. Enumerable.Range(1, 8).Select(i => $"JET-{i:00}")]);
    }

    [Fact]
    public async Task Cover_records_which_file_was_tested_and_the_disclaimer()
    {
        var analysis = await Sample.AnalyzeAsync();
        using var workbook = Excel(analysis);
        var cover = workbook.Worksheet("Cover");

        var values = cover.CellsUsed().Select(c => c.GetString()).ToList();
        values.Should().Contain(analysis.Ledger.Sha256);
        values.Should().Contain("A. Auditor");
        values.Should().Contain(v => v.Contains("not financial or audit advice", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Summary_and_test_sheets_list_every_finding()
    {
        var analysis = await Sample.AnalyzeAsync();
        using var workbook = Excel(analysis);
        var summary = workbook.Worksheet("Summary");

        foreach (var (test, row) in analysis.Tests.Select((t, i) => (t, i + 2)))
        {
            summary.Cell(row, 1).GetString().Should().Be(test.Reference);
            summary.Cell(row, 6).GetValue<int>().Should().Be(test.Result!.Findings.Count, test.Reference);

            if (test.Result is not BenfordResult && test.Result.Findings.Count > 0)
            {
                var sheet = workbook.Worksheet(test.Reference);
                var header = sheet.CellsUsed(c => c.GetString() == "Reason").Single().Address.RowNumber;
                var numbered = sheet.Column(1).CellsUsed(c => c.Address.RowNumber > header).Count();
                numbered.Should().Be(test.Result.Findings.Count, test.Reference);
            }
        }
    }

    [Fact]
    public async Task Ledger_text_that_looks_like_a_formula_is_stored_as_text()
    {
        var csv = Sample.Header + "\n"
            + Sample.Rows("JE-1", DocumentSeries.PI, 1, "100.00", "=HYPERLINK(\"\"http://example.invalid\"\";\"\"x\"\")", invoice: "INV-9")
            + Sample.Rows("JE-2", DocumentSeries.PI, 2, "100.00", "=HYPERLINK(\"\"http://example.invalid\"\";\"\"x\"\")", invoice: "INV-9");
        var csvQuoted = csv.Replace(",=HYPERLINK(\"\"http://example.invalid\"\";\"\"x\"\"),", ",\"=HYPERLINK(\"\"http://example.invalid\"\";\"\"x\"\")\",", StringComparison.Ordinal);
        var analysis = await Sample.AnalyzeCsvAsync(csvQuoted);
        var duplicates = analysis.Tests.Single(t => t.Descriptor.Id == DuplicateInvoiceDetector.Id);
        duplicates.Result!.Findings.Should().NotBeEmpty("the test needs a finding whose description is written to the sheet");

        using var workbook = Excel(analysis);
        var cell = workbook.Worksheet(duplicates.Reference).CellsUsed(c => c.GetString().StartsWith("=HYPERLINK", StringComparison.Ordinal)).First();

        cell.HasFormula.Should().BeFalse();
        cell.DataType.Should().Be(XLDataType.Text);
    }

    [Fact]
    public async Task Conclusion_column_offers_a_drop_down_for_the_auditor()
    {
        using var workbook = Excel(await Sample.AnalyzeAsync());

        var validation = workbook.Worksheet("Summary").DataValidations.Single();
        validation.AllowedValues.Should().Be(XLAllowedValues.List);
        validation.Value.Should().Contain("Further work needed");
    }

    [Fact]
    public async Task Markdown_is_deterministic_and_lists_at_most_25_findings_per_test()
    {
        var analysis = await Sample.AnalyzeAsync();

        var first = MarkdownWorkingPaper.Write(analysis, _context);
        var second = MarkdownWorkingPaper.Write(await Sample.AnalyzeAsync(), _context);

        first.Should().Be(second);
        first.Should().Contain(analysis.Ledger.Sha256).And.Contain("not financial or audit advice");
        var largest = analysis.Tests.Max(t => t.Result!.Findings.Count);
        if (largest > MarkdownWorkingPaper.MaxFindingsPerTest)
        {
            first.Should().Contain($"Showing {MarkdownWorkingPaper.MaxFindingsPerTest} of {largest} findings");
        }
    }

    [Fact]
    public async Task Markdown_escapes_text_that_would_break_the_table_or_inject_html()
    {
        var csv = Sample.Header + "\n" + Sample.Rows("JE-1", DocumentSeries.PI, 1, "5000.00", "Office");

        var markdown = MarkdownWorkingPaper.Write(await Sample.AnalyzeCsvAsync(csv, "q1|<script>.csv"), _context);

        markdown.Should().Contain("| Ledger file | q1\\|&lt;script>.csv |");
        markdown.Should().NotContain("<script>");
    }
}
