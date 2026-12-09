using AuditAnalytics.Core.Detection;
using AuditAnalytics.Reporting;

namespace AuditAnalytics.Web.Api;

/// <summary>JSON shape of POST /api/analyses (ADR-0020).</summary>
public sealed record AnalysisResponse(string Disclaimer, LedgerFacts Ledger, IReadOnlyList<TestResponse> Tests)
{
    public static AnalysisResponse From(LedgerAnalysis analysis)
    {
        ArgumentNullException.ThrowIfNull(analysis);
        return new(WorkingPaperText.Disclaimer, analysis.Ledger, analysis.Tests.Select(t => TestResponse.From(t, analysis)).ToList());
    }
}

public sealed record TestResponse(
    string Reference,
    string Id,
    string Name,
    string Status,
    bool Applicable,
    string? NotApplicableReason,
    int? PopulationCount,
    decimal? PopulationAmount,
    IReadOnlyList<string> Warnings,
    IReadOnlyList<FindingView> Findings,
    BenfordResponse? Benford)
{
    public static TestResponse From(TestOutcome test, LedgerAnalysis analysis)
    {
        ArgumentNullException.ThrowIfNull(test);
        ArgumentNullException.ThrowIfNull(analysis);

        var result = test.Result;
        return new(
            test.Reference,
            test.Descriptor.Id,
            test.Descriptor.Name,
            WorkingPaperText.Status(test),
            test.IsApplicable,
            test.NotApplicableReason,
            result?.PopulationCount,
            result?.PopulationAmount,
            result?.Warnings ?? [],
            result is null ? [] : FindingView.For(result, analysis.EntriesById),
            result is BenfordResult b ? new BenfordResponse(b.FirstDigit, b.FirstTwoDigits, b.Spikes) : null);
    }
}

public sealed record BenfordResponse(BenfordTest FirstDigit, BenfordTest FirstTwoDigits, IReadOnlyList<BenfordRow> Spikes);
