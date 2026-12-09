using Xunit;
using MFSidebar.Core.Lecture;

namespace MFSidebar.Core.Tests;

public class LectureConfigStoreTests
{
    private static string NewDir()
    {
        string d = Path.Combine(Path.GetTempPath(), "mflecture-cfg-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(d);
        return d;
    }

    [Fact]
    public void ApplyEnvironment_overrides_dir_and_returns_same_instance()
    {
        var cfg = new LectureConfig { LectureDir = "from-file", TotalMinutes = 30 };
        var got = LectureConfigStore.ApplyEnvironment(cfg, k =>
            k == "MF_LECTURE_DIR" ? "E:\\USB\\讲义" : null);
        Assert.Same(cfg, got);
        Assert.Equal("E:\\USB\\讲义", got.LectureDir);
        Assert.Equal(30, got.TotalMinutes); // 非 env 字段不受影响
    }

    [Fact]
    public void ApplyEnvironment_ignores_blank_and_keeps_file_value()
    {
        var cfg = new LectureConfig { LectureDir = "kept" };
        var got = LectureConfigStore.ApplyEnvironment(cfg, _ => "   ");
        Assert.Equal("kept", got.LectureDir);
    }

    [Fact]
    public void SaveTo_LoadFrom_roundtrips_all_fields_and_leaves_no_tmp()
    {
        string d = NewDir();
        try
        {
            string p = Path.Combine(d, "lecture.json");
            var cfg = new LectureConfig
            {
                LectureDir = "E:\\USB\\讲义",
                LectureUrl = "https://example.com/deck",
                TotalMinutes = 60,
                SpotlightRadius = 200,
                DimOpacity = 0.7,
                LaserPointSize = 9,
                FileWhitelist = "*.html;*.pdf"
            };
            LectureConfigStore.SaveTo(p, cfg);
            Assert.False(File.Exists(p + ".tmp"));

            var got = LectureConfigStore.LoadFrom(p, _ => null);
            Assert.Equal("E:\\USB\\讲义", got.LectureDir);
            Assert.Equal("https://example.com/deck", got.LectureUrl);
            Assert.Equal(60, got.TotalMinutes);
            Assert.Equal(200, got.SpotlightRadius);
            Assert.Equal(0.7, got.DimOpacity);
            Assert.Equal(9, got.LaserPointSize);
            Assert.Equal("*.html;*.pdf", got.FileWhitelist);
        }
        finally { Directory.Delete(d, recursive: true); }
    }

    [Fact]
    public void Missing_file_returns_defaults()
    {
        string d = NewDir();
        try
        {
            var got = LectureConfigStore.LoadFrom(Path.Combine(d, "nope.json"), _ => null);
            Assert.Equal("", got.LectureDir);
            Assert.Equal(45, got.TotalMinutes);
            Assert.False(got.Configured);
        }
        finally { Directory.Delete(d, recursive: true); }
    }

    [Fact]
    public void Corrupt_file_is_backed_up_and_defaults_rebuilt()
    {
        string d = NewDir();
        try
        {
            string p = Path.Combine(d, "lecture.json");
            File.WriteAllText(p, "{ this is not json ");
            var got = LectureConfigStore.LoadFrom(p, _ => null);
            Assert.Equal("", got.LectureDir);
            Assert.True(File.Exists(p + ".bak"));
            Assert.False(File.Exists(p));
        }
        finally { Directory.Delete(d, recursive: true); }
    }

    [Fact]
    public void ProjectionEnabled_roundtrips_and_defaults_to_off()
    {
        Assert.False(new LectureConfig().ProjectionEnabled); // 默认关闭：不占用投影屏
        string d = NewDir();
        try
        {
            string p = Path.Combine(d, "lecture.json");
            LectureConfigStore.SaveTo(p, new LectureConfig { ProjectionEnabled = true });
            var got = LectureConfigStore.LoadFrom(p, _ => null);
            Assert.True(got.ProjectionEnabled);
        }
        finally { Directory.Delete(d, recursive: true); }
    }

    [Fact]
    public void ConfigPath_is_next_to_executable_and_named_lecture_json()
    {
        string p = LectureConfigStore.ConfigPath;
        Assert.EndsWith("lecture.json", p, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("AppData", p); // U 盘便携：绝不落 C 盘用户目录
    }

    [Fact]
    public void ProbeWritable_reports_error_when_root_path_is_a_file()
    {
        string d = NewDir();
        try
        {
            string file = Path.Combine(d, "not-a-dir.txt");
            File.WriteAllText(file, "x");
            // ProbeWritable 委托 SessionStore.ProbeWritable(root)：root 是文件时建目录必失败
            string? err = MFSidebar.Core.Documents.SessionStore.ProbeWritable(file);
            Assert.False(string.IsNullOrEmpty(err));
        }
        finally { Directory.Delete(d, recursive: true); }
    }
}
