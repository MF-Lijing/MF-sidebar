namespace MFSidebar.Core.Documents;

/// <summary>
/// 一份文档/临时会话的完整持久化状态。序列化为 sidecar session.json。
/// 时间统一用 ISO8601 字符串（DateTimeOffset.ToString("O")），避免时区/文化差异。
/// </summary>
public sealed class DocumentSession
{
    public int SchemaVersion { get; set; } = 1;
    public string DocId { get; set; } = "";
    public string DisplayName { get; set; } = "";
    public string? SourcePath { get; set; }
    public string? SourceHash { get; set; }
    public string CreatedAt { get; set; } = DateTimeOffset.UtcNow.ToString("O");
    public string UpdatedAt { get; set; } = DateTimeOffset.UtcNow.ToString("O");
    public List<PageRecord> Pages { get; set; } = new();
}

/// <summary>一页的指纹、页区、底图/叠加图文件名、可编辑备注与该页标注。</summary>
public sealed class PageRecord
{
    public string PageId { get; set; } = "";
    public string Fingerprint { get; set; } = "";
    public bool FingerprintValid { get; set; }
    public int Width { get; set; }
    public int Height { get; set; }
    public RectDto? Region { get; set; }
    public string? SnapshotFile { get; set; }
    public string? OverlayFile { get; set; }

    /// <summary>本页备注：讲稿/批注文字，可在会话面板里直接编辑，随 sidecar 一起保存到 U 盘。</summary>
    public string Notes { get; set; } = "";

    public List<AnnotationDto> Annotations { get; set; } = new();

    /// <summary>
    /// LLM 生成层标注（Layer=1）。与用户层 Annotations 物理隔离，便于「清除 AI 层」
    /// 与导出分列。旧 sidecar 无此字段时反序列化为 new()（SchemaVersion 保持 1 兼容）。
    /// </summary>
    public List<AnnotationDto> LlmAnnotations { get; set; } = new();
}

/// <summary>最近会话菜单项 / 面板摘要用的轻量视图。</summary>
public sealed class SessionSummary
{
    public string DocId { get; set; } = "";
    public string DisplayName { get; set; } = "";
    public int PageCount { get; set; }
    public int AnnotationCount { get; set; }
    public string UpdatedAt { get; set; } = "";

    public string Label => $"{DisplayName}（{PageCount} 页 / {AnnotationCount} 标注）";
}
