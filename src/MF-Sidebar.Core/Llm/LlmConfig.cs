using System.Text.Json.Serialization;

namespace MFSidebar.Core.Llm;

/// <summary>
/// LLM 连接配置。持久化到 exe 同目录 llm.json（随 U 盘带走），密钥不写日志/不进异常。
/// 环境变量优先级高于文件：MF_LLM_BASE_URL / MF_LLM_MODEL / MF_LLM_API_KEY / MF_LLM_TIMEOUT_SECONDS。
/// </summary>
public sealed class LlmConfig
{
    /// <summary>OpenAI 兼容基址，例如 https://api.deepseek.com 或 http://localhost:11434。</summary>
    public string BaseUrl { get; set; } = "";
    public string Model { get; set; } = "";
    public string ApiKey { get; set; } = "";
    public int TimeoutSeconds { get; set; } = 120;
    public double Temperature { get; set; } = 0.3;

    /// <summary>是否把本页屏摄图作为 image_url 一并发送（默认关，避免泄露屏幕内容/增大请求）。</summary>
    public bool IncludeSnapshot { get; set; } = false;

    /// <summary>运行时标记：密钥来自环境变量，Save 时不得写回文件。不序列化。</summary>
    [JsonIgnore]
    public bool ApiKeyFromEnv { get; set; }

    [JsonIgnore]
    public bool IsConfigured =>
        !string.IsNullOrWhiteSpace(BaseUrl) && !string.IsNullOrWhiteSpace(Model);
}
