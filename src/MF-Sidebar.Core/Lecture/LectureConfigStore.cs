using System.Text.Json;
using MFSidebar.Core.Documents;

namespace MFSidebar.Core.Lecture;

/// <summary>
/// lecture.json 便携存储（仿 LlmConfigStore）。env MF_LECTURE_CONFIG 覆盖路径、
/// MF_LECTURE_DIR 覆盖目录；损坏备份 .bak 后重建；原子写 tmp→Move；绝不写注册表。
/// </summary>
public static class LectureConfigStore
{
    private static readonly JsonSerializerOptions WriteOptions = new() { WriteIndented = true };

    public static string ConfigPath =>
        Environment.GetEnvironmentVariable("MF_LECTURE_CONFIG") is { Length: > 0 } p
            ? p
            : Path.Combine(AppContext.BaseDirectory, "lecture.json");

    public static string? ProbeWritable() =>
        SessionStore.ProbeWritable(Path.GetDirectoryName(ConfigPath) ?? AppContext.BaseDirectory);

    public static LectureConfig Load() => LoadFrom(ConfigPath, Environment.GetEnvironmentVariable);
    public static void Save(LectureConfig cfg) => SaveTo(ConfigPath, cfg);

    public static LectureConfig LoadFrom(string path, Func<string, string?>? getenv = null)
    {
        LectureConfig cfg;
        if (!File.Exists(path))
        {
            cfg = new LectureConfig();
        }
        else
        {
            try
            {
                cfg = JsonSerializer.Deserialize<LectureConfig>(File.ReadAllText(path)) ?? new LectureConfig();
            }
            catch (Exception ex) when (ex is JsonException or IOException or NotSupportedException or UnauthorizedAccessException)
            {
                try { File.Copy(path, path + ".bak", overwrite: true); File.Delete(path); }
                catch (Exception) { /* 备份失败不阻断，按默认重建 */ }
                cfg = new LectureConfig();
            }
        }
        return ApplyEnvironment(cfg, getenv ?? Environment.GetEnvironmentVariable);
    }

    public static void SaveTo(string path, LectureConfig cfg)
    {
        string? dir = Path.GetDirectoryName(path);
        if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
        string tmp = path + ".tmp";
        File.WriteAllText(tmp, JsonSerializer.Serialize(cfg, WriteOptions));
        File.Move(tmp, path, overwrite: true);
    }

    /// <summary>纯函数：MF_LECTURE_DIR 非空时覆盖目录；返回同一实例，便于测试注入假 env。</summary>
    public static LectureConfig ApplyEnvironment(LectureConfig cfg, Func<string, string?> getenv)
    {
        string? d = getenv("MF_LECTURE_DIR");
        if (!string.IsNullOrWhiteSpace(d)) cfg.LectureDir = d!;
        return cfg;
    }
}
