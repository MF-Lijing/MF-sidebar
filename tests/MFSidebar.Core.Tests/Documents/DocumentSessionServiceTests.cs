using System.Security.Cryptography;
using System.Text;
using MFSidebar.Core.Documents;
using Xunit;

namespace MFSidebar.Core.Tests;

public class DocumentSessionServiceTests : IDisposable
{
    private readonly string _root;
    private readonly SessionStore _store;
    private readonly DocumentSessionService _svc;

    public DocumentSessionServiceTests()
    {
        _root = Path.Combine(Path.GetTempPath(), "mf-sidebar-svc-" + Guid.NewGuid().ToString("N"));
        _store = new SessionStore(_root);
        _svc = new DocumentSessionService(_store);
    }

    public void Dispose()
    {
        try { if (Directory.Exists(_root)) Directory.Delete(_root, true); } catch { }
    }

    private static AnnotationDto Dto(string id, AnnoKind kind = AnnoKind.Check) => new()
    {
        Id = id, Kind = kind, Start = new PointDto(1, 2), End = new PointDto(30, 40)
    };

    [Fact]
    public void Start_without_path_creates_temporary_session()
    {
        var s = _svc.Start(null);
        Assert.StartsWith("t-", s.DocId);
        Assert.Null(s.SourcePath);
        Assert.Null(s.SourceHash);
        Assert.True(_svc.Active);
    }

    [Fact]
    public void Start_with_file_hashes_content_and_uses_filename()
    {
        string file = Path.Combine(_root, "讲义.txt");
        Directory.CreateDirectory(_root);
        File.WriteAllText(file, "hello", Encoding.UTF8);
        string expectedHash = Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(file))).ToLowerInvariant();

        var s = _svc.Start(file);

        Assert.StartsWith("d-" + expectedHash[..32], s.DocId);
        Assert.Equal(expectedHash, s.SourceHash);
        Assert.Equal("讲义.txt", s.DisplayName);
        Assert.Equal(Path.GetFullPath(file), s.SourcePath);
    }

    [Fact]
    public void Same_fingerprint_reuses_page_different_creates_new()
    {
        _svc.Start(null);
        var p1 = _svc.RegisterPage(0x00ffUL, true, 1920, 1080);
        var p2 = _svc.RegisterPage(0x00ffUL, true, 1920, 1080); // 完全相同
        var p3 = _svc.RegisterPage(ulong.MaxValue, true, 1920, 1080); // 距离 64 > 8

        Assert.Equal("p-1", p1.PageId);
        Assert.Equal(p1.PageId, p2.PageId);
        Assert.Equal("p-2", p3.PageId);
        Assert.Equal("p-2", _svc.CurrentPageId);
        Assert.Equal(2, _svc.Session!.Pages.Count);
    }

    [Fact]
    public void ForceNew_and_invalid_fingerprint_always_create_new_page()
    {
        _svc.Start(null);
        var a = _svc.RegisterPage(0x1234UL, false, 100, 100); // 无效指纹
        var b = _svc.RegisterPage(0x1234UL, false, 100, 100); // 无效→再新建
        var c = _svc.RegisterPage(0x1234UL, true, 100, 100, forceNew: true); // 强制

        Assert.Equal("p-1", a.PageId);
        Assert.Equal("p-2", b.PageId);
        Assert.Equal("p-3", c.PageId);
    }

    [Fact]
    public void BindAndStore_replaces_instead_of_accumulating()
    {
        _svc.Start(null);
        var p = _svc.RegisterPage(0x1UL, true, 100, 100);
        _svc.BindAndStore(p.PageId, new[] { Dto("a"), Dto("b") });
        _svc.BindAndStore(p.PageId, new[] { Dto("c") });

        var page = _svc.GetPage(p.PageId)!;
        Assert.Single(page.Annotations);
        Assert.Equal("c", page.Annotations[0].Id);
        Assert.Equal(p.PageId, page.Annotations[0].PageId);
        Assert.Equal(_svc.Session!.DocId, page.Annotations[0].DocId);
    }

    [Fact]
    public void End_persists_session_and_Resume_reloads_it()
    {
        _svc.Start(null);
        var p = _svc.RegisterPage(0x55UL, true, 800, 600);
        _svc.BindAndStore(p.PageId, new[] { Dto("x", AnnoKind.Text) });

        var summary = _svc.End();
        Assert.Equal(1, summary.PageCount);
        Assert.Equal(1, summary.AnnotationCount);

        var fresh = new DocumentSessionService(new SessionStore(_root));
        var loaded = fresh.Resume(_svc.Session!.DocId);
        Assert.Single(loaded.Pages);
        Assert.Single(loaded.Pages[0].Annotations);
        Assert.Equal("x", loaded.Pages[0].Annotations[0].Id);
        Assert.Equal("p-1", fresh.CurrentPageId);
    }

    [Fact]
    public void Methods_before_Start_throw()
        => Assert.Throws<InvalidOperationException>(() => _svc.RegisterPage(0, true, 1, 1));
}
