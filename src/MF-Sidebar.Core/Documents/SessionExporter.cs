using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace MFSidebar.Core.Documents;

/// <summary>
/// 批注导出：清单 md + 会话 json + 每页叠加 PNG（纯文件复制，不渲染、不改原件）。
/// 核心不变量：任何输出路径都不得等于源文件路径；导出过程绝不写回 SourcePath。
/// </summary>
public static class SessionExporter
{
    private static readonly JsonSerializerOptions WriteOptions = new() { WriteIndented = true };

    /// <summary>
    /// 导出到 exportDir，返回实际生成的产物全路径列表。
    /// sessionDir 为 sidecar 目录（PageRecord 的相对图片文件名相对它解析）。
    /// </summary>
    public static List<string> Export(DocumentSession session, string sessionDir, string exportDir)
    {
        Directory.CreateDirectory(exportDir);
        string safe = Sanitize(session.DisplayName);
        if (string.IsNullOrWhiteSpace(safe)) safe = session.DocId;

        string mdPath = Path.GetFullPath(Path.Combine(exportDir, safe + ".md"));
        string jsonPath = Path.GetFullPath(Path.Combine(exportDir, safe + ".json"));

        var pngPaths = new List<(int n, string dest)>();
        for (int i = 0; i < session.Pages.Count; i++)
        {
            string dest = Path.GetFullPath(Path.Combine(exportDir, $"{safe}-p{i + 1}.png"));
            pngPaths.Add((i, dest));
        }

        // 守卫：任一产物命中源文件即拒绝，防止覆盖原件（spec §9）。
        if (!string.IsNullOrEmpty(session.SourcePath))
        {
            string source = Path.GetFullPath(session.SourcePath);
            var outputs = new List<string> { mdPath, jsonPath };
            outputs.AddRange(pngPaths.Select(p => p.dest));
            foreach (string outPath in outputs)
                if (string.Equals(outPath, source, StringComparison.OrdinalIgnoreCase))
                    throw new InvalidOperationException(
                        $"导出路径与源文件相同，已拒绝以防覆盖原件：{source}");
        }

        var produced = new List<string>();

        File.WriteAllText(mdPath, BuildMarkdown(session), Encoding.UTF8);
        produced.Add(mdPath);

        File.WriteAllText(jsonPath, JsonSerializer.Serialize(session, WriteOptions), Encoding.UTF8);
        produced.Add(jsonPath);

        foreach (var (i, dest) in pngPaths)
        {
            var page = session.Pages[i];
            string? src = FirstExisting(sessionDir, page.OverlayFile, page.SnapshotFile);
            if (src is null) continue; // 该页尚未渲染叠加图，跳过而不失败
            File.Copy(src, dest, overwrite: true);
            produced.Add(dest);
        }

        return produced;
    }

    /// <summary>供测试/调用方核对原件未被改动的 SHA256（十六进制小写）。</summary>
    public static string Sha256OfFile(string path)
        => Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(path))).ToLowerInvariant();

    private static string? FirstExisting(string sessionDir, params string?[] candidates)
    {
        foreach (string? c in candidates)
        {
            if (string.IsNullOrWhiteSpace(c)) continue;
            string full = Path.IsPathRooted(c) ? c : Path.Combine(sessionDir, c);
            if (File.Exists(full)) return full;
        }
        return null;
    }

    private static string BuildMarkdown(DocumentSession s)
    {
        var sb = new StringBuilder();
        sb.AppendLine($"# 批注清单：{s.DisplayName}");
        sb.AppendLine();
        sb.AppendLine($"- 文档：`{s.SourcePath ?? "（临时会话，无源文件）"}`");
        sb.AppendLine($"- 会话 ID：`{s.DocId}`");
        sb.AppendLine($"- 页数：{s.Pages.Count}");
        sb.AppendLine($"- 用户层标注：{s.Pages.Sum(p => p.Annotations?.Count ?? 0)}");
        sb.AppendLine($"- AI 层标注：{s.Pages.Sum(p => p.LlmAnnotations?.Count ?? 0)}");
        sb.AppendLine($"- 导出时间：{DateTimeOffset.UtcNow:O}");
        sb.AppendLine();

        for (int i = 0; i < s.Pages.Count; i++)
        {
            var page = s.Pages[i];
            var annos = page.Annotations ?? new List<AnnotationDto>();
            sb.AppendLine($"## 第 {i + 1} 页（{page.PageId}）");
            sb.AppendLine();
            sb.AppendLine($"指纹：`{page.Fingerprint}`（有效：{page.FingerprintValid}），标注 {annos.Count} 条");
            sb.AppendLine();
            sb.AppendLine("| # | 类型 | 颜色 | 粗细 | 几何 | 文字 |");
            sb.AppendLine("|---|------|------|------|------|------|");
            for (int j = 0; j < annos.Count; j++)
                sb.AppendLine($"| {j + 1} | {annos[j].Kind} | #{ArgbHex(annos[j].ColorArgb)} | {annos[j].Size} | {Describe(annos[j])} | {Esc(annos[j].Text)} |");
            sb.AppendLine();

            var texts = annos.Where(a => a.Kind == AnnoKind.Text && !string.IsNullOrWhiteSpace(a.Text)).ToList();
            if (texts.Count > 0)
            {
                sb.AppendLine("### 文字批注全文");
                sb.AppendLine();
                foreach (var t in texts) sb.AppendLine($"> {t.Text!.Replace("\n", "\n> ")}");
                sb.AppendLine();
            }

            // AI 层标注（LLM 生成，Layer=1）：与用户层分列展示，避免混淆来源。
            var llm = page.LlmAnnotations ?? new List<AnnotationDto>();
            if (llm.Count > 0)
            {
                sb.AppendLine("### AI 层标注");
                sb.AppendLine();
                sb.AppendLine("| # | 类型 | 颜色 | 粗细 | 几何 | 文字 |");
                sb.AppendLine("|---|------|------|------|------|------|");
                for (int j = 0; j < llm.Count; j++)
                    sb.AppendLine($"| {j + 1} | {llm[j].Kind} | #{ArgbHex(llm[j].ColorArgb)} | {llm[j].Size} | {Describe(llm[j])} | {Esc(llm[j].Text)} |");
                sb.AppendLine();
            }

            // 本页备注（会话面板里直接编写的内容），逐行原样保留。
            if (!string.IsNullOrWhiteSpace(page.Notes))
            {
                sb.AppendLine("### 本页备注");
                sb.AppendLine();
                sb.AppendLine(page.Notes);
                sb.AppendLine();
            }
        }
        return sb.ToString();
    }

    private static string ArgbHex(int argb) => unchecked((uint)argb).ToString("X8");

    private static string Describe(AnnotationDto a) => a.Kind switch
    {
        AnnoKind.Stroke => a.Points is { Count: > 0 }
            ? $"笔迹 {a.Points.Count} 点，起 ({a.Points[0].X:F0},{a.Points[0].Y:F0})" : "空笔迹",
        AnnoKind.Text => $"位置 ({a.Pos?.X:F0},{a.Pos?.Y:F0})，字号 {a.FontSize:F0}",
        _ => $"({a.Start?.X:F0},{a.Start?.Y:F0}) → ({a.End?.X:F0},{a.End?.Y:F0})",
    };

    private static string Esc(string? t) => string.IsNullOrEmpty(t)
        ? "" : t.Replace("|", "\\|").Replace("\r", " ").Replace("\n", " ");

    private static string Sanitize(string name)
    {
        foreach (char c in Path.GetInvalidFileNameChars())
            name = name.Replace(c, '_');
        return name.Trim();
    }
}
