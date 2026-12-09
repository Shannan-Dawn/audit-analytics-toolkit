using System.Globalization;
using AuditAnalytics.Core.Detection;

namespace AuditAnalytics.Reporting;

/// <summary>Who prepared the working paper and when. Inputs, not the clock, so output is reproducible (ADR-0019).</summary>
public sealed record WorkingPaperContext(string PreparedBy, DateOnly Date)
{
    public string PreparedByOrBlank => string.IsNullOrWhiteSpace(PreparedBy) ? "(not stated)" : PreparedBy.Trim();
}

/// <summary>Fixed wording shared by the working papers, the API and the UI.</summary>
public static class WorkingPaperText
{
    public const string Title = "Journal-entry testing: working paper";

    public const string Disclaimer =
        "Educational tool, not financial or audit advice. Findings are selections for follow-up, not conclusions of error or fraud. " +
        "Detection rates measured on synthetic data (results/evaluation.md) do not carry over to real ledgers.";

    public const string Purpose =
        "Select journal entries with characteristics associated with error or management override for follow-up. " +
        "Each test lists its objective, population, related assertions, what a finding does and does not indicate, and the follow-up procedure.";

    public static readonly string[] Conclusions = ["No exception", "Exception", "Further work needed"];

    public static string Status(TestOutcome test) => test.Result switch
    {
        null => "Not applicable",
        { Findings.Count: 0 } and not BenfordResult => "No findings",
        BenfordResult b => DetectionHelpers.Text($"First digit: {Conformity(b.FirstDigit.Conformity)}; first two digits: {Conformity(b.FirstTwoDigits.Conformity)}"),
        var r => string.Create(CultureInfo.InvariantCulture, $"{r.Findings.Count} finding(s) to follow up"),
    };

    public static string Period(LedgerFacts facts) => facts.FirstPostingDate is null
        ? "(empty ledger)"
        : string.Create(CultureInfo.InvariantCulture, $"{facts.FirstPostingDate:yyyy-MM-dd} to {facts.LastPostingDate:yyyy-MM-dd}");

    public static string BenfordLine(BenfordTest test) => DetectionHelpers.Text(
        $"N = {test.Count}; MAD = {test.Mad:0.0000} ({Conformity(test.Conformity)}); chi-square = {test.ChiSquare:0.00} with {test.DegreesOfFreedom} df, p = {test.PValue:0.0000}");

    public static string Conformity(BenfordConformity conformity) => conformity switch
    {
        BenfordConformity.Close => "close conformity",
        BenfordConformity.Acceptable => "acceptable conformity",
        BenfordConformity.MarginallyAcceptable => "marginally acceptable conformity",
        BenfordConformity.Nonconformity => "nonconformity",
        _ => throw new ArgumentOutOfRangeException(nameof(conformity)),
    };

    public static string Assertions(DetectorDescriptor d) => string.Join(", ", d.Assertions);

    public static string Parameters(DetectorDescriptor d) =>
        string.Join("; ", d.Parameters.Select(p => $"{p.Key} = {p.Value}"));
}
