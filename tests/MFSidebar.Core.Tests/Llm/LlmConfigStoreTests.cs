using System.Text.Json;
using MFSidebar.Core.Llm;
using Xunit;

namespace MFSidebar.Core.Tests;

public class LlmConfigStoreTests
{
    private static string TempPath()
    {
        string dir = Path.Combine(Path.GetTempPath(), "mf_llm_cfg_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        return Path.Combine(dir, "llm.json");
    }

    private static Func<string, string?> Env(params (string Key, string Value)[] items)
    {
        var map = items.ToDictionary(x => x.Key, x => x.Value);
        return k => map.TryGetValue(k, out var v) ? v : null;
    }

    [Fact]
    public void ApplyEnvironment_overrides_all_four_and_marks_key_from_env()
    {
        var cfg = new LlmConfig { BaseUrl = "https://file", Model = "m0", ApiKey = "file-key", TimeoutSeconds = 30 };
        var result = LlmConfigStore.ApplyEnvironment(cfg, Env(
            ("MF_LLM_BASE_URL", "https://env"),
            ("MF_LLM_MODEL", "m1"),
            ("MF_LLM_API_KEY", "sk-envkey12345"),
            ("MF_LLM_TIMEOUT_SECONDS", "77")));
        Assert.Same(cfg, result);
        Assert.Equal("https://env", result.BaseUrl);
        Assert.Equal("m1", result.Model);
        Assert.Equal("sk-envkey12345", result.ApiKey);
        Assert.Equal(77, result.TimeoutSeconds);
        Assert.True(result.ApiKeyFromEnv);
    }

    [Fact]
    public void ApplyEnvironment_ignores_invalid_timeout_and_clears_key_flag_when_no_env_key()
    {
        var cfg = new LlmConfig { ApiKey = "file-key", TimeoutSeconds = 30, ApiKeyFromEnv = true };
        LlmConfigStore.ApplyEnvironment(cfg, Env(("MF_LLM_TIMEOUT_SECONDS", "not-a-number")));
        Assert.Equal(30, cfg.TimeoutSeconds);
        Assert.False(cfg.ApiKeyFromEnv);
        Assert.Equal("file-key", cfg.ApiKey);
    }

    [Fact]
    public void SaveTo_LoadFrom_roundtrip_and_no_tmp_left()
    {
        string path = TempPath();
        var cfg = new LlmConfig { BaseUrl = "https://api.example.com", Model = "gpt-x", ApiKey = "sk-abcdef12345", TimeoutSeconds = 60, Temperature = 0.5, IncludeSnapshot = true };
        LlmConfigStore.SaveTo(path, cfg);
        Assert.False(File.Exists(path + ".tmp"));
        var loaded = LlmConfigStore.LoadFrom(path, Env());
        Assert.Equal("https://api.example.com", loaded.BaseUrl);
        Assert.Equal("gpt-x", loaded.Model);
        Assert.Equal("sk-abcdef12345", loaded.ApiKey);
        Assert.Equal(60, loaded.TimeoutSeconds);
        Assert.Equal(0.5, loaded.Temperature);
        Assert.True(loaded.IncludeSnapshot);
    }

    [Fact]
    public void SaveTo_never_writes_env_api_key_to_file()
    {
        string path = TempPath();
        var cfg = new LlmConfig { BaseUrl = "https://api.example.com", Model = "m", ApiKey = "sk-topsecret99999", ApiKeyFromEnv = true };
        LlmConfigStore.SaveTo(path, cfg);
        string raw = File.ReadAllText(path);
        Assert.DoesNotContain("sk-topsecret99999", raw);
        var loaded = LlmConfigStore.LoadFrom(path, Env());
        Assert.Equal("", loaded.ApiKey);
    }

    [Fact]
    public void LoadFrom_corrupt_file_is_backed_up_and_returns_default()
    {
        string path = TempPath();
        File.WriteAllText(path, "{ this is not json");
        var loaded = LlmConfigStore.LoadFrom(path, Env());
        Assert.False(loaded.IsConfigured);
        Assert.True(File.Exists(path + ".bak"));
        Assert.False(File.Exists(path));
    }

    [Fact]
    public void LoadFrom_missing_file_returns_default()
    {
        string path = Path.Combine(Path.GetTempPath(), "mf_llm_missing_" + Guid.NewGuid().ToString("N"), "llm.json");
        var loaded = LlmConfigStore.LoadFrom(path, Env());
        Assert.False(loaded.IsConfigured);
        Assert.Equal(120, loaded.TimeoutSeconds);
    }

    [Fact]
    public void ConfigPath_is_portable_and_file_is_valid_json()
    {
        string path = LlmConfigStore.ConfigPath;
        Assert.EndsWith("llm.json", path, StringComparison.OrdinalIgnoreCase);
        string dir = Path.GetDirectoryName(path)!;
        Assert.False(string.IsNullOrEmpty(dir));
        var cfg = new LlmConfig { BaseUrl = "https://api.example.com", Model = "m" };
        // 不污染真实 llm.json：只验证 SaveTo 的产物是合法 JSON。
        string temp = TempPath();
        LlmConfigStore.SaveTo(temp, cfg);
        using var doc = JsonDocument.Parse(File.ReadAllText(temp));
        Assert.Equal("https://api.example.com", doc.RootElement.GetProperty("BaseUrl").GetString());
    }
}
