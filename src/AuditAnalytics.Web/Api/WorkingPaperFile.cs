using System.Text;
using AuditAnalytics.Reporting;

namespace AuditAnalytics.Web.Api;

/// <summary>A working paper rendered to bytes, shared by the API download and the UI download.</summary>
public sealed record WorkingPaperFile(byte[] Content, string ContentType, string FileName)
{
    public static WorkingPaperFile Create(LedgerAnalysis analysis, WorkingPaperContext context, string format)
    {
        ArgumentNullException.ThrowIfNull(analysis);
        var name = $"working-paper-{SafeName(analysis.Ledger.FileName)}-{context.Date:yyyy-MM-dd}";

        if (format == "md")
        {
            return new(Encoding.UTF8.GetBytes(MarkdownWorkingPaper.Write(analysis, context)), LedgerApi.MarkdownContentType, name + ".md");
        }

        using var stream = new MemoryStream();
        ExcelWorkingPaper.Write(analysis, context, stream);
        return new(stream.ToArray(), LedgerApi.ExcelContentType, name + ".xlsx");
    }

    /// <summary>Only letters, digits and dashes from the uploaded name end up in the download name.</summary>
    private static string SafeName(string fileName)
    {
        var stem = Path.GetFileNameWithoutExtension(fileName);
        var safe = new string(stem.Select(c => char.IsAsciiLetterOrDigit(c) ? c : '-').ToArray()).Trim('-');
        return safe.Length == 0 ? "ledger" : safe[..Math.Min(safe.Length, 60)];
    }
}
