using System.Text.Json;
using MFSidebar.Core.Documents;
using Xunit;

namespace MFSidebar.Core.Tests;

public class DocumentSessionLlmLayerTests
{
    private static string TempDir()
    {
        string dir = Path.Combine(Path.GetTempPath(), "mf_llm_layer_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        return dir;
    }

    private static DocumentSession SessionWithTwoLayers()
    {
        var s = new DocumentSession { DocId = "d-1", DisplayName = "doc" };
        var p = new PageRecord { PageId = "p-1", Fingerprint = "0", FingerprintValid = false, Width = 200, Height = 100, Notes = "本页需重点复核结构体系。" };
        p.Annotations.Add(new AnnotationDto
        {
            Kind = AnnoKind.Check, Layer = 0,
            Start = new PointDto(1, 2), End = new PointDto(3, 4),
        });
        p.LlmAnnotations.Add(new AnnotationDto
        {
            Kind = AnnoKind.Wave, Layer = 1,
            Start = new PointDto(5, 6), End = new PointDto(7, 8),
        });
        s.Pages.Add(p);
        return s;
    }

    [Fact]
    public void LlmAnnotations_survive_json_roundtrip()
    {
        string json = JsonSerializer.Serialize(SessionWithTwoLayers());
        var back = JsonSerializer.Deserialize<DocumentSession>(json)!;
        Assert.Single(back.Pages[0].Annotations);
        Assert.Equal(0, back.Pages[0].Annotations[0].Layer);
        Assert.Single(back.Pages[0].LlmAnnotations);
        Assert.Equal(1, back.Pages[0].LlmAnnotations[0].Layer);
        Assert.Equal(AnnoKind.Wave, back.Pages[0].LlmAnnotations[0].Kind);
    }

    [Fact]
    public void Old_sidecar_without_LlmAnnotations_deserializes_to_empty_list()
    {
        // 旧版 sidecar：Pages 里完全没有 LlmAnnotations 字段 → 初始化器兜底为空，绝不 null。
        const string old =
            "{\"SchemaVersion\":1,\"DocId\":\"d-old\",\"DisplayName\":\"old\"," +
            "\"CreatedAt\":\"2026-01-01T00:00:00.0000000+00:00\"," +
            "\"UpdatedAt\":\"2026-01-01T00:00:00.0000000+00:00\"," +
            "\"Pages\":[{\"PageId\":\"p-1\",\"Fingerprint\":\"0\",\"FingerprintValid\":false," +
            "\"Width\":100,\"Height\":100,\"Notes\":\"\",\"Annotations\":[]}]}";
        var s = JsonSerializer.Deserialize<DocumentSession>(old)!;
        Assert.NotNull(s.Pages[0].LlmAnnotations);
        Assert.Empty(s.Pages[0].LlmAnnotations);
    }

    [Fact]
    public void Export_markdown_reports_both_layers_and_AI_section()
    {
        string root = TempDir();
        string sessionDir = Path.Combine(root, "sessions", "d-1");
        string exportDir = Path.Combine(root, "out");
        var session = SessionWithTwoLayers(); // SourcePath 为 null，跳过导出守卫
        var produced = SessionExporter.Export(session, sessionDir, exportDir);
        string mdPath = produced.First(p => p.EndsWith(".md"));
        string md = File.ReadAllText(mdPath);
        Assert.Contains("- 用户层标注：1", md);
        Assert.Contains("- AI 层标注：1", md);
        Assert.Contains("### AI 层标注", md);
        Assert.Contains("### 本页备注", md);
        Assert.Contains("本页需重点复核结构体系。", md);
    }
}
