using System.Text.Json;
using MFSidebar.Core.Documents;
using Xunit;

namespace MFSidebar.Core.Tests;

public class SessionExporterTests : IDisposable
{
    private readonly string _base;
    private readonly string _sessionDir;
    private readonly string _exportDir;

    public SessionExporterTests()
    {
        _base = Path.Combine(Path.GetTempPath(), "mf-sidebar-exp-" + Guid.NewGuid().ToString("N"));
        _sessionDir = Path.Combine(_base, "session");
        _exportDir = Path.Combine(_base, "export");
        Directory.CreateDirectory(_sessionDir);
        Directory.CreateDirectory(_exportDir);
    }

    public void Dispose()
    {
        try { if (Directory.Exists(_base)) Directory.Delete(_base, true); } catch { }
    }

    private static byte[] Png() => new byte[] { 0x89, 0x50, 0x4E, 0x47, 1, 2, 3 };

    private DocumentSession Sample()
    {
        var s = new DocumentSession { DocId = "d-1", DisplayName = "讲义", SourcePath = "C:\\docs\\讲义.pdf" };
        foreach (int n in new[] { 1, 2 })
        {
            string rel = $"pages/p-{n}-overlay.png";
            string full = Path.Combine(_sessionDir, rel);
            Directory.CreateDirectory(Path.GetDirectoryName(full)!);
            File.WriteAllBytes(full, Png());
            s.Pages.Add(new PageRecord
            {
                PageId = $"p-{n}",
                Fingerprint = PageFingerprint.Hex(0x1111UL * (ulong)n),
                FingerprintValid = true,
                OverlayFile = rel,
                Annotations =
                {
                    new AnnotationDto { Kind = AnnoKind.Text, Text = $"第{n}页批注", Pos = new PointDto(10, 20) },
                    new AnnotationDto { Kind = AnnoKind.Check, Start = new PointDto(1, 2), End = new PointDto(30, 40) },
                }
            });
        }
        return s;
    }

    [Fact]
    public void Export_generates_md_json_and_per_page_png()
    {
        var produced = SessionExporter.Export(Sample(), _sessionDir, _exportDir);

        Assert.Equal(4, produced.Count); // md + json + 2 png
        Assert.True(File.Exists(Path.Combine(_exportDir, "讲义.md")));
        Assert.True(File.Exists(Path.Combine(_exportDir, "讲义.json")));
        Assert.True(File.Exists(Path.Combine(_exportDir, "讲义-p1.png")));
        Assert.True(File.Exists(Path.Combine(_exportDir, "讲义-p2.png")));

        string md = File.ReadAllText(Path.Combine(_exportDir, "讲义.md"));
        Assert.Contains("第1页批注", md);
        Assert.Contains("第2页批注", md);
        Assert.Contains("Check", md);

        var back = JsonSerializer.Deserialize<DocumentSession>(
            File.ReadAllText(Path.Combine(_exportDir, "讲义.json")))!;
        Assert.Equal(2, back.Pages.Count);
    }

    [Fact]
    public void Export_includes_page_notes_in_markdown()
    {
        var s = Sample();
        s.Pages[0].Notes = "本页讲稿：\n先讲招标范围。";

        SessionExporter.Export(s, _sessionDir, _exportDir);

        string md = File.ReadAllText(Path.Combine(_exportDir, "讲义.md"));
        Assert.Contains("### 本页备注", md);
        Assert.Contains("本页讲稿：", md);
        Assert.Contains("先讲招标范围。", md);
    }

    [Fact]
    public void Export_refuses_when_output_equals_source_path()
    {
        var s = Sample();
        s.SourcePath = Path.Combine(_exportDir, "讲义.md"); // 恰好等于 md 产物
        Assert.Throws<InvalidOperationException>(
            () => SessionExporter.Export(s, _sessionDir, _exportDir));
    }

    [Fact]
    public void Source_file_hash_is_unchanged_by_export()
    {
        string source = Path.Combine(_base, "source.pdf");
        File.WriteAllText(source, "ORIGINAL PDF CONTENT abc");
        var s = Sample();
        s.SourcePath = source;

        string before = SessionExporter.Sha256OfFile(source);
        SessionExporter.Export(s, _sessionDir, _exportDir);
        string after = SessionExporter.Sha256OfFile(source);

        Assert.Equal(before, after);
        Assert.Equal("ORIGINAL PDF CONTENT abc", File.ReadAllText(source));
    }

    [Fact]
    public void Pages_without_overlay_are_skipped_not_failed()
    {
        var s = Sample();
        s.Pages[0].OverlayFile = null;
        s.Pages[0].SnapshotFile = null;

        var produced = SessionExporter.Export(s, _sessionDir, _exportDir);

        Assert.Equal(3, produced.Count); // md + json + 仅第 2 页 png
        Assert.False(File.Exists(Path.Combine(_exportDir, "讲义-p1.png")));
    }
}
