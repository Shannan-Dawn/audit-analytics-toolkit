using System.Globalization;
using System.Text;
using AuditAnalytics.Core.Detection;

namespace AuditAnalytics.Reporting;

/// <summary>A readable Markdown version of the working paper (ADR-0019). The Excel file holds the full lists.</summary>
public static class MarkdownWorkingPaper
{
    public const int MaxFindingsPerTest = 25;

    public static string Write(LedgerAnalysis analysis, WorkingPaperContext context)
    {
        ArgumentNullException.ThrowIfNull(analysis);
        ArgumentNullException.ThrowIfNull(context);

        var md = new StringBuilder();
        var ledger = analysis.Ledger;

        Line(md, $"# {WorkingPaperText.Title}");
        Line(md);
        Line(md, $"> **{WorkingPaperText.Disclaimer}**");
        Line(md);
        Line(md, $"| | |");
        Line(md, $"|---|---|");
        Line(md, $"| Prepared by | {Cell(context.PreparedByOrBlank)} |");
        Line(md, $"| Date | {context.Date:yyyy-MM-dd} |");
        Line(md, $"| Ledger file | {Cell(ledger.FileName)} |");
        Line(md, $"| SHA-256 | `{ledger.Sha256}` |");
        Line(md, $"| Entries | {ledger.EntryCount:N0} |");
        Line(md, $"| Posting period | {WorkingPaperText.Period(ledger)} |");
        Line(md, $"| Total debits | {DetectionHelpers.Money(ledger.TotalDebit)} |");
        Line(md);
        Line(md, $"{WorkingPaperText.Purpose}");
        Line(md);
        Line(md, $"## Summary");
        Line(md);
        Line(md, $"| Ref | Test | Population | Findings | Status |");
        Line(md, $"|---|---|---|---|---|");
        foreach (var t in analysis.Tests)
        {
            var population = t.Result is { } r ? DetectionHelpers.Text($"{r.PopulationCount:N0} entries, {DetectionHelpers.Money(r.PopulationAmount)}") : "n/a";
            var findings = t.Result is { } res ? res.Findings.Count.ToString(CultureInfo.InvariantCulture) : "n/a";
            Line(md, $"| {t.Reference} | {Cell(t.Descriptor.Name)} | {population} | {findings} | {Cell(WorkingPaperText.Status(t))} |");
        }

        foreach (var t in analysis.Tests)
        {
            WriteTest(md, t, analysis);
        }

        return md.ToString();
    }

    private static void WriteTest(StringBuilder md, TestOutcome t, LedgerAnalysis analysis)
    {
        var d = t.Descriptor;
        Line(md);
        Line(md, $"## {t.Reference} {Cell(d.Name)}");
        Line(md);
        Line(md, $"- **Objective:** {Cell(d.Objective)}");
        Line(md, $"- **Population:** {Cell(d.Population)}");
        Line(md, $"- **Assertions:** {WorkingPaperText.Assertions(d)}");
        Line(md, $"- **A finding indicates:** {Cell(d.FindingIndicates)}");
        Line(md, $"- **A finding does not prove:** {Cell(d.FindingDoesNotProve)}");
        Line(md, $"- **Follow-up:** {Cell(d.FollowUp)}");
        Line(md, $"- **When not to use:** {Cell(d.WhenNotToUse)}");
        Line(md, $"- **Parameters:** {Cell(WorkingPaperText.Parameters(d))}");
        Line(md, $"- **Status:** {Cell(WorkingPaperText.Status(t))}");

        foreach (var warning in t.Result?.Warnings ?? [t.NotApplicableReason ?? string.Empty])
        {
            if (warning.Length > 0)
            {
                Line(md, $"- **Warning:** {Cell(warning)}");
            }
        }

        switch (t.Result)
        {
            case BenfordResult benford:
                Line(md);
                Line(md, $"- First digit: {WorkingPaperText.BenfordLine(benford.FirstDigit)}");
                Line(md, $"- First two digits: {WorkingPaperText.BenfordLine(benford.FirstTwoDigits)}");
                Line(md, $"- Spikes (first two digits): {(benford.Spikes.Count == 0 ? "none" : string.Join(", ", benford.Spikes.Select(s => s.Digits.ToString(CultureInfo.InvariantCulture))))}");
                break;
            case { Findings.Count: > 0 } result:
                var views = FindingView.For(result, analysis.EntriesById);
                Line(md);
                Line(md, $"| # | Score | Entries | Document(s) | Date(s) | Amount | Reason |");
                Line(md, $"|---|---|---|---|---|---|---|");
                foreach (var f in views.Take(MaxFindingsPerTest))
                {
                    Line(md, $"| {f.Number} | {f.Score:0.00} | {Cell(string.Join(", ", f.EntryIds))} | {Cell(f.Documents)} | {f.PostingDates} | {DetectionHelpers.Money(f.Amount)} | {Cell(f.Reason)} |");
                }

                if (views.Count > MaxFindingsPerTest)
                {
                    Line(md);
                    Line(md, $"Showing {MaxFindingsPerTest} of {views.Count} findings, highest score first. The Excel working paper lists all of them.");
                }

                break;
            default:
                break;
        }
    }

    /// <summary>Keeps ledger text from breaking the table or adding Markdown/HTML markup.</summary>
    private static string Cell(string text) => text
        .Replace("\\", "\\\\", StringComparison.Ordinal)
        .Replace("|", "\\|", StringComparison.Ordinal)
        .Replace("<", "&lt;", StringComparison.Ordinal)
        .Replace("\r", " ", StringComparison.Ordinal)
        .Replace("\n", " ", StringComparison.Ordinal);

    private static void Line(StringBuilder md, FormattableString? text = null)
    {
        md.Append(text is null ? string.Empty : FormattableString.Invariant(text)).Append('\n');
    }
}
