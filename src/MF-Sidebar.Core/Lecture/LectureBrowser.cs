using System;
using System.Collections.Generic;
using System.IO;

namespace MFSidebar.Core.Lecture;

/// <summary>
/// 解析「打开讲义」应使用的浏览器。纯 BCL、绝不启动进程（进程由宿主负责），便于单测。
///
/// 背景：Windows 上 .html 常仍关联到已退役的 Internet Explorer（htmlfile），
/// 直接 Process.Start(UseShellExecute=true) 会走该陈旧关联，出现「点了没反应」。
/// 因此仅对 HTML/HTM 优先探测已安装的现代浏览器（Edge / Chrome / Firefox），
/// 由宿主显式启动该 exe 并把文件路径作参数，绕开文件关联；
/// 非 HTML（PPT/PDF）返回 null，仍交系统默认程序（PowerPoint / 阅读器）。
/// 工具不内嵌浏览器、不渲染讲义（审阅决议 m0739）。
/// </summary>
public static class LectureBrowser
{
    // 候选浏览器（按优先级）。Edge 为 Win10/11 自带，优先；路径用固定根目录回退，保证列表非空。
    private static readonly string[] Candidates = BuildCandidates();

    /// <summary>
    /// 返回用于打开该讲义的现代浏览器 exe 绝对路径；非 HTML 或未探测到浏览器时返回 null。
    /// </summary>
    /// <param name="filePath">讲义文件（完整或相对路径均可，仅按扩展名判断类型）。</param>
    /// <param name="exists">可注入的「文件是否存在」判定，供单测模拟各浏览器安装情况；缺省为 File.Exists。</param>
    public static string? Resolve(string filePath, Func<string, bool>? exists = null)
    {
        if (string.IsNullOrWhiteSpace(filePath)) return null;
        string ext;
        try { ext = Path.GetExtension(filePath); }
        catch (Exception) { return null; }
        bool isHtml = ext.Equals(".html", StringComparison.OrdinalIgnoreCase)
                   || ext.Equals(".htm", StringComparison.OrdinalIgnoreCase);
        if (!isHtml) return null; // PPT/PDF 等：交系统默认程序，不用浏览器接管

        var probe = exists ?? File.Exists;
        foreach (var exe in Candidates)
        {
            if (probe(exe)) return exe;
        }
        return null; // 没找到现代浏览器 → 宿主回退到系统关联（缺失仅提示，不锁死）
    }

    private static string[] BuildCandidates()
    {
        string pf = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
        if (string.IsNullOrEmpty(pf)) pf = @"C:\Program Files";
        string pf86 = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86);
        if (string.IsNullOrEmpty(pf86)) pf86 = @"C:\Program Files (x86)";
        string local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        if (string.IsNullOrEmpty(local))
            local = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "AppData", "Local");

        var list = new List<string>
        {
            // Edge（x86 安装目录最常见，也有 x64）
            Path.Combine(pf86, "Microsoft", "Edge", "Application", "msedge.exe"),
            Path.Combine(pf, "Microsoft", "Edge", "Application", "msedge.exe"),
            // Chrome
            Path.Combine(pf, "Google", "Chrome", "Application", "chrome.exe"),
            Path.Combine(pf86, "Google", "Chrome", "Application", "chrome.exe"),
            Path.Combine(local, "Google", "Chrome", "Application", "chrome.exe"),
            // Firefox
            Path.Combine(pf, "Mozilla Firefox", "firefox.exe"),
            Path.Combine(pf86, "Mozilla Firefox", "firefox.exe")
        };
        return list.ToArray();
    }
}
