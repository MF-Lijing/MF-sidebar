using System;
using System.IO;
using MFSidebar.Core.Lecture;
using Xunit;

namespace MFSidebar.Core.Tests;

public class LectureBrowserTests
{
    [Fact]
    public void Html_with_any_browser_installed_returns_first_candidate()
    {
        string? captured = null;
        string? exe = LectureBrowser.Resolve(@"D:\讲义\deck.html", p => { captured = p; return true; });
        Assert.NotNull(exe);
        Assert.NotNull(captured);
        Assert.Contains("msedge.exe", exe!, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Html_prefers_edge_over_chrome()
    {
        string? exe = LectureBrowser.Resolve("deck.htm", p =>
            p.EndsWith("msedge.exe", StringComparison.OrdinalIgnoreCase) ||
            p.Contains("chrome", StringComparison.OrdinalIgnoreCase));
        Assert.NotNull(exe);
        Assert.Contains("msedge.exe", exe!, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Html_falls_back_to_chrome_when_edge_missing()
    {
        string? exe = LectureBrowser.Resolve("deck.HTML", p =>
            p.Contains("chrome", StringComparison.OrdinalIgnoreCase));
        Assert.NotNull(exe);
        Assert.Contains("chrome.exe", exe!, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void No_browser_installed_returns_null()
        => Assert.Null(LectureBrowser.Resolve("deck.html", _ => false));

    [Theory]
    [InlineData("slides.pdf")]
    [InlineData("deck.pptx")]
    [InlineData("deck.ppt")]
    [InlineData("notes.md")]
    public void Non_html_returns_null_even_when_browsers_exist(string file)
        => Assert.Null(LectureBrowser.Resolve(file, _ => true));

    [Fact]
    public void Blank_or_extensionless_path_returns_null()
    {
        Assert.Null(LectureBrowser.Resolve("", _ => true));
        Assert.Null(LectureBrowser.Resolve("   ", _ => true));
        Assert.Null(LectureBrowser.Resolve("noext", _ => true));
    }

    [Fact]
    public void Real_machine_probe_never_throws_and_returns_null_or_existing_exe()
    {
        string? exe = LectureBrowser.Resolve(@"D:\讲义\deck.html");
        if (exe is not null) Assert.True(File.Exists(exe));
    }
}
