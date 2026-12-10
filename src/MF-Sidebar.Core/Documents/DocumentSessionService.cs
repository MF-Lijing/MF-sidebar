using System.Security.Cryptography;

namespace MFSidebar.Core.Documents;

/// <summary>
/// 文档会话编排：开始/恢复会话、按页指纹登记页面、绑定标注、保存、结束、导出。
/// CurrentPageId 只在内存中，不写入 sidecar（spec §5）。
/// </summary>
public sealed class DocumentSessionService
{
    private readonly SessionStore _store;
    private DocumentSession? _session;

    public DocumentSessionService() : this(new SessionStore()) { }

    public DocumentSessionService(SessionStore store) { _store = store; }

    public SessionStore Store => _store;

    public DocumentSession? Session => _session;

    public bool Active => _session is not null;

    /// <summary>当前页 ID（仅内存，重开会话默认落在最后一页）。</summary>
    public string? CurrentPageId { get; private set; }

    /// <summary>Load 产生的告警（损坏备份 / 高版本），供 UI 提示。</summary>
    public string? LoadWarning { get; private set; }

    /// <summary>开始会话：有源文件→DocId=d-+SHA256 前 32；无源文件→t-+Unix 秒。已存在则续写。</summary>
    public DocumentSession Start(string? path)
    {
        string docId, display, hash, src;
        if (!string.IsNullOrWhiteSpace(path) && File.Exists(path))
        {
            byte[] bytes = File.ReadAllBytes(path);
            string full = Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();
            docId = "d-" + full[..32];
            display = Path.GetFileName(path);
            hash = full;
            src = Path.GetFullPath(path);
        }
        else
        {
            docId = "t-" + DateTimeOffset.UtcNow.ToUnixTimeSeconds();
            display = "临时会话";
            hash = "";
            src = "";
        }
        return Open(docId, display, string.IsNullOrEmpty(src) ? null : src,
                    string.IsNullOrEmpty(hash) ? null : hash);
    }

    /// <summary>按 DocId 恢复最近会话（悬浮球「最近会话」菜单调用）。</summary>
    public DocumentSession Resume(string docId) => Open(docId, null, null, null);

    private DocumentSession Open(string docId, string? display, string? src, string? hash)
    {
        bool existed = File.Exists(_store.SessionPath(docId));
        var s = _store.Load(docId, out string? warning);
        LoadWarning = warning;
        s.DocId = docId;
        if (display is not null) s.DisplayName = display;
        if (src is not null) s.SourcePath = src;
        if (hash is not null) s.SourceHash = hash;
        if (!existed) s.CreatedAt = DateTimeOffset.UtcNow.ToString("O");
        _session = s;
        CurrentPageId = s.Pages.Count > 0 ? s.Pages[^1].PageId : null;
        return s;
    }

    /// <summary>
    /// 登记一帧：指纹有效且汉明距离 ≤ Threshold 则复用旧页；否则（含 forceNew / 无效指纹）新建页。
    /// 返回命中的 PageRecord，并把 CurrentPageId 指向它。
    /// </summary>
    public PageRecord RegisterPage(ulong fingerprint, bool valid, int width, int height,
                                   bool forceNew = false, string? snapshotFile = null)
    {
        EnsureActive();
        if (!forceNew && valid)
        {
            foreach (var p in _session!.Pages)
            {
                if (!p.FingerprintValid) continue;
                if (!PageFingerprint.TryParse(p.Fingerprint, out ulong existing)) continue;
                if (PageFingerprint.Hamming(existing, fingerprint) <= PageFingerprint.Threshold)
                {
                    CurrentPageId = p.PageId;
                    return p;
                }
            }
        }

        int n = 1;
        while (_session!.Pages.Any(p => p.PageId == "p-" + n)) n++;
        var page = new PageRecord
        {
            PageId = "p-" + n,
            Fingerprint = PageFingerprint.Hex(fingerprint),
            FingerprintValid = valid,
            Width = width,
            Height = height,
            SnapshotFile = snapshotFile,
        };
        _session.Pages.Add(page);
        CurrentPageId = page.PageId;
        return page;
    }

    public PageRecord? GetPage(string pageId)
        => _session?.Pages.FirstOrDefault(p => p.PageId == pageId);

    /// <summary>用当前画布 DTO 全量替换该页标注（二次绑定不累加）。</summary>
    public void BindAndStore(string pageId, IEnumerable<AnnotationDto> dtos)
    {
        EnsureActive();
        var page = GetPage(pageId) ?? throw new InvalidOperationException($"未知页：{pageId}");
        page.Annotations = dtos.Select(d =>
        {
            d.DocId = _session!.DocId;
            d.PageId = pageId;
            return d;
        }).ToList();
    }

    public void Save()
    {
        EnsureActive();
        _store.Save(_session!);
    }

    /// <summary>结束会话：强制落盘并返回摘要；不清空内存以便面板显示结果。</summary>
    public SessionSummary End()
    {
        EnsureActive();
        Save();
        return Summary();
    }

    public List<string> Export(string exportDir)
    {
        EnsureActive();
        return SessionExporter.Export(_session!, _store.SessionDir(_session!.DocId), exportDir);
    }

    public SessionSummary Summary() => new()
    {
        DocId = _session?.DocId ?? "",
        DisplayName = _session?.DisplayName ?? "",
        PageCount = _session?.Pages.Count ?? 0,
        AnnotationCount = _session?.Pages.Sum(p => p.Annotations?.Count ?? 0) ?? 0,
        UpdatedAt = _session?.UpdatedAt ?? "",
    };

    private void EnsureActive()
    {
        if (_session is null)
            throw new InvalidOperationException("尚未开始文档会话");
    }
}
