namespace MFSidebar.Core.Llm;

/// <summary>一次 chat/completions 请求的输入。默认只带文字；屏摄图为可选部件。</summary>
public sealed class LlmRequest
{
    public string System { get; set; } = "";
    public string User { get; set; } = "";

    /// <summary>本页屏摄 PNG 字节；仅当 LlmConfig.IncludeSnapshot=true 时才编入 image_url。</summary>
    public byte[]? SnapshotPng { get; set; }
}
