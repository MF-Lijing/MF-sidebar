using System.Text.RegularExpressions;

namespace MFSidebar.Core.Llm;

public enum LlmErrorKind
{
    NotConfigured,
    Network,
    Unauthorized,
    RateLimited,
    Server,
    Parse,
    Timeout,
    Cancelled,
}

/// <summary>LLM 相关错误；message 一律经 Redact 剔除 sk- 令牌，绝不把密钥带进日志/UI。</summary>
public sealed class LlmException : Exception
{
    public LlmErrorKind Kind { get; }

    public LlmException(LlmErrorKind kind, string message) : base(Redact(message))
        => Kind = kind;

    public static string Redact(string? s) => string.IsNullOrEmpty(s)
        ? s ?? ""
        : Regex.Replace(s, "sk-[A-Za-z0-9_\\-]{4,}", "sk-***");
}
