using System.Text.Json;
using MFSidebar.Core.Documents;

namespace MFSidebar.Core.Llm;

/// <summary>
/// LLM 配置的便携存储：默认 exe 同目录 llm.json（U 盘可带走），MF_LLM_CONFIG 可覆盖路径。
/// 损坏文件备份 .bak 后重建；env 密钥永不写回文件。纯 BCL，无 UseWPF 依赖。
/// </summary>
public static class LlmConfigStore
{
    private static readonly JsonSerializerOptions WriteOptions = new() { WriteIndented = true };

    /// <summary>配置文件路径：MF_LLM_CONFIG 优先，否则 exe 同目录 llm.json。</summary>
    public static string ConfigPath
    {
        get
        {
            string? env = Environment.GetEnvironmentVariable("MF_LLM_CONFIG");
            if (!string.IsNullOrWhiteSpace(env)) return env;
            return Path.Combine(AppContext.BaseDirectory, "llm.json");
        }
    }

    /// <summary>探测配置文件所在目录是否可写（U 盘写保护时给明确错误，不静默回退 C 盘）。</summary>
    public static string? ProbeWritable()
        => SessionStore.ProbeWritable(
            Path.GetDirectoryName(ConfigPath) ?? AppContext.BaseDirectory);

    public static LlmConfig Load() => LoadFrom(ConfigPath, Environment.GetEnvironmentVariable);

    public static void Save(LlmConfig cfg) => SaveTo(ConfigPath, cfg);

    /// <summary>从指定路径读取并叠加环境变量覆盖；getenv 可注入以便单测，不改进程环境。</summary>
    public static LlmConfig LoadFrom(string path, Func<string, string?>? getenv = null)
    {
        LlmConfig cfg;
        if (!File.Exists(path))
        {
            cfg = new LlmConfig();
        }
        else
        {
            try
            {
                cfg = JsonSerializer.Deserialize<LlmConfig>(File.ReadAllText(path))
                      ?? new LlmConfig();
            }
            catch (Exception ex) when (ex is JsonException or IOException or NotSupportedException)
            {
                BackupCorrupt(path);
                cfg = new LlmConfig();
            }
        }
        return ApplyEnvironment(cfg, getenv ?? Environment.GetEnvironmentVariable);
    }

    /// <summary>原子写配置；若密钥来自 env，则文件里的 ApiKey 写空串。</summary>
    public static void SaveTo(string path, LlmConfig cfg)
    {
        var copy = new LlmConfig
        {
            BaseUrl = cfg.BaseUrl,
            Model = cfg.Model,
            ApiKey = cfg.ApiKeyFromEnv ? "" : cfg.ApiKey,
            TimeoutSeconds = cfg.TimeoutSeconds,
            Temperature = cfg.Temperature,
            IncludeSnapshot = cfg.IncludeSnapshot,
        };
        string? dir = Path.GetDirectoryName(path);
        if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
        string tmp = path + ".tmp";
        File.WriteAllText(tmp, JsonSerializer.Serialize(copy, WriteOptions));
        File.Move(tmp, path, overwrite: true);
    }

    /// <summary>纯函数：把环境变量覆盖到配置上，返回同一实例。便于测试且不污染进程环境。</summary>
    public static LlmConfig ApplyEnvironment(LlmConfig cfg, Func<string, string?> getenv)
    {
        string? baseUrl = getenv("MF_LLM_BASE_URL");
        string? model = getenv("MF_LLM_MODEL");
        string? key = getenv("MF_LLM_API_KEY");
        string? timeout = getenv("MF_LLM_TIMEOUT_SECONDS");

        if (!string.IsNullOrWhiteSpace(baseUrl)) cfg.BaseUrl = baseUrl!;
        if (!string.IsNullOrWhiteSpace(model)) cfg.Model = model!;
        if (!string.IsNullOrWhiteSpace(key))
        {
            cfg.ApiKey = key!;
            cfg.ApiKeyFromEnv = true;
        }
        else
        {
            cfg.ApiKeyFromEnv = false;
        }
        if (int.TryParse(timeout, out int sec) && sec > 0) cfg.TimeoutSeconds = sec;
        return cfg;
    }

    private static void BackupCorrupt(string path)
    {
        try
        {
            File.Copy(path, path + ".bak", overwrite: true);
            File.Delete(path);
        }
        catch (IOException) { /* 备份失败仍返回默认配置，不打断用户 */ }
        catch (UnauthorizedAccessException) { /* 同上 */ }
    }
}
