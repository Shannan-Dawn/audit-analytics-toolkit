using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace AuditAnalytics.Edgar;

/// <summary>Where a frame came from: needed to cite the data and its retrieval date (hard rule 2).</summary>
public sealed record FrameSource(FrameRequest Request, string Sha256, DateTimeOffset RetrievedAt, bool FromCache);

/// <summary>
/// Polite client for data.sec.gov (ADR-0022), following the SEC's fair-access rules checked on 2026-12-10:
/// a declared User-Agent with a contact address, at most 10 requests per second (we use at most 4),
/// and downloading only what is needed (every response is cached on disk and never fetched twice).
/// </summary>
public sealed class EdgarClient(HttpClient http, string userAgent, string cacheDirectory, TimeProvider time)
{
    private static readonly TimeSpan _minimumSpacing = TimeSpan.FromMilliseconds(250);
    private const int MaxAttempts = 4;
    private DateTimeOffset _lastRequest = DateTimeOffset.MinValue;

    public string UserAgent { get; } = ValidateUserAgent(userAgent);

    public async Task<(XbrlFrame Frame, FrameSource Source)> GetFrameAsync(FrameRequest request, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);
        Directory.CreateDirectory(cacheDirectory);
        var path = Path.Combine(cacheDirectory, request.CacheName);
        var metaPath = path + ".meta.json";

        if (File.Exists(path) && File.Exists(metaPath))
        {
            var cached = await File.ReadAllTextAsync(path, ct);
            using var meta = JsonDocument.Parse(await File.ReadAllTextAsync(metaPath, ct));
            var retrieved = meta.RootElement.GetProperty("retrieved_at").GetDateTimeOffset();
            return (XbrlFrame.Parse(cached), new FrameSource(request, Sha256(cached), retrieved, FromCache: true));
        }

        var json = await DownloadAsync(request.Url, ct);
        var frame = XbrlFrame.Parse(json);
        var now = time.GetUtcNow();
        await File.WriteAllTextAsync(path, json, ct);
        await File.WriteAllTextAsync(metaPath, JsonSerializer.Serialize(new Dictionary<string, string>
        {
            ["url"] = request.Url.ToString(),
            ["retrieved_at"] = now.ToString("O", System.Globalization.CultureInfo.InvariantCulture),
        }), ct);
        return (frame, new FrameSource(request, Sha256(json), now, FromCache: false));
    }

    private async Task<string> DownloadAsync(Uri url, CancellationToken ct)
    {
        for (var attempt = 1; ; attempt++)
        {
            await WaitForTurnAsync(ct);
            using var message = new HttpRequestMessage(HttpMethod.Get, url);
            message.Headers.TryAddWithoutValidation("User-Agent", UserAgent);
            message.Headers.TryAddWithoutValidation("Accept-Encoding", "gzip, deflate");
            using var response = await http.SendAsync(message, ct);

            if (response.IsSuccessStatusCode)
            {
                return await response.Content.ReadAsStringAsync(ct);
            }

            var retryable = response.StatusCode is HttpStatusCode.TooManyRequests or >= HttpStatusCode.InternalServerError;
            if (!retryable || attempt == MaxAttempts)
            {
                throw new HttpRequestException($"GET {url} failed with {(int)response.StatusCode} {response.StatusCode} after {attempt} attempt(s).", null, response.StatusCode);
            }

            await Task.Delay(TimeSpan.FromSeconds(Math.Pow(2, attempt)), time, ct);
        }
    }

    private async Task WaitForTurnAsync(CancellationToken ct)
    {
        var wait = _lastRequest + _minimumSpacing - time.GetUtcNow();
        if (wait > TimeSpan.Zero)
        {
            await Task.Delay(wait, time, ct);
        }

        _lastRequest = time.GetUtcNow();
    }

    /// <summary>The SEC asks for "Company Name AdminContact@domain"; refuse anything without a contact address.</summary>
    private static string ValidateUserAgent(string userAgent)
    {
        if (string.IsNullOrWhiteSpace(userAgent) || !userAgent.Contains('@', StringComparison.Ordinal) || userAgent.Contains("example.com", StringComparison.OrdinalIgnoreCase))
        {
            throw new ArgumentException("Set SEC_USER_AGENT in .env to \"<application name> <your contact email>\" (SEC fair-access policy). The example value is not accepted.");
        }

        return userAgent.Trim();
    }

    private static string Sha256(string text) => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(text)));
}
