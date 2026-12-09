using AuditAnalytics.Core.Detection;
using ClosedXML.Excel;

namespace AuditAnalytics.Reporting;

/// <summary>
/// Writes the Excel working paper (ADR-0019): a cover, a summary and one sheet per test.
/// Ledger text is always written as a text value, never as a formula.
/// </summary>
public static class ExcelWorkingPaper
{
    private const string MoneyFormat = "#,##0.00";
    private static readonly XLColor _headerFill = XLColor.FromHtml("#DCE6F1");
    private static readonly XLColor _auditorFill = XLColor.FromHtml("#FFF2CC");

    public static void Write(LedgerAnalysis analysis, WorkingPaperContext context, Stream output)
    {
        ArgumentNullException.ThrowIfNull(analysis);
        ArgumentNullException.ThrowIfNull(context);

        using var workbook = new XLWorkbook();
        var date = context.Date.ToDateTime(TimeOnly.MinValue);
        workbook.Properties.Title = WorkingPaperText.Title;
        workbook.Properties.Author = context.PreparedByOrBlank;
        workbook.Properties.Created = date;
        workbook.Properties.Modified = date;

        WriteCover(workbook.Worksheets.Add("Cover"), analysis.Ledger, context);
        WriteSummary(workbook.Worksheets.Add("Summary"), analysis);
        foreach (var test in analysis.Tests)
        {
            WriteTest(workbook.Worksheets.Add(test.Reference), test, analysis);
        }

        workbook.SaveAs(output);
    }

    private static void WriteCover(IXLWorksheet ws, LedgerFacts ledger, WorkingPaperContext context)
    {
        ws.Cell(1, 1).Value = WorkingPaperText.Title;
        ws.Cell(1, 1).Style.Font.Bold = true;
        ws.Cell(1, 1).Style.Font.FontSize = 14;

        var rows = new (string Label, XLCellValue Value)[]
        {
            ("Prepared by", context.PreparedByOrBlank),
            ("Date", context.Date.ToDateTime(TimeOnly.MinValue)),
            ("Reviewed by", string.Empty),
            ("Ledger file", ledger.FileName),
            ("SHA-256 of the file", ledger.Sha256),
            ("Entries", ledger.EntryCount),
            ("Posting period", WorkingPaperText.Period(ledger)),
            ("Total debits", ledger.TotalDebit),
            ("Purpose", WorkingPaperText.Purpose),
            ("Disclaimer", WorkingPaperText.Disclaimer),
        };

        for (var i = 0; i < rows.Length; i++)
        {
            var row = i + 3;
            ws.Cell(row, 1).Value = rows[i].Label;
            ws.Cell(row, 1).Style.Font.Bold = true;
            ws.Cell(row, 2).Value = rows[i].Value;
            ws.Cell(row, 2).Style.Alignment.WrapText = true;
            ws.Cell(row, 2).Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Left;
        }

        ws.Cell(4, 2).Style.DateFormat.Format = "yyyy-mm-dd";
        ws.Cell(5, 2).Style.Fill.BackgroundColor = _auditorFill;
        ws.Cell(10, 2).Style.NumberFormat.Format = MoneyFormat;
        ws.Column(1).Width = 22;
        ws.Column(2).Width = 100;
    }

    private static void WriteSummary(IXLWorksheet ws, LedgerAnalysis analysis)
    {
        string[] headers = ["Ref", "Test", "Assertions", "Population (entries)", "Population amount", "Findings", "Status", "Warnings", "Conclusion", "Comment"];
        Header(ws, 1, headers);

        var row = 2;
        foreach (var test in analysis.Tests)
        {
            ws.Cell(row, 1).Value = test.Reference;
            ws.Cell(row, 2).Value = test.Descriptor.Name;
            ws.Cell(row, 3).Value = WorkingPaperText.Assertions(test.Descriptor);
            if (test.Result is { } result)
            {
                ws.Cell(row, 4).Value = result.PopulationCount;
                ws.Cell(row, 5).Value = result.PopulationAmount;
                ws.Cell(row, 6).Value = result.Findings.Count;
                ws.Cell(row, 8).Value = string.Join(" ", result.Warnings);
            }
            else
            {
                ws.Cell(row, 8).Value = test.NotApplicableReason;
            }

            ws.Cell(row, 7).Value = WorkingPaperText.Status(test);
            ws.Cell(row, 1).SetHyperlink(new XLHyperlink($"'{test.Reference}'!A1"));
            row++;
        }

        ws.Range(2, 5, row - 1, 5).Style.NumberFormat.Format = MoneyFormat;
        AuditorColumns(ws, 2, row - 1, conclusionColumn: 9, lastColumn: 10);
        ws.Range(2, 8, row - 1, 8).Style.Alignment.WrapText = true;
        SetWidths(ws, 8, 34, 22, 12, 16, 10, 28, 60, 18, 40);
        ws.SheetView.FreezeRows(1);
    }

