using System.Net;
using System.Text;
using Astra.Core;
using Astra.Core.Requests;

namespace Astra.Server.IntegrationTests;

public class RequestExportTests
{
    [Fact]
    public async Task Export_returns_csv_under_the_list_filters()
    {
        await using var host = await TestHost.StartAsync();
        var first = Ulid.NewUlid();
        var second = Ulid.NewUlid();
        await host.Db.Requests.InsertBatchAsync([
            new RequestRecord
            {
                Id = first,
                StartedAtUtc = new DateTimeOffset(2026, 12, 1, 8, 0, 0, TimeSpan.Zero),
                ClientKind = "claude-code",
                TokenName = "张三",
                ProviderName = "ChatGPT 订阅",
                AccountName = "a@example.com",
                InboundProtocol = "anthropic",
                UpstreamProtocol = "openai-responses",
                RequestedModel = "claude-sonnet-4-5",
                UpstreamModel = "gpt-5.3-codex",
                Stream = true,
                Status = RequestStatus.Success,
                HttpStatus = 200,
                TtftMs = 120,
                TotalMs = 4500,
                TotalInputTokens = 12000,
                TotalOutputTokens = 800,
                CacheReadTokens = 9000,
                CostNanoUsd = 1_500_000,
                UserAgent = "claude-cli/2.1.0",
            },
            new RequestRecord
            {
                Id = second,
                StartedAtUtc = new DateTimeOffset(2026, 12, 1, 9, 0, 0, TimeSpan.Zero),
                ClientKind = "codex",
                Status = RequestStatus.UpstreamError,
                HttpStatus = 502,
                ErrorType = "upstream_unreachable",
                ErrorMessage = "bad, \"quoted\"\nsecond line",
            },
        ]);

        using var res = await host.Client.GetAsync("/api/requests/export?client=claude-code");
        Assert.Equal(HttpStatusCode.OK, res.StatusCode);
        Assert.Equal("text/csv", res.Content.Headers.ContentType?.MediaType);
        Assert.Contains("astra-requests-", res.Content.Headers.ContentDisposition?.FileName);
        Assert.False(res.Headers.Contains("X-Astra-Export-Truncated"));
        var bytes = await res.Content.ReadAsByteArrayAsync();
        Assert.Equal([0xEF, 0xBB, 0xBF], bytes[..3]);
        var text = Encoding.UTF8.GetString(bytes);
        var lines = text.TrimStart('\uFEFF').Split("\r\n", StringSplitOptions.RemoveEmptyEntries);
        Assert.Equal(2, lines.Length); // header + the matching row only
        Assert.StartsWith("request_id,started_at_utc,status,http_status,client,token_name,", lines[0]);
        Assert.Contains(first, lines[1]);
        Assert.Contains("张三", lines[1]);
        Assert.Contains("claude-sonnet-4-5", lines[1]);
        Assert.Contains(",0.0015,", lines[1]);
        Assert.DoesNotContain(second, text);

        // Unfiltered: both rows; a comma/quote/newline in the error message stays one quoted CSV field.
        using var all = await host.Client.GetAsync("/api/requests/export");
        var allText = Encoding.UTF8.GetString(await all.Content.ReadAsByteArrayAsync());
        Assert.Contains(second, allText);
        Assert.Contains("\"bad, \"\"quoted\"\"\nsecond line\"", allText);
        Assert.Equal(3, allText.TrimStart('\uFEFF').Split("\r\n", StringSplitOptions.RemoveEmptyEntries).Length);
    }
}
