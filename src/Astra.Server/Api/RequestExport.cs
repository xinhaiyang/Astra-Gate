using System.Globalization;
using System.Text;
using Astra.Core;
using Astra.Core.Requests;
using Astra.Data;
using Astra.Data.Repositories;

namespace Astra.Server.Api;

/// <summary>
/// CSV export of the request log (GET /api/requests/export): the same filters as the list, metadata only (never
/// captured bodies), newest first. UTF-8 with a BOM so Excel opens Chinese text correctly; RFC 4180 quoting.
/// </summary>
public static class RequestExport
{
    /// <summary>Rows one export returns at most; more matching rows are cut off and the response says so.</summary>
    public const int MaxRows = 100_000;

    private static readonly string[] Columns =
    [
        "request_id", "started_at_utc", "status", "http_status", "client", "token_name", "provider_name",
        "account_name", "inbound_protocol", "upstream_protocol", "requested_model", "upstream_model",
        "response_model", "system_model", "stream", "ttft_ms", "total_ms", "output_tps", "total_input_tokens",
        "total_output_tokens", "cache_read_tokens", "cache_write_tokens", "reasoning_tokens", "cost_nanousd",
        "cost_usd", "usage_source", "error_type", "error_message", "upstream_request_id", "user_agent",
        "remote", "client_ip",
    ];

    /// <summary>The CSV bytes for the filtered rows and whether the row cap cut the result short.</summary>
    public static async Task<(byte[] Bytes, bool Truncated)> CsvAsync(AstraDatabase db, RequestQuery query, CancellationToken ct)
    {
        var rows = await db.Requests.ExportAsync(query, MaxRows + 1, ct);
        var truncated = rows.Count > MaxRows;
        if (truncated) rows.RemoveRange(MaxRows, rows.Count - MaxRows);
        return (Build(rows), truncated);
    }

    /// <summary>The CSV document (header row + one row per request), UTF-8 with BOM and CRLF line endings.</summary>
    public static byte[] Build(IReadOnlyList<RequestRecord> rows)
    {
        var sb = new StringBuilder(rows.Count * 256 + 512);
        sb.Append(string.Join(",", Columns)).Append("\r\n");
        foreach (var r in rows)
        {
            sb.Append(Field(r.Id))
                .Append(',').Append(Field(r.StartedAtUtc.ToUniversalTime().ToString("O", CultureInfo.InvariantCulture)))
                .Append(',').Append(Field(r.Status))
                .Append(',').Append(Number(r.HttpStatus))
                .Append(',').Append(Field(r.ClientKind))
                .Append(',').Append(Field(r.TokenName))
                .Append(',').Append(Field(r.ProviderName))
                .Append(',').Append(Field(r.AccountName))
                .Append(',').Append(Field(r.InboundProtocol))
                .Append(',').Append(Field(r.UpstreamProtocol))
                .Append(',').Append(Field(r.RequestedModel))
                .Append(',').Append(Field(r.UpstreamModel))
                .Append(',').Append(Field(r.ResponseModel))
                .Append(',').Append(Field(r.SystemModelId))
                .Append(',').Append(r.Stream ? "true" : "false")
                .Append(',').Append(Number(r.TtftMs))
                .Append(',').Append(Number(r.TotalMs))
                .Append(',').Append(r.OutputTps is { } tps ? tps.ToString("0.###", CultureInfo.InvariantCulture) : "")
                .Append(',').Append(r.TotalInputTokens)
                .Append(',').Append(r.TotalOutputTokens)
                .Append(',').Append(r.CacheReadTokens)
                .Append(',').Append(r.CacheWriteTokens)
                .Append(',').Append(r.ReasoningTokens)
                .Append(',').Append(r.CostNanoUsd)
                .Append(',').Append(Field(Money.FromNanos(r.CostNanoUsd).ToString(CultureInfo.InvariantCulture)))
                .Append(',').Append(Field(r.UsageSource))
                .Append(',').Append(Field(r.ErrorType))
                .Append(',').Append(Field(r.ErrorMessage))
                .Append(',').Append(Field(r.UpstreamRequestId))
                .Append(',').Append(Field(r.UserAgent))
                .Append(',').Append(r.Remote ? "true" : "false")
                .Append(',').Append(Field(r.ClientIp))
                .Append("\r\n");
        }
        var preamble = Encoding.UTF8.GetPreamble();
        var body = Encoding.UTF8.GetBytes(sb.ToString());
        var bytes = new byte[preamble.Length + body.Length];
        Buffer.BlockCopy(preamble, 0, bytes, 0, preamble.Length);
        Buffer.BlockCopy(body, 0, bytes, preamble.Length, body.Length);
        return bytes;
    }

    private static string Number(long? value) => value?.ToString(CultureInfo.InvariantCulture) ?? "";

    /// <summary>One CSV field: quoted when it holds a comma, quote or line break (quotes doubled).</summary>
    private static string Field(string? value)
    {
        if (string.IsNullOrEmpty(value)) return "";
        if (value.IndexOfAny([',', '"', '\r', '\n']) < 0) return value;
        return '"' + value.Replace("\"", "\"\"") + '"';
    }
}