    private static void WriteTest(IXLWorksheet ws, TestOutcome test, LedgerAnalysis analysis)
    {
        var d = test.Descriptor;
        ws.Cell(1, 1).Value = $"{test.Reference}  {d.Name}";
        ws.Cell(1, 1).Style.Font.Bold = true;
        ws.Cell(1, 1).Style.Font.FontSize = 13;

        var framing = new (string Label, string Value)[]
        {
            ("Objective", d.Objective),
            ("Population", d.Population),
            ("Assertions", WorkingPaperText.Assertions(d)),
            ("A finding indicates", d.FindingIndicates),
            ("A finding does not prove", d.FindingDoesNotProve),
            ("Follow-up procedure", d.FollowUp),
            ("When not to use", d.WhenNotToUse),
            ("Parameters", WorkingPaperText.Parameters(d)),
            ("Status", WorkingPaperText.Status(test)),
        };

        var row = 3;
        foreach (var (label, value) in framing)
        {
            ws.Cell(row, 1).Value = label;
            ws.Cell(row, 1).Style.Font.Bold = true;
            ws.Cell(row, 2).Value = value;
            ws.Range(row, 2, row, 9).Merge().Style.Alignment.WrapText = true;
            ws.Row(row).Height = 30;
            row++;
        }

        var warnings = test.Result?.Warnings ?? [test.NotApplicableReason ?? string.Empty];
        foreach (var warning in warnings.Where(w => w.Length > 0))
        {
            ws.Cell(row, 1).Value = "Warning";
            ws.Cell(row, 1).Style.Font.Bold = true;
            ws.Cell(row, 1).Style.Font.FontColor = XLColor.DarkRed;
            ws.Cell(row, 2).Value = warning;
            ws.Range(row, 2, row, 9).Merge().Style.Alignment.WrapText = true;
            row++;
        }

        row++;
        switch (test.Result)
        {
            case BenfordResult benford:
                WriteBenford(ws, row, benford);
                break;
            case { } result:
                WriteFindings(ws, row, FindingView.For(result, analysis.EntriesById));
                break;
            default:
                break;
        }

        ws.Column(1).Width = 24;
    }

    private static void WriteFindings(IXLWorksheet ws, int headerRow, IReadOnlyList<FindingView> findings)
    {
        string[] headers = ["#", "Score", "Entry id(s)", "Document(s)", "Posting date(s)", "Vendor(s)", "Amount", "Description", "Reason", "Conclusion", "Comment", "Reviewed by"];
        Header(ws, headerRow, headers);

        var row = headerRow + 1;
        foreach (var f in findings)
        {
            ws.Cell(row, 1).Value = f.Number;
            ws.Cell(row, 2).Value = f.Score;
            ws.Cell(row, 3).Value = string.Join(", ", f.EntryIds);
            ws.Cell(row, 4).Value = f.Documents;
            ws.Cell(row, 5).Value = f.PostingDates;
            ws.Cell(row, 6).Value = f.Vendors;
            ws.Cell(row, 7).Value = f.Amount;
            ws.Cell(row, 8).Value = f.Description;
            ws.Cell(row, 9).Value = f.Reason;
            row++;
        }

        if (findings.Count == 0)
        {
            ws.Cell(row, 1).Value = "No findings.";
            return;
        }

        var last = row - 1;
        ws.Range(headerRow + 1, 2, last, 2).Style.NumberFormat.Format = "0.00";
        ws.Range(headerRow + 1, 7, last, 7).Style.NumberFormat.Format = MoneyFormat;
        ws.Range(headerRow + 1, 9, last, 9).Style.Alignment.WrapText = true;
        AuditorColumns(ws, headerRow + 1, last, conclusionColumn: 10, lastColumn: 12);
        ws.Range(headerRow, 1, last, 12).SetAutoFilter();
        ws.SheetView.FreezeRows(headerRow);
        SetWidths(ws, 24, 8, 24, 16, 16, 14, 14, 44, 60, 18, 30, 14);
    }

    private static void WriteBenford(IXLWorksheet ws, int row, BenfordResult result)
    {
        foreach (var test in new[] { result.FirstDigit, result.FirstTwoDigits })
        {
            ws.Cell(row, 1).Value = test.FirstDigits == 1 ? "First digit" : "First two digits";
            ws.Cell(row, 1).Style.Font.Bold = true;
            ws.Cell(row, 2).Value = WorkingPaperText.BenfordLine(test);
            ws.Range(row, 2, row, 9).Merge();
            row++;

            Header(ws, row, ["Digits", "Count", "Actual", "Expected", "Z", "Spike"]);
            var first = row + 1;
            foreach (var r in test.Rows)
            {
                row++;
                ws.Cell(row, 1).Value = r.Digits;
                ws.Cell(row, 2).Value = r.Count;
                ws.Cell(row, 3).Value = r.Actual;
                ws.Cell(row, 4).Value = r.Expected;
                ws.Cell(row, 5).Value = r.Z;
                ws.Cell(row, 6).Value = result.Spikes.Contains(r) ? "Yes" : string.Empty;
            }

            ws.Range(first, 3, row, 4).Style.NumberFormat.Format = "0.0000";
            ws.Range(first, 5, row, 5).Style.NumberFormat.Format = "0.00";
            row += 2;
        }
    }

    private static void Header(IXLWorksheet ws, int row, string[] headers)
    {
        for (var i = 0; i < headers.Length; i++)
        {
            ws.Cell(row, i + 1).Value = headers[i];
        }

        var range = ws.Range(row, 1, row, headers.Length);
        range.Style.Font.Bold = true;
        range.Style.Fill.BackgroundColor = _headerFill;
    }

    /// <summary>Empty columns the auditor fills in: a conclusion drop-down plus free text.</summary>
    private static void AuditorColumns(IXLWorksheet ws, int firstRow, int lastRow, int conclusionColumn, int lastColumn)
    {
        if (lastRow < firstRow)
        {
            return;
        }

        ws.Range(firstRow, conclusionColumn, lastRow, lastColumn).Style.Fill.BackgroundColor = _auditorFill;
        ws.Range(firstRow, conclusionColumn, lastRow, conclusionColumn)
            .CreateDataValidation()
            .List($"\"{string.Join(",", WorkingPaperText.Conclusions)}\"", true);
    }

    /// <summary>Fixed widths: measuring text would need fonts installed on the server.</summary>
    private static void SetWidths(IXLWorksheet ws, params double[] widths)
    {
        for (var i = 0; i < widths.Length; i++)
        {
            ws.Column(i + 1).Width = widths[i];
        }
    }
}
