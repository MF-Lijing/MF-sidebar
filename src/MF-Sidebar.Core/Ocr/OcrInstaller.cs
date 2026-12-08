using System.IO.Compression;
using System.Security.Cryptography;

namespace MFSidebar.Core.Ocr;

/// <summary>
/// sniplite OCR 模型安装器。sniplite 只识别宿主 exe 旁边的 ocr/ 目录，
/// 首次使用时从项目 Release 下载官方 zip，按 sniplite 自带 SHA-256 校验后安装。
/// </summary>
public static class OcrInstaller
{
    private const string DownloadUrl =
        "https://gh-proxy.com/https://github.com/MrTangLuyao/sniplite/releases/download/ocr-2/sniplite_ocr.zip";
    private const int ZipBytes = 11985367;

    private sealed record OcrPart(string Name, int Size, string Sha256);

    // 与 sniplite/src/ocr_get.c 的 kParts[] 完全一致。
    private static readonly OcrPart[] Parts =
    {
        new("PP-OCRv6_det_tiny.onnx", 1829618,
            "f42c0fbd294d95eac1a550e131b277dac97462c8025fa4b6c3cec1b7894bd3d5"),
        new("PP-OCRv6_rec_tiny.onnx", 4489813,
            "e16e242de5937ad92609223f19bc2aff3727ee40b095f996907c24749bad251b"),
        new("onnxruntime.dll", 16783672,
            "efa14dc0f3e8d6e4fc7ce0b9b5aa70d6e27deec908af05c1fa9a37270f57460b"),
        new("vcruntime140.dll", 178616,
            "d1f4225df2cd877dbf130d5668a021dce3f94118455ff5ec952061c30afc9ce7"),
        new("vcruntime140_1.dll", 50112,
            "a7146c08f89fe5b04541ab507cdb59ff7b44534d4ba3c668a426c6450a03434e"),
        new("msvcp140_1.dll", 35768,
            "206c931bf90fdad8816de3b5e2ef80b2bcaa9406c89ecc05fe6fddffe251e982"),
        new("msvcp140.dll", 643512,
            "7c26614e1d733892c2deac7e245ce115504b1d80592dd0a01b08e3e5a55f89ca"),
    };

    private static readonly string[] Notes =
    {
        "NOTICE.txt",
        "LICENSE-onnxruntime.txt",
        "LICENSE-PaddleOCR.txt",
        "ThirdPartyNotices-onnxruntime.txt",
    };

    /// <summary>OCR 模型目录：宿主 exe 旁的 ocr/（ocr_dir() 用 GetModuleFileNameW(NULL) 取此目录）。</summary>
    public static string OcrDirectory => Path.Combine(AppContext.BaseDirectory, "ocr");

    /// <summary>七个二进制部件都存在且 SHA-256 匹配时才视为已安装。</summary>
    public static bool IsInstalled()
    {
        foreach (var part in Parts)
        {
            if (!VerifyFile(Path.Combine(OcrDirectory, part.Name), part))
                return false;
        }
        return true;
    }

    /// <summary>下载、校验并安装 OCR 模型。已安装时直接返回；失败抛出带明确原因的异常。</summary>
    public static void EnsureInstalled()
    {
        if (IsInstalled()) return;

        string tempRoot = Path.Combine(Path.GetTempPath(), "mf-sidebar-ocr-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(tempRoot);
        try
        {
            string zipPath = Path.Combine(tempRoot, "sniplite_ocr.zip");
            Download(zipPath);

            using var archive = ZipFile.OpenRead(zipPath);
            var staged = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (var part in Parts)
            {
                var entry = archive.Entries.FirstOrDefault(e =>
                    !string.IsNullOrEmpty(e.Name) &&
                    string.Equals(e.Name, part.Name, StringComparison.OrdinalIgnoreCase));
                if (entry == null)
                    throw new IOException($"OCR 压缩包缺少 {part.Name}");

                string outPath = Path.Combine(tempRoot, part.Name);
                entry.ExtractToFile(outPath, overwrite: true);
                if (!VerifyFile(outPath, part))
                    throw new IOException($"{part.Name} 校验失败（下载不完整或文件被篡改）");
                staged[part.Name] = outPath;
            }

            Directory.CreateDirectory(OcrDirectory);
            foreach (var part in Parts)
                File.Copy(staged[part.Name], Path.Combine(OcrDirectory, part.Name), overwrite: true);

            // 许可证/说明文件不影响识别，能装上就装，缺失不报错。
            foreach (var note in Notes)
            {
                var entry = archive.Entries.FirstOrDefault(e =>
                    !string.IsNullOrEmpty(e.Name) &&
                    string.Equals(e.Name, note, StringComparison.OrdinalIgnoreCase));
                if (entry != null)
                    entry.ExtractToFile(Path.Combine(OcrDirectory, note), overwrite: true);
            }
        }
        finally
        {
            try { Directory.Delete(tempRoot, recursive: true); } catch { }
        }
    }

    private static void Download(string zipPath)
    {
        using var client = new HttpClient { Timeout = TimeSpan.FromMinutes(5) };
        using var response = client.GetAsync(DownloadUrl, HttpCompletionOption.ResponseHeadersRead)
            .GetAwaiter().GetResult();
        response.EnsureSuccessStatusCode();
        using var fs = File.Create(zipPath);
        response.Content.CopyToAsync(fs).GetAwaiter().GetResult();
        fs.Flush();

        var length = new FileInfo(zipPath).Length;
        if (length != ZipBytes)
            throw new IOException($"OCR 压缩包大小异常：期望 {ZipBytes} 字节，实际 {length} 字节");
    }

    private static bool VerifyFile(string path, OcrPart part)
    {
        try
        {
            var fi = new FileInfo(path);
            if (!fi.Exists || fi.Length != part.Size)
                return false;
            using var stream = File.OpenRead(path);
            string actual = Convert.ToHexString(SHA256.HashData(stream)).ToLowerInvariant();
            return string.Equals(actual, part.Sha256, StringComparison.OrdinalIgnoreCase);
        }
        catch
        {
            return false;
        }
    }
}
