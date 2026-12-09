using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using AuditAnalytics.Core.Detection;
using AuditAnalytics.Reporting;
using AuditAnalytics.Web.Api;
using ClosedXML.Excel;
using Microsoft.AspNetCore.Mvc.Testing;

namespace AuditAnalytics.Web.Tests;

public sealed class ApiTests(WebApplicationFactory<Program> factory) : IClassFixture<WebApplicationFactory<Program>>
{
    private readonly HttpClient _client = factory.CreateClient();
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static string SamplePath => Path.Combine(AppContext.BaseDirectory, "SampleData", "ledger.csv");

    private static MultipartFormDataContent Upload(byte[] content, string fileName = "ledger.csv", string? preparedBy = null)
    {
        var file = new ByteArrayContent(content);
        file.Headers.ContentType = new MediaTypeHeaderValue("text/csv");
        var form = new MultipartFormDataContent { { file, "file", fileName } };
        if (preparedBy is not null)
        {
            form.Add(new StringContent(preparedBy), "preparedBy");
        }

        return form;
    }

    [Fact]
    public async Task Detectors_endpoint_lists_the_eight_tests_with_their_audit_framing()
    {
        using var json = JsonDocument.Parse(await _client.GetStringAsync(new Uri("/api/detectors", UriKind.Relative), Ct));

        var tests = json.RootElement.EnumerateArray().ToList();
        tests.Should().HaveCount(8);
        tests.Should().OnlyContain(t => t.GetProperty("followUp").GetString()!.Length > 0);
        tests[0].GetProperty("assertions")[0].ValueKind.Should().Be(JsonValueKind.String, "enums are serialised by name");
    }

    [Fact]
    public async Task Analysis_of_the_sample_matches_the_reporting_library()
    {
        var bytes = await File.ReadAllBytesAsync(SamplePath, Ct);
        using var direct = new MemoryStream(bytes);
        var expected = await LedgerAnalyzer.AnalyzeAsync(direct, "ledger.csv", DetectorOptions.Default, Ct);

        using var response = await _client.PostAsync(new Uri("/api/analyses", UriKind.Relative), Upload(bytes), Ct);

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync(Ct));
        json.RootElement.GetProperty("ledger").GetProperty("sha256").GetString().Should().Be(expected.Ledger.Sha256);
        json.RootElement.GetProperty("disclaimer").GetString().Should().Contain("not financial or audit advice");
        var counts = json.RootElement.GetProperty("tests").EnumerateArray().Select(t => t.GetProperty("findings").GetArrayLength());
        counts.Should().Equal(expected.Tests.Select(t => t.Result!.Findings.Count));
        json.RootElement.GetProperty("tests")[0].GetProperty("benford").GetProperty("firstDigit").GetProperty("rows").GetArrayLength().Should().Be(9);
    }

    [Fact]
    public async Task A_malformed_ledger_gives_problem_details_naming_the_row()
    {
        var csv = await File.ReadAllTextAsync(SamplePath, Ct);
        var lines = csv.Split('\n');
        lines[3] = lines[3].Replace(",manual", ",robot", StringComparison.Ordinal);

        using var response = await _client.PostAsync(new Uri("/api/analyses", UriKind.Relative), Upload(Encoding.UTF8.GetBytes(string.Join('\n', lines))), Ct);

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        response.Content.Headers.ContentType!.MediaType.Should().Be("application/problem+json");
        var problem = await response.Content.ReadFromJsonAsync<JsonElement>(Ct);
        problem.GetProperty("row").GetInt32().Should().Be(4);
    }

    [Fact]
    public async Task Missing_file_and_wrong_content_type_are_rejected()
    {
        using var noFile = await _client.PostAsync(new Uri("/api/analyses", UriKind.Relative), new MultipartFormDataContent { { new StringContent("x"), "other" } }, Ct);
        using var notMultipart = await _client.PostAsync(new Uri("/api/analyses", UriKind.Relative), new StringContent("a,b", Encoding.UTF8, "text/csv"), Ct);

        noFile.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        notMultipart.StatusCode.Should().Be(HttpStatusCode.UnsupportedMediaType);
    }

    [Fact]
    public async Task A_file_over_the_limit_is_rejected_with_413()
    {
        var tooLarge = new byte[UploadLimits.MaxFileBytes + 1];

        using var response = await _client.PostAsync(new Uri("/api/analyses", UriKind.Relative), Upload(tooLarge), Ct);

        response.StatusCode.Should().Be(HttpStatusCode.RequestEntityTooLarge);
    }

    [Fact]
    public async Task Excel_working_paper_downloads_with_a_safe_file_name()
    {
        var bytes = await File.ReadAllBytesAsync(SamplePath, Ct);

        using var response = await _client.PostAsync(new Uri("/api/working-papers?format=xlsx", UriKind.Relative), Upload(bytes, "../../q1 ledger.csv", "A. Auditor"), Ct);

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        response.Content.Headers.ContentType!.MediaType.Should().Be(LedgerApi.ExcelContentType);
        response.Content.Headers.ContentDisposition!.FileName.Should().MatchRegex("^\"?working-paper-q1-ledger-\\d{4}-\\d{2}-\\d{2}\\.xlsx\"?$");
        using var workbook = new XLWorkbook(await response.Content.ReadAsStreamAsync(Ct));
        workbook.Worksheet("Cover").CellsUsed().Should().Contain(c => c.GetString() == "A. Auditor");
    }

    [Fact]
    public async Task Markdown_working_paper_and_unknown_format()
    {
        var bytes = await File.ReadAllBytesAsync(SamplePath, Ct);

        using var md = await _client.PostAsync(new Uri("/api/working-papers?format=md", UriKind.Relative), Upload(bytes), Ct);
        using var pdf = await _client.PostAsync(new Uri("/api/working-papers?format=pdf", UriKind.Relative), Upload(bytes), Ct);

        (await md.Content.ReadAsStringAsync(Ct)).Should().StartWith("# Journal-entry testing");
        pdf.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Home_page_renders()
    {
        var html = await _client.GetStringAsync(new Uri("/", UriKind.Relative), Ct);

        html.Should().Contain("Test a general ledger").And.Contain("Not financial or audit advice");
    }
}
