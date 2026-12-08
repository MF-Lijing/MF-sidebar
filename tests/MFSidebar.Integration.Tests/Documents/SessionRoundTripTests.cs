using System.Text;
using System.Text.Json;
using MFSidebar.Core.Documents;
using Xunit;

namespace MFSidebar.Integration.Tests;

/// <summary>
/// 端到端链路：源文件 → Start → RegisterPage → BindAndStore(DTO) → Save → Resume → Export。
/// 覆盖 DTO JSON 序列化、SessionStore 原子写、DocumentSessionService、SessionExporter 的协作。
/// </summary>
public class SessionRoundTripTests : IDisposable
{
    private readonly string _base;

    public SessionRoundTripTests()
    {
        _base = Path.Combine(Path.GetTempPath(), "mf-sidebar-it-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_base);
    }

    public void Dispose()
    {
        try { if (Directory.Exists(_base)) Directory.Delete(_base, true); } catch { }
    }

    private static byte[] Png() => new byte[] { 0x89, 0x50, 0x4E, 0x47, 9, 8, 7 };

    [Fact]
    public void Full_chain_produces_artifacts_and_never_touches_source()
    {
        string source = Path.Combine(_base, "讲义.txt");
        File.WriteAllText(source, "ORIGINAL", Encoding.UTF8);
        string hashBefore = SessionExporter.Sha256OfFile(source);

        string root = Path.Combine(_base, "sessions");
        var svc = new DocumentSessionService(new SessionStore(root));
        svc.Start(source);

        // 两页，每页写入 9 种 Kind 的标注 DTO，并登记叠加图文件
        // 两个指纹汉明距离 64（>8），确保产出两个独立页面
        ulong[] pageFps = { 0x0000UL, ulong.MaxValue };
        for (int n = 1; n <= 2; n++)
        {
            var page = svc.RegisterPage(pageFps[n - 1], true, 1920, 1080);
            string rel = $"pages/{page.PageId}-overlay.png";
            string full = Path.Combine(svc.Store.SessionDir(svc.Session!.DocId), rel);
            Directory.CreateDirectory(Path.GetDirectoryName(full)!);
            File.WriteAllBytes(full, Png());
            page.OverlayFile = rel;

            var dtos = Enum.GetValues<AnnoKind>().Select((k, i) => new AnnotationDto
            {
                Id = $"{page.PageId}-{k}",
                Kind = k,
                DocId = svc.Session.DocId,
                PageId = page.PageId,
                Text = k == AnnoKind.Text ? $"第{n}页文本批注" : null,
                Pos = new PointDto(5 * n, 10 * n),
                Start = new PointDto(1, 2),
                End = new PointDto(30, 40),
                Points = k == AnnoKind.Stroke
                    ? new List<PointDto> { new(0, 0), new(1, 1), new(2, 2) } : null,
            }).ToList();

            // 显式 JSON 往返，模拟持久化边界
            string json = JsonSerializer.Serialize(dtos);
            var back = JsonSerializer.Deserialize<List<AnnotationDto>>(json)!;
            svc.BindAndStore(page.PageId, back);
        }
        svc.Save();

        // 用全新 Service 从磁盘恢复，验证 sidecar 落盘正确
        var reopened = new DocumentSessionService(new SessionStore(root));
        var loaded = reopened.Resume(svc.Session!.DocId);
        Assert.Equal(2, loaded.Pages.Count);
        Assert.All(loaded.Pages, p => Assert.Equal(9, p.Annotations.Count));

        // 导出
        string exportDir = Path.Combine(_base, "export");
        var produced = reopened.Export(exportDir);
        Assert.Contains(produced, p => p.EndsWith(".md"));
        Assert.Contains(produced, p => p.EndsWith(".json"));
        Assert.Equal(2, produced.Count(p => p.EndsWith(".png")));

        string md = File.ReadAllText(produced.First(p => p.EndsWith(".md")));
        Assert.Contains("第1页文本批注", md);
        Assert.Contains("第2页文本批注", md);

        // 原件在整条链路后字节不变
        Assert.Equal(hashBefore, SessionExporter.Sha256OfFile(source));
        Assert.Equal("ORIGINAL", File.ReadAllText(source));
    }
}
