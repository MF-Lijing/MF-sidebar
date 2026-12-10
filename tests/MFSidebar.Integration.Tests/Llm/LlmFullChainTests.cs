using MFSidebar.Core.Documents;
using Xunit;

namespace MFSidebar.Integration.Tests;

public class LlmFullChainTests
{
    [Fact]
    public void Full_chain_persists_both_layers_and_never_touches_source()
    {
        string root = Path.Combine(Path.GetTempPath(), "mf_llm_full_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        string source = Path.Combine(root, "doc.txt");
        File.WriteAllText(source, "原始文档内容 ABC 123");
        string before = SessionExporter.Sha256OfFile(source);

        var store = new SessionStore(root);
        var svc = new DocumentSessionService(store);
        var session = svc.Start(source);
        string docId = session.DocId;
        Assert.StartsWith("d-", docId);

        var page = svc.RegisterPage(0x1234UL, false, 1920, 1080);
        string pageId = page.PageId;

        var userLayer = new List<AnnotationDto>
        {
            new() { Kind = AnnoKind.Check, Layer = 0, Start = new PointDto(10, 10), End = new PointDto(60, 60) },
            new() { Kind = AnnoKind.Text, Layer = 0, Pos = new PointDto(20, 20), Text = "人工批注" },
        };
        svc.BindAndStore(pageId, userLayer);
        page.LlmAnnotations.Add(new AnnotationDto
        {
            Kind = AnnoKind.Wave, Layer = 1,
            Start = new PointDto(30, 30), End = new PointDto(150, 60),
        });
        svc.Save();

        // 新 service 从 sidecar 恢复：两层必须物理分离
        var resumed = new DocumentSessionService(new SessionStore(root));
        resumed.Resume(docId);
        var p = resumed.GetPage(pageId);
        Assert.NotNull(p);
        Assert.Equal(2, p!.Annotations.Count);
        Assert.All(p.Annotations, a => Assert.Equal(0, a.Layer));
        Assert.Single(p.LlmAnnotations);
        Assert.All(p.LlmAnnotations, a => Assert.Equal(1, a.Layer));

        string exportDir = Path.Combine(root, "export");
        var produced = resumed.Export(exportDir);
        string md = File.ReadAllText(produced.First(f => f.EndsWith(".md")));
        Assert.Contains("- 用户层标注：2", md);
        Assert.Contains("- AI 层标注：1", md);
        Assert.Contains("### AI 层标注", md);
        Assert.Contains("人工批注", md);

        Assert.Equal(before, SessionExporter.Sha256OfFile(source));
    }
}
