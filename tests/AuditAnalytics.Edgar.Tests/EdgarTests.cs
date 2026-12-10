using System.Net;
using System.Text;
using AuditAnalytics.Core.Detection;

namespace AuditAnalytics.Edgar.Tests;

/// <summary>
/// frame_fixture.json: the first three records of a live frames response (us-gaap AccountsPayableCurrent USD CY2023Q4I,
/// retrieved 2026-12-10), with pts set to 3. Source: U.S. SEC, EDGAR; public information that may be copied with citation.
/// </summary>
public sealed class EdgarTests
{
    private const string UserAgent = "audit-analytics-toolkit tester@university.invalid";
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static string Fixture => File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "frame_fixture.json"));

    [Fact]
    public void Frame_parses_the_live_schema()
    {
        var frame = XbrlFrame.Parse(Fixture);

        frame.Tag.Should().Be("AccountsPayableCurrent");
        frame.Period.Should().Be("CY2023Q4I");
        frame.Unit.Should().Be("USD");
        frame.Facts.Should().HaveCount(3);
        frame.Facts[0].Should().Be(new FrameFact(1750, "AAR CORP", 209_700_000m));
    }

    [Fact]
    public void A_frame_whose_point_count_does_not_match_is_rejected()
    {
        var broken = Fixture.Replace("\"pts\": 3", "\"pts\": 4", StringComparison.Ordinal);

        var act = () => XbrlFrame.Parse(broken);

        act.Should().Throw<FormatException>();
    }

    [Fact]
    public void Benford_uses_absolute_values_of_at_least_ten()
    {
        var frame = new XbrlFrame("us-gaap", "NetIncomeLoss", "USD", "CY2023", "Net income", [new(1, "A", -1_500m), new(2, "B", 9m), new(3, "C", 250m)]);
        var source = new FrameSource(new FrameRequest("us-gaap", "NetIncomeLoss", "USD", "CY2023"), "ab", DateTimeOffset.UnixEpoch, true);

        var result = EdgarBenford.Analyse(frame, source);

        result.Excluded.Should().Be(1);
        result.FirstDigit.Count.Should().Be(2);
        result.FirstDigit.Rows.Single(r => r.Digits == 1).Count.Should().Be(1, "-1,500 counts as 1,500");
        result.FirstDigit.Rows.Single(r => r.Digits == 2).Count.Should().Be(1);
    }

    [Fact]
    public void A_frame_without_usable_values_is_not_applicable()
    {
        var frame = new XbrlFrame("us-gaap", "X", "USD", "CY2023", "X", [new(1, "A", 5m)]);

        var act = () => EdgarBenford.Analyse(frame, new FrameSource(new FrameRequest("us-gaap", "X", "USD", "CY2023"), "ab", DateTimeOffset.UnixEpoch, true));

        act.Should().Throw<DetectorNotApplicableException>();
    }

    [Theory]
    [InlineData("")]
    [InlineData("audit-analytics-toolkit")]
    [InlineData("audit-analytics-toolkit your-email@example.com")]
    public void Client_refuses_a_user_agent_without_a_real_contact_address(string userAgent)
    {
        var act = () => new EdgarClient(new HttpClient(), userAgent, "unused", TimeProvider.System);

        act.Should().Throw<ArgumentException>().WithMessage("*SEC_USER_AGENT*");
    }

    [Fact]
    public async Task Client_declares_its_user_agent_retries_on_429_and_caches_the_response()
    {
        var handler = new FakeHandler([HttpStatusCode.TooManyRequests, HttpStatusCode.OK], Fixture);
        var cache = Path.Combine(Path.GetTempPath(), "edgar-test-" + Guid.NewGuid().ToString("N"));
        var client = new EdgarClient(new HttpClient(handler), UserAgent, cache, new FastTime());
        var request = new FrameRequest("us-gaap", "AccountsPayableCurrent", "USD", "CY2023Q4I");

        try
        {
            var (first, firstSource) = await client.GetFrameAsync(request, Ct);
            var (second, secondSource) = await client.GetFrameAsync(request, Ct);

            handler.Requests.Should().HaveCount(2, "one 429 and one success; the second call comes from the cache");
            handler.Requests.Should().OnlyContain(r => r.Headers.UserAgent.ToString() == UserAgent);
            handler.Requests[0].RequestUri!.ToString().Should().Be("https://data.sec.gov/api/xbrl/frames/us-gaap/AccountsPayableCurrent/USD/CY2023Q4I.json");
            firstSource.FromCache.Should().BeFalse();
            secondSource.FromCache.Should().BeTrue();
            secondSource.Sha256.Should().Be(firstSource.Sha256);
            second.Facts.Should().Equal(first.Facts);
        }
        finally
        {
            Directory.Delete(cache, recursive: true);
        }
    }

    [Fact]
    public async Task Client_gives_up_on_a_client_error_without_retrying()
    {
        var handler = new FakeHandler([HttpStatusCode.Forbidden], Fixture);
        var client = new EdgarClient(new HttpClient(handler), UserAgent, Path.Combine(Path.GetTempPath(), "edgar-test-" + Guid.NewGuid().ToString("N")), new FastTime());

        var act = () => client.GetFrameAsync(new FrameRequest("us-gaap", "X", "USD", "CY2023"), Ct);

        await act.Should().ThrowAsync<HttpRequestException>();
        handler.Requests.Should().HaveCount(1);
    }

    [Fact]
    public void DotEnv_reads_a_quoted_value_and_ignores_comments()
    {
        var file = Path.GetTempFileName();
        File.WriteAllText(file, "# SEC_USER_AGENT=\"commented\"\nOTHER=1\nAA_TEST_KEY_7F3=\"app me@university.invalid\"\n");

        DotEnv.Get("AA_TEST_KEY_7F3", file).Should().Be("app me@university.invalid");
        File.Delete(file);
    }

    private sealed class FakeHandler(HttpStatusCode[] statuses, string body) : HttpMessageHandler
    {
        public List<HttpRequestMessage> Requests { get; } = [];

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Requests.Add(request);
            var status = statuses[Math.Min(Requests.Count - 1, statuses.Length - 1)];
            return Task.FromResult(new HttpResponseMessage(status) { Content = new StringContent(body, Encoding.UTF8, "application/json") });
        }
    }

    /// <summary>A clock whose delays complete at once, so retry back-off does not slow the tests.</summary>
    private sealed class FastTime : TimeProvider
    {
        public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period)
        {
            callback(state);
            return new NoTimer();
        }

        private sealed class NoTimer : ITimer
        {
            public bool Change(TimeSpan dueTime, TimeSpan period) => true;

            public void Dispose()
            {
            }

            public ValueTask DisposeAsync() => ValueTask.CompletedTask;
        }
    }
}
