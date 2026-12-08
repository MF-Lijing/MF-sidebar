using System.Text;
using MFSidebar.Core.Documents;
using Xunit;

namespace MFSidebar.Integration.Tests;

/// <summary>导出安全：路径守卫 + 跨组件恢复后原件只读。</summary>
public class ExportGuardTests : IDisposable
{
    private readonly string _base;

    public ExportGuardTests()
    {
        _base = Path.Combine(Path.GetTempPath(), "mf-sidebar-guard-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_base);
    }

    public void Dispose()
    {
        try { if (Directory.Exists(_base)) Directory.Delete(_base, true); } catch { }
    }

    [Fact]
    public void Export_refuses_to_overwrite_source_even_after_persist()
    {
        // 精确构造：DisplayName="doc" 且 exportDir=_base → md 产物恰为 _base\doc.md
        string source = Path.Combine(_base, "doc.md");
        File.WriteAllText(source, "PDF-BYTES", Encoding.UTF8);
        string before = SessionExporter.Sha256OfFile(source);

        string root = Path.Combine(_base, "sessions");
        var svc = new DocumentSessionService(new SessionStore(root));
        svc.Start(source);
        svc.Session!.DisplayName = "doc";           // md 产物 = _base\doc.md = source
        svc.Session!.SourcePath = source;
        var page = svc.RegisterPage(0xABUL, true, 800, 600);
        svc.BindAndStore(page.PageId, new[]
        {
            new AnnotationDto { Kind = AnnoKind.Text, Text = "守卫测试", Pos = new PointDto(1, 1) }
        });
        svc.Save();

        var reopened = new DocumentSessionService(new SessionStore(root));
        reopened.Resume(svc.Session!.DocId);

        Assert.Throws<InvalidOperationException>(
            () => SessionExporter.Export(reopened.Session!, reopened.Store.SessionDir(reopened.Session!.DocId), _base));

        // 原件始终未变
        Assert.Equal(before, SessionExporter.Sha256OfFile(source));
        Assert.Equal("PDF-BYTES", File.ReadAllText(source));
    }

    [Fact]
    public void Corrupt_sidecar_recovers_and_still_exports()
    {
        string root = Path.Combine(_base, "sessions");
        var store = new SessionStore(root);
        var svc = new DocumentSessionService(store);
        svc.Start(null);
        string docId = svc.Session!.DocId;
        svc.Save();

        // 人为损坏
        File.WriteAllText(store.SessionPath(docId), "BROKEN");

        var fresh = new DocumentSessionService(new SessionStore(root));
        var loaded = fresh.Resume(docId);
        Assert.NotNull(fresh.LoadWarning);
        Assert.Empty(loaded.Pages);

        // 重建后仍可正常保存/导出
        var p = fresh.RegisterPage(0x1UL, true, 100, 100);
        fresh.BindAndStore(p.PageId, new[] { new AnnotationDto { Kind = AnnoKind.Line } });
        var produced = fresh.Export(Path.Combine(_base, "export"));
        Assert.Contains(produced, x => x.EndsWith(".md"));
    }
}
