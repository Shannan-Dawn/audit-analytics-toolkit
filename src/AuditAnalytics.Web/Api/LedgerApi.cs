using System.Text;
using AuditAnalytics.Core.Detection;
using AuditAnalytics.Csv;
using AuditAnalytics.Reporting;

namespace AuditAnalytics.Web.Api;

/// <summary>The REST API of ADR-0020. Stateless: nothing is kept after the response.</summary>
public static class LedgerApi
{
    public const string ExcelContentType = "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet";
    public const string MarkdownContentType = "text/markdown; charset=utf-8";

    public static IEndpointRouteBuilder MapLedgerApi(this IEndpointRouteBuilder app)
    {
        var api = app.MapGroup("/api").DisableAntiforgery();

        api.MapGet("/detectors", () => DetectorCatalog.Create(DetectorOptions.Default).Select(d => d.Descriptor));

        api.MapPost("/analyses", async (HttpRequest request, CancellationToken ct) =>
        {
            var (analysis, problem) = await AnalyzeUploadAsync(request, ct);
            return problem ?? Results.Ok(AnalysisResponse.From(analysis!));
        });

        api.MapPost("/working-papers", async (HttpRequest request, string? format, TimeProvider time, CancellationToken ct) =>
        {
            format ??= "xlsx";
            if (format is not ("xlsx" or "md"))
            {
                return Problem(StatusCodes.Status400BadRequest, "Unknown format", "Use format=xlsx or format=md.");
            }

            var (analysis, problem) = await AnalyzeUploadAsync(request, ct);
            if (problem is not null)
            {
                return problem;
            }

            var preparedBy = request.Form["preparedBy"].ToString();
            if (preparedBy.Length > UploadLimits.MaxPreparedByLength)
            {
                return Problem(StatusCodes.Status400BadRequest, "Name too long", $"preparedBy may be at most {UploadLimits.MaxPreparedByLength} characters.");
            }

            var context = new WorkingPaperContext(preparedBy, DateOnly.FromDateTime(time.GetUtcNow().UtcDateTime));
            var file = WorkingPaperFile.Create(analysis!, context, format);
            return Results.File(file.Content, file.ContentType, file.FileName);
        });

        return app;
    }

    private static async Task<(LedgerAnalysis? Analysis, IResult? Problem)> AnalyzeUploadAsync(HttpRequest request, CancellationToken ct)
    {
        if (!request.HasFormContentType)
        {
            return (null, Problem(StatusCodes.Status415UnsupportedMediaType, "Expected multipart/form-data", "Send the ledger CSV as the multipart field 'file'."));
        }

        var form = await request.ReadFormAsync(ct);
        if (form.Files["file"] is not { } file)
        {
            return (null, Problem(StatusCodes.Status400BadRequest, "No file", "Send the ledger CSV as the multipart field 'file'."));
        }

        if (file.Length > UploadLimits.MaxFileBytes)
        {
            return (null, Problem(StatusCodes.Status413PayloadTooLarge, "File too large", $"The limit is {UploadLimits.MaxFileBytes / 1024 / 1024} MB."));
        }

        try
        {
            await using var stream = file.OpenReadStream();
            return (await LedgerAnalyzer.AnalyzeAsync(stream, file.FileName, DetectorOptions.Default, ct), null);
        }
        catch (LedgerFormatException ex)
        {
            return (null, Results.Problem(
                title: "The file is not a valid ledger CSV",
                detail: ex.Message,
                statusCode: StatusCodes.Status400BadRequest,
                extensions: new Dictionary<string, object?> { ["row"] = ex.Row }));
        }
        catch (DecoderFallbackException)
        {
            return (null, Problem(StatusCodes.Status400BadRequest, "The file is not a valid ledger CSV", "The file is not valid UTF-8 text."));
        }
    }

    private static IResult Problem(int status, string title, string detail) =>
        Results.Problem(title: title, detail: detail, statusCode: status);
}
