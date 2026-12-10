using System.Text.Json;
using MFSidebar.Core.Documents;
using Xunit;

namespace MFSidebar.Core.Tests;

public class SessionStoreTests : IDisposable
{
    private readonly string _root;
    private readonly SessionStore _store;

    public SessionStoreTests()
    {
        _root = Path.Combine(Path.GetTempPath(), "mf-sidebar-test-" + Guid.NewGuid().ToString("N"));
        _store = new SessionStore(_root);
    }

    public void Dispose()
    {
        try { if (Directory.Exists(_root)) Directory.Delete(_root, true); } catch { }
    }

    private static DocumentSession Sample(string docId) => new()
    {
        DocId = docId,
        DisplayName = "讲义.pdf",
        SourcePath = "C:\\docs\\讲义.pdf",
        SourceHash = "abc",
        CreatedAt = "2026-12-08T09:00:00.0000000+00:00",
        UpdatedAt = "2026-12-08T09:00:00.0000000+00:00",
        Pages = { new PageRecord { PageId = "p-1" } }
    };

    [Fact]
    public void Save_then_Load_roundtrips_and_refreshes_updated_at()
    {
        var s = Sample("d-1");
        _store.Save(s);

        var back = _store.Load("d-1", out string? warning);

        Assert.Null(warning);
        Assert.Equal("d-1", back.DocId);
        Assert.Equal("讲义.pdf", back.DisplayName);
        Assert.Single(back.Pages);
        Assert.Equal("p-1", back.Pages[0].PageId);
        Assert.NotEqual("2026-12-08T09:00:00.0000000+00:00", back.UpdatedAt);
    }

    [Fact]
    public void Missing_file_returns_empty_session_without_warning()
    {
        var s = _store.Load("d-missing", out string? warning);
        Assert.Null(warning);
        Assert.Equal("d-missing", s.DocId);
        Assert.Empty(s.Pages);
    }

    [Fact]
    public void Corrupt_json_is_backed_up_and_rebuilt()
    {
        string dir = _store.SessionDir("d-bad");
        Directory.CreateDirectory(dir);
        string path = _store.SessionPath("d-bad");
        File.WriteAllText(path, "{ this is not json ");

        var s = _store.Load("d-bad", out string? warning);

        Assert.NotNull(warning);
        Assert.Equal("d-bad", s.DocId);
        Assert.Empty(s.Pages);
        Assert.True(File.Exists(path + ".bak"));
        Assert.False(File.Exists(path)); // 损坏原件已移走，下次 Load 直接返回空
    }

    [Fact]
    public void Future_schema_is_treated_as_corrupt()
    {
        string dir = _store.SessionDir("d-future");
        Directory.CreateDirectory(dir);
        var s = Sample("d-future");
        s.SchemaVersion = 99;
        File.WriteAllText(_store.SessionPath("d-future"), JsonSerializer.Serialize(s));

        var back = _store.Load("d-future", out string? warning);

        Assert.NotNull(warning);
        Assert.Empty(back.Pages);
        Assert.True(File.Exists(_store.SessionPath("d-future") + ".bak"));
    }

    [Fact]
    public void Atomic_write_leaves_no_tmp_file()
    {
        _store.Save(Sample("d-atomic"));
        Assert.False(File.Exists(_store.SessionPath("d-atomic") + ".tmp"));
        Assert.True(File.Exists(_store.SessionPath("d-atomic")));
    }

    [Fact]
    public void DefaultRoot_is_portable_next_to_executable_not_C_drive()
    {
        string? saved = Environment.GetEnvironmentVariable("MF_SESSION_DIR");
        try
        {
            Environment.SetEnvironmentVariable("MF_SESSION_DIR", null);
            string root = Path.GetFullPath(SessionStore.DefaultRoot);
            string expected = Path.GetFullPath(Path.Combine(
                Path.GetFullPath(AppContext.BaseDirectory), "sessions"));
            Assert.Equal(expected, root);
            // 必须不再依赖 %LOCALAPPDATA%
            string local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            Assert.False(root.StartsWith(Path.GetFullPath(local), StringComparison.OrdinalIgnoreCase));
        }
        finally
        {
            Environment.SetEnvironmentVariable("MF_SESSION_DIR", saved);
        }
    }

    [Fact]
    public void Page_notes_survive_save_load_roundtrip()
    {
        var s = Sample("d-notes");
        s.Pages[0].Notes = "第一页讲稿：\n先讲招标范围，再讲评分办法。";

        _store.Save(s);
        var back = _store.Load("d-notes", out string? warning);

        Assert.Null(warning);
        Assert.Equal("第一页讲稿：\n先讲招标范围，再讲评分办法。", back.Pages[0].Notes);
    }

    [Fact]
    public void ProbeWritable_reports_error_when_root_is_a_file()
    {
        Directory.CreateDirectory(_root);
        string file = Path.Combine(_root, "not-a-dir.txt");
        File.WriteAllText(file, "x");

        Assert.NotNull(SessionStore.ProbeWritable(file)); // 不可写 → 返回错误信息
        Assert.Null(SessionStore.ProbeWritable(_root));    // 正常目录 → null
    }

    [Fact]
    public void ListRecent_is_sorted_and_capped()
    {
        foreach (var (id, stamp) in new[]
                 {
                     ("d-a", "2026-12-08T08:00:00.0000000+00:00"),
                     ("d-b", "2026-12-08T10:00:00.0000000+00:00"),
                     ("d-c", "2026-12-08T09:00:00.0000000+00:00"),
                 })
        {
            var s = Sample(id);
            s.UpdatedAt = stamp;
            string dir = _store.SessionDir(id);
            Directory.CreateDirectory(dir);
            File.WriteAllText(_store.SessionPath(id), JsonSerializer.Serialize(s));
        }

        var all = _store.ListRecent();
        Assert.Equal(3, all.Count);
        Assert.Equal("d-b", all[0].DocId);
        Assert.Equal("d-c", all[1].DocId);
        Assert.Equal(2, _store.ListRecent(2).Count);
    }
}
