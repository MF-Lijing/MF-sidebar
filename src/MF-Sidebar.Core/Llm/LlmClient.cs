using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;

namespace MFSidebar.Core.Llm;

/// <summary>
/// OpenAI 兼容客户端：POST {base}/v1/chat/completions，返回 choices[0].message.content。
/// 可注入 HttpMessageHandler 以便单测，无需真实网络、无需新增 NuGet 包。
/// </summary>
public sealed class LlmClient
{
    private readonly LlmConfig _cfg;
    private readonly HttpClient _http;

    public LlmClient(LlmConfig cfg) : this(cfg, null) { }

    public LlmClient(LlmConfig cfg, HttpMessageHandler? handler)
    {
        _cfg = cfg;
        int seconds = cfg.TimeoutSeconds > 0 ? cfg.TimeoutSeconds : 120;
        _http = handler is null
            ? new HttpClient { Timeout = TimeSpan.FromSeconds(seconds) }
            : new HttpClient(handler) { Timeout = TimeSpan.FromSeconds(seconds) };
    }

    /// <summary>基址含 /v1 则直接用，否则补 /v1，再拼 /chat/completions。</summary>
    public static string BuildUrl(string? baseUrl)
    {
        string b = (baseUrl ?? "").Trim().TrimEnd('/');
        if (b.Length == 0) return "/v1/chat/completions";
        if (!b.Contains("/v1", StringComparison.OrdinalIgnoreCase)) b += "/v1";
        return b + "/chat/completions";
    }

    /// <summary>返回模型正文；错误按 HTTP/网络/超时/取消分类为 LlmException。</summary>
    public async Task<string> ChatAsync(LlmRequest req, CancellationToken ct = default)
    {
        if (!_cfg.IsConfigured)
            throw new LlmException(LlmErrorKind.NotConfigured,
                "LLM 尚未配置：请在 AI 面板填写服务地址(BaseUrl)与模型(Model)。");

        using var msg = new HttpRequestMessage(HttpMethod.Post, BuildUrl(_cfg.BaseUrl));
        if (!string.IsNullOrWhiteSpace(_cfg.ApiKey))
            msg.Headers.Authorization = new AuthenticationHeaderValue("Bearer", _cfg.ApiKey);
        msg.Content = new StringContent(BuildRequestBody(req), Encoding.UTF8, "application/json");

        HttpResponseMessage resp;
        try
        {
            resp = await _http.SendAsync(msg, ct).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            throw new LlmException(LlmErrorKind.Cancelled, "已取消。");
        }
        catch (OperationCanceledException)
        {
            throw new LlmException(LlmErrorKind.Timeout,
                "LLM 请求超时；可调大超时秒数、缩短输入或换更快的模型。");
        }
        catch (HttpRequestException ex)
        {
            throw new LlmException(LlmErrorKind.Network, "无法连接 LLM 端点：" + ex.Message);
        }

        using (resp)
        {
            string body = await resp.Content.ReadAsStringAsync().ConfigureAwait(false);
            if (!resp.IsSuccessStatusCode)
            {
                int code = (int)resp.StatusCode;
                var kind = code switch
                {
                    401 or 403 => LlmErrorKind.Unauthorized,
                    429 => LlmErrorKind.RateLimited,
                    _ => LlmErrorKind.Server,
                };
                string label = kind switch
                {
                    LlmErrorKind.Unauthorized => "API Key 无效或无权访问(401/403)",
                    LlmErrorKind.RateLimited => "请求过于频繁(429)，请稍后重试",
                    _ => $"服务端错误({code})",
                };
                throw new LlmException(kind, label + "：" + Trim(body));
            }
            return LlmResultParser.ExtractContent(body);
        }
    }

    private string BuildRequestBody(LlmRequest req)
    {
        object userContent;
        if (_cfg.IncludeSnapshot && req.SnapshotPng is { Length: > 0 })
        {
            string data = Convert.ToBase64String(req.SnapshotPng);
            userContent = new object[]
            {
                new { type = "text", text = req.User },
                new { type = "image_url", image_url = new { url = "data:image/png;base64," + data } },
            };
        }
        else
        {
            userContent = req.User;
        }

        var payload = new
        {
            model = _cfg.Model,
            messages = new object[]
            {
                new { role = "system", content = req.System },
                new { role = "user", content = userContent },
            },
            temperature = _cfg.Temperature,
            stream = false,
        };
        return JsonSerializer.Serialize(payload);
    }

    private static string Trim(string? s)
    {
        string r = LlmException.Redact(s ?? "");
        return r.Length > 300 ? r.Substring(0, 300) + "…" : r;
    }
}
