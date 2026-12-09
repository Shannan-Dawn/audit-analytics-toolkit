using System.Text;
using AuditAnalytics.Core.Detection;
using AuditAnalytics.Core.Ledger;

namespace AuditAnalytics.Reporting.Tests;

internal static class Sample
{
    public static string LedgerPath => Path.Combine(RepositoryRoot(), "data", "sample", "default-small-seed42", "ledger.csv");

    public static async Task<LedgerAnalysis> AnalyzeAsync()
    {
        await using var file = File.OpenRead(LedgerPath);
        return await LedgerAnalyzer.AnalyzeAsync(file, LedgerPath, DetectorOptions.Default, TestContext.Current.CancellationToken);
    }

    public static Task<LedgerAnalysis> AnalyzeCsvAsync(string csv, string fileName = "test.csv")
    {
        using var stream = new MemoryStream(Encoding.UTF8.GetBytes(csv));
        return LedgerAnalyzer.AnalyzeAsync(stream, fileName, DetectorOptions.Default, TestContext.Current.CancellationToken);
    }

    public const string Header = "entry_id,series,document_number,line_number,posting_date,document_date,account,debit,credit,vendor_id,invoice_number,description,created_by,approved_by,source";

    /// <summary>One balanced two-line entry as CSV rows.</summary>
    public static string Rows(string id, DocumentSeries series, int number, string amount, string description, string date = "2025-03-05", string? vendor = "V001", string? invoice = null) =>
        $"{id},{series},{number},1,{date},{date},611000,{amount},0.00,{vendor},{invoice ?? id},{description},U01,,manual\n" +
        $"{id},{series},{number},2,{date},{date},440000,0.00,{amount},{vendor},{invoice ?? id},{description},U01,,manual\n";

    public static string RepositoryRoot()
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
        {
            if (File.Exists(Path.Combine(dir.FullName, "AuditAnalytics.slnx")))
            {
                return dir.FullName;
            }
        }

        throw new InvalidOperationException("Repository root not found.");
    }
}
