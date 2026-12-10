using System.Net;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using MFSidebar.Core.Llm;
using Xunit;

namespace MFSidebar.Core.Tests;

public class LlmClientTests
{
    private sealed class StubHandler : HttpMessageHandler
    {
        public string? Url;
        public string? Body;
        public string? Auth;
        public HttpStatusCode Status = HttpStatusCode.OK;
        public string ResponseBody = "{\"choices\":[{\"message\":{\"content\":\"OK 回答\"}}]}";
        public Exception? Throw;

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            ct.ThrowIfCancellationRequested();
            Url = request.RequestUri?.ToString();
            Auth = request.Headers.Authorization?.ToString();
            Body = request.Content is null ? null : await request.Content.ReadAsStringAsync(ct);
            if (Throw != null) throw Throw;
            return new HttpResponseMessage(Status)
            {
                Content = new StringContent(ResponseBody, Encoding.UTF8, "application/json")
            };
        }
    }

    private static LlmConfig Cfg(string key = "sk-abc12345", bool snapshot = false) => new()
    {
        BaseUrl = "https://api.example.com",
        Model = "m1",
        ApiKey = key,
        IncludeSnapshot = snapshot,
        TimeoutSeconds = 30,
        Temperature = 0.3,
    };

    private static LlmRequest Req(string user = "请总结", byte[]? png = null) => new()
    {
        System = "你是批注助手",
        User = user,
        SnapshotPng = png,
    };

    [Fact]
    public void BuildUrl_appends_v1_and_chat_completions()
    {
        Assert.Equal("https://x/v1/chat/completions", LlmClient.BuildUrl("https://x/"));
        Assert.Equal("https://x/v1/chat/completions", LlmClient.BuildUrl("https://x/v1"));
        Assert.Equal("https://x/v1/chat/completions", LlmClient.BuildUrl("https://x/v1/"));
    }

    [Fact]
    public void BuildUrl_empty_base_returns_relative_endpoint()
    {
        Assert.Equal("/v1/chat/completions", LlmClient.BuildUrl(""));
        Assert.Equal("/v1/chat/completions", LlmClient.BuildUrl(null));
    }

    [Fact]
    public async Task ChatAsync_success_sends_url_bearer_and_body()
    {
        var h = new StubHandler();
        var client = new LlmClient(Cfg(), h);
        string answer = await client.ChatAsync(Req());
        Assert.Equal("OK 回答", answer);
        Assert.Equal("https://api.example.com/v1/chat/completions", h.Url);
        Assert.Equal("Bearer sk-abc12345", h.Auth);
        Assert.NotNull(h.Body);

        using var doc = JsonDocument.Parse(h.Body!);
        var root = doc.RootElement;
        Assert.Equal("m1", root.GetProperty("model").GetString());
        Assert.False(root.GetProperty("stream").GetBoolean());
        Assert.Equal(0.3, root.GetProperty("temperature").GetDouble());
        var msgs = root.GetProperty("messages");
        Assert.Equal(2, msgs.GetArrayLength());
        Assert.Equal("system", msgs[0].GetProperty("role").GetString());
        Assert.Equal("你是批注助手", msgs[0].GetProperty("content").GetString());
        Assert.Equal("user", msgs[1].GetProperty("role").GetString());
        Assert.Equal("请总结", msgs[1].GetProperty("content").GetString());
    }

    [Fact]
    public async Task ChatAsync_no_bearer_when_key_empty()
    {
        var h = new StubHandler();
        var client = new LlmClient(Cfg(key: ""), h);
        await client.ChatAsync(Req());
        Assert.Null(h.Auth);
    }

    [Fact]
    public async Task ChatAsync_include_snapshot_builds_image_url_content()
    {
        var h = new StubHandler();
        var client = new LlmClient(Cfg(snapshot: true), h);
        await client.ChatAsync(Req(png: new byte[] { 1, 2, 3, 4 }));
        using var doc = JsonDocument.Parse(h.Body!);
        var content = doc.RootElement.GetProperty("messages")[1].GetProperty("content");
        Assert.Equal(JsonValueKind.Array, content.ValueKind);
        Assert.Equal(2, content.GetArrayLength());
        Assert.Equal("text", content[0].GetProperty("type").GetString());
        Assert.Equal("image_url", content[1].GetProperty("type").GetString());
        string url = content[1].GetProperty("image_url").GetProperty("url").GetString()!;
        Assert.StartsWith("data:image/png;base64,", url);
    }

    [Fact]
    public async Task ChatAsync_401_is_Unauthorized()
    {
        var h = new StubHandler { Status = HttpStatusCode.Unauthorized };
        var ex = await Assert.ThrowsAsync<LlmException>(() => new LlmClient(Cfg(), h).ChatAsync(Req()));
        Assert.Equal(LlmErrorKind.Unauthorized, ex.Kind);
    }

    [Fact]
    public async Task ChatAsync_429_is_RateLimited()
    {
        var h = new StubHandler { Status = (HttpStatusCode)429 };
        var ex = await Assert.ThrowsAsync<LlmException>(() => new LlmClient(Cfg(), h).ChatAsync(Req()));
        Assert.Equal(LlmErrorKind.RateLimited, ex.Kind);
    }

    [Fact]
    public async Task ChatAsync_500_is_Server_and_redacts_key()
    {
        var h = new StubHandler
        {
            Status = HttpStatusCode.InternalServerError,
            ResponseBody = "{\"error\":\"sk-testtoken12345 leaked\"}"
        };
        var ex = await Assert.ThrowsAsync<LlmException>(() => new LlmClient(Cfg(), h).ChatAsync(Req()));
        Assert.Equal(LlmErrorKind.Server, ex.Kind);
        Assert.DoesNotContain("sk-testtoken12345", ex.Message);
        Assert.Contains("sk-***", ex.Message);
    }

    [Fact]
    public async Task ChatAsync_network_failure_is_Network()
    {
        var h = new StubHandler { Throw = new HttpRequestException("connection refused") };
        var ex = await Assert.ThrowsAsync<LlmException>(() => new LlmClient(Cfg(), h).ChatAsync(Req()));
        Assert.Equal(LlmErrorKind.Network, ex.Kind);
    }

    [Fact]
    public async Task ChatAsync_handler_timeout_is_Timeout()
    {
        var h = new StubHandler { Throw = new TaskCanceledException("too slow") };
        var ex = await Assert.ThrowsAsync<LlmException>(() => new LlmClient(Cfg(), h).ChatAsync(Req()));
        Assert.Equal(LlmErrorKind.Timeout, ex.Kind);
    }

    [Fact]
    public async Task ChatAsync_cancelled_token_is_Cancelled()
    {
        var h = new StubHandler();
        using var cts = new CancellationTokenSource();
        cts.Cancel();
        var ex = await Assert.ThrowsAsync<LlmException>(() =>
            new LlmClient(Cfg(), h).ChatAsync(Req(), cts.Token));
        Assert.Equal(LlmErrorKind.Cancelled, ex.Kind);
    }

    [Fact]
    public async Task ChatAsync_unconfigured_is_NotConfigured()
    {
        var cfg = new LlmConfig(); // BaseUrl/Model 空
        var ex = await Assert.ThrowsAsync<LlmException>(() =>
            new LlmClient(cfg, new StubHandler()).ChatAsync(Req()));
        Assert.Equal(LlmErrorKind.NotConfigured, ex.Kind);
    }
}
