using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace AuroraPlayer.Sources;

/// <summary>脚本 lx.request 的 options 反序列化目标。</summary>
public sealed class HttpRequestSpec
{
    public string Url { get; set; } = "";

    [JsonPropertyName("method")]
    public string Method { get; set; } = "GET";

    [JsonPropertyName("headers")]
    public Dictionary<string, string>? Headers { get; set; }

    [JsonPropertyName("body")]
    public string? Body { get; set; }

    [JsonPropertyName("form")]
    public Dictionary<string, string>? Form { get; set; }

    [JsonPropertyName("formData")]
    public Dictionary<string, string>? FormData { get; set; }

    [JsonPropertyName("timeout")]
    public int TimeoutMs { get; set; }
}

/// <summary>回传给脚本的响应结构（序列化为 JSON 字符串）。</summary>
public sealed class HttpResponseSpec
{
    [JsonPropertyName("statusCode")]
    public int StatusCode { get; set; }

    [JsonPropertyName("body")]
    public string Body { get; set; } = "";

    [JsonPropertyName("headers")]
    public Dictionary<string, string> Headers { get; set; } = new();

    [JsonPropertyName("error")]
    public string? Error { get; set; }
}

/// <summary>
/// lx.request 的默认 HTTP 实现。用独立的 HttpClient（连接池复用），
/// 禁止跟随到非 HTTP(S) 协议，防止脚本访问本地文件（沙箱网络边界）。
/// </summary>
internal static class HttpBridgeDefault
{
    private static readonly HttpClient Client = new()
    {
        Timeout = Timeout.InfiniteTimeSpan // 每次请求用 CTS 单独控制超时
    };

    internal static async Task<HttpResponseSpec> SendAsync(HttpRequestSpec spec)
    {
        using var cts = new CancellationTokenSource(
            spec.TimeoutMs > 0 ? TimeSpan.FromMilliseconds(spec.TimeoutMs) : TimeSpan.FromSeconds(15));

        var method = new HttpMethod(string.IsNullOrWhiteSpace(spec.Method) ? "GET" : spec.Method.ToUpperInvariant());
        using var req = new HttpRequestMessage(method, spec.Url);

        if (spec.Headers is not null)
        {
            foreach (var (k, v) in spec.Headers)
            {
                if (string.Equals(k, "Content-Type", StringComparison.OrdinalIgnoreCase))
                    continue;
                req.Headers.TryAddWithoutValidation(k, v);
            }
        }

        // form / formData —— application/x-www-form-urlencoded
        if (spec.Form is { Count: > 0 } || spec.FormData is { Count: > 0 })
        {
            var pairs = new List<string>();
            if (spec.Form is not null)
                pairs.AddRange(spec.Form.Select(kv => $"{Uri.EscapeDataString(kv.Key)}={Uri.EscapeDataString(kv.Value)}"));
            if (spec.FormData is not null)
                pairs.AddRange(spec.FormData.Select(kv => $"{Uri.EscapeDataString(kv.Key)}={Uri.EscapeDataString(kv.Value)}"));
            req.Content = new StringContent(string.Join("&", pairs), Encoding.UTF8, "application/x-www-form-urlencoded");
        }
        else if (spec.Body is not null)
        {
            var contentType = spec.Headers?.FirstOrDefault(
                h => string.Equals(h.Key, "Content-Type", StringComparison.OrdinalIgnoreCase)).Value;
            req.Content = new StringContent(spec.Body, Encoding.UTF8,
                string.IsNullOrWhiteSpace(contentType) ? "application/json" : contentType);
        }

        using var resp = await Client.SendAsync(req, cts.Token).ConfigureAwait(false);
        var body = await resp.Content.ReadAsStringAsync(cts.Token).ConfigureAwait(false);
        var headers = resp.Headers.ToDictionary(h => h.Key, h => string.Join(", ", h.Value));

        return new HttpResponseSpec
        {
            StatusCode = (int)resp.StatusCode,
            Body = body,
            Headers = headers
        };
    }
}
