using System.Text.Json;

namespace MFSidebar.Core.Documents;

/// <summary>
/// sidecar 会话存储：每个 DocId 一个目录，内含 session.json。
/// 写用「临时文件 + File.Move(overwrite)」保证原子性；读到损坏/高版本文件时
/// 自动备份为 .bak 并返回空会话 + warning，绝不抛异常打断用户。
/// </summary>
public sealed class SessionStore
{
    private static readonly JsonSerializerOptions WriteOptions = new() { WriteIndented = true };

    private readonly string _root;

    /// <summary>
    /// 便携优先：默认放在「MF-Sidebar.exe 所在目录/sessions」，随 U 盘带走。
    /// 绝不落到 %LOCALAPPDATA%（C 盘），否则换讲台/换电脑时标注会丢。
    /// 仍可用 MF_SESSION_DIR 环境变量显式覆盖（例如只读光盘运行时指向可写目录）。
    /// </summary>
    public static string DefaultRoot
    {
        get
        {
            string? env = Environment.GetEnvironmentVariable("MF_SESSION_DIR");
            if (!string.IsNullOrWhiteSpace(env)) return env;
            return Path.Combine(AppContext.BaseDirectory, "sessions");
        }
    }

    /// <summary>探测根目录是否可写（U 盘写保护 / 只读介质时给出明确错误，不静默改写到 C 盘）。</summary>
    public static string? ProbeWritable(string root)
    {
        try
        {
            Directory.CreateDirectory(root);
            string probe = Path.Combine(root, ".writetest-" + Guid.NewGuid().ToString("N"));
            File.WriteAllText(probe, "ok");
            File.Delete(probe);
            return null;
        }
        catch (Exception ex)
        {
            return ex.Message;
        }
    }

    public SessionStore() : this(DefaultRoot) { }

    public SessionStore(string root) { _root = root; }

    public string Root => _root;

    public string SessionDir(string docId) => Path.Combine(_root, docId);

    public string SessionPath(string docId) => Path.Combine(SessionDir(docId), "session.json");

    /// <summary>读取会话；不存在→空会话、损坏/高版本→备份 .bak + 空会话 + warning。</summary>
    public DocumentSession Load(string docId, out string? warning)
    {
        warning = null;
        string path = SessionPath(docId);
        if (!File.Exists(path)) return NewEmpty(docId);

        try
        {
            string json = File.ReadAllText(path);
            var s = JsonSerializer.Deserialize<DocumentSession>(json);
            if (s is null || s.SchemaVersion > 1)
                throw new JsonException("会话格式不受支持或为空");
            if (string.IsNullOrEmpty(s.DocId)) s.DocId = docId;
            if (s.Pages is null) s.Pages = new List<PageRecord>();
            return s;
        }
        catch (Exception ex) when (ex is JsonException or IOException or NotSupportedException)
        {
            BackupCorrupt(path);
            warning = $"会话文件损坏或版本过高，已备份为 .bak 并重建：{ex.Message}";
            return NewEmpty(docId);
        }
    }

    /// <summary>原子写入会话，并刷新 UpdatedAt。</summary>
    public void Save(DocumentSession session)
    {
        string dir = SessionDir(session.DocId);
        Directory.CreateDirectory(dir);
        session.UpdatedAt = DateTimeOffset.UtcNow.ToString("O");
        string final = SessionPath(session.DocId);
        string tmp = final + ".tmp";
        File.WriteAllText(tmp, JsonSerializer.Serialize(session, WriteOptions));
        File.Move(tmp, final, overwrite: true);
    }

    /// <summary>按 UpdatedAt 倒序返回最近会话摘要（用于悬浮球「最近会话」菜单）。</summary>
    public List<SessionSummary> ListRecent(int max = 8)
    {
        var list = new List<SessionSummary>();
        if (!Directory.Exists(_root)) return list;

        foreach (string dir in Directory.EnumerateDirectories(_root))
        {
            string path = Path.Combine(dir, "session.json");
            if (!File.Exists(path)) continue;
            try
            {
                var s = JsonSerializer.Deserialize<DocumentSession>(File.ReadAllText(path));
                if (s is null || s.SchemaVersion > 1) continue;
                int annos = s.Pages?.Sum(p => p.Annotations?.Count ?? 0) ?? 0;
                list.Add(new SessionSummary
                {
                    DocId = s.DocId,
                    DisplayName = s.DisplayName,
                    PageCount = s.Pages?.Count ?? 0,
                    AnnotationCount = annos,
                    UpdatedAt = s.UpdatedAt,
                });
            }
            catch (Exception ex) when (ex is JsonException or IOException)
            {
                // 单个损坏目录不影响其它会话的列举
            }
        }
        return list.OrderByDescending(x => x.UpdatedAt, StringComparer.Ordinal)
                   .Take(max).ToList();
    }

    private static DocumentSession NewEmpty(string docId) => new()
    {
        DocId = docId,
        DisplayName = docId,
    };

    private static void BackupCorrupt(string path)
    {
        try
        {
            File.Copy(path, path + ".bak", overwrite: true);
            File.Delete(path);
        }
        catch (IOException) { /* 备份失败时仍返回空会话，不让用户卡死 */ }
        catch (UnauthorizedAccessException) { /* 同上 */ }
    }
}
