using System.Text.RegularExpressions;

namespace MFSidebar.Core.Lecture;

/// <summary>
/// 讲义索引（Core 纯 BCL）。两层列表：
/// 第 1 层 = 讲义文件（白名单列举），第 2 层 = HTML deck 的 slide 提示卡。
/// 只有 mf-lecture 风格 HTML 用正则解析页级内容；PPTX/PDF 只列文件名、不解析内容
/// （审阅决议：工具不内嵌渲染、不接管阅读器、不引 WebView/Office 依赖）。
/// </summary>
public static class LectureDeckIndex
{
    private static readonly Regex SectionRx = new(
        @"<section\b(?<attrs>[^>]*)>(?<body>.*?)</section>",
        RegexOptions.IgnoreCase | RegexOptions.Singleline | RegexOptions.Compiled);

    private static readonly Regex SlideIdRx = new(
        @"data-slide-id\s*=\s*""(?<v>[^""]+)""",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);

    private static readonly Regex TitleRx = new(
        @"data-title\s*=\s*""(?<v>[^""]+)""",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);

    private static readonly Regex ClassRx = new(
        @"class\s*=\s*""(?<v>[^""]+)""",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);

    private static readonly Regex TagRx = new(@"<[^>]+>", RegexOptions.Compiled);

    private static readonly Regex SpeakerNotesRx = new(
        @"(?:const|var|let)\s+SPEAKER_NOTES\s*=\s*\[(?<inner>.*?)\]\s*;",
        RegexOptions.IgnoreCase | RegexOptions.Singleline | RegexOptions.Compiled);

    private static readonly Regex JsStringRx = new(
        @"(?<q>[""'`])(?<v>.*?)\k<q>", RegexOptions.Singleline | RegexOptions.Compiled);

    /// <summary>列举目录下匹配白名单的文件；拒绝越出目录的路径，绝不扫描全盘。</summary>
    public static List<string> ListFiles(string dir, string whitelist)
    {
        var files = new List<string>();
        if (string.IsNullOrWhiteSpace(dir) || !Directory.Exists(dir)) return files;

        string root;
        try { root = Path.GetFullPath(dir); }
        catch (Exception) { return files; }

        var patterns = (whitelist ?? "").Split(';',
            StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

        foreach (var raw in patterns)
        {
            string pat = raw.Trim();
            if (pat.Length == 0) continue;
            try
            {
                foreach (string f in Directory.EnumerateFiles(root, pat, SearchOption.TopDirectoryOnly))
                {
                    if (IsUnderDirectory(root, f) &&
                        !files.Contains(f, StringComparer.OrdinalIgnoreCase))
                        files.Add(f);
                }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
            {
                // 单个坏模式/不可达目录不阻断整体列表（U 盘现场允许局部降级）。
            }
        }
        files.Sort(StringComparer.OrdinalIgnoreCase);
        return files;
    }

    /// <summary>路径守卫：filePath 必须严格位于 dir 之下，拒绝 .. 逃逸。</summary>
    public static bool IsUnderDirectory(string dir, string filePath)
    {
        if (string.IsNullOrWhiteSpace(dir)) return false;
        string root;
        string full;
        try { root = Path.GetFullPath(dir); full = Path.GetFullPath(filePath); }
        catch (Exception) { return false; }
        string prefix = root.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)
                        + Path.DirectorySeparatorChar;
        return full.StartsWith(prefix, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>按扩展名分派：HTML/HTM 解析 slide，其余仅生成一张文件卡。</summary>
    public static List<CueCard> ParseDeck(string path)
    {
        string ext = Path.GetExtension(path);
        if (ext.Equals(".html", StringComparison.OrdinalIgnoreCase) ||
            ext.Equals(".htm", StringComparison.OrdinalIgnoreCase))
            return ParseHtml(path);
        return new List<CueCard> { FileCard(path) };
    }

    /// <summary>
    /// 解析 mf-lecture HTML deck：
    /// &lt;section class="slide" data-slide-id="pNN" data-title="..."&gt; → 页级提示卡。
    /// 属性顺序、是否带 slide class 均容错；解析不出 slide 时降级为一张文件卡，保证讲义不消失。
    /// </summary>
    public static List<CueCard> ParseHtml(string path)
    {
        var cards = new List<CueCard>();
        if (!File.Exists(path)) return cards;

        string html;
        try { html = File.ReadAllText(path); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        { return new List<CueCard> { FileCard(path) }; }

        string file = Path.GetFileName(path);
        string stem = Path.GetFileNameWithoutExtension(path);
        var notes = ExtractSpeakerNotes(html);
        int n = 0;

        foreach (Match m in SectionRx.Matches(html))
        {
            string attrs = m.Groups["attrs"].Value;
            var id = SlideIdRx.Match(attrs);
            var cls = ClassRx.Match(attrs);
            bool isSlide = cls.Success && cls.Groups["v"].Value
                .Split(' ', StringSplitOptions.RemoveEmptyEntries)
                .Any(c => string.Equals(c.Trim(), "slide", StringComparison.OrdinalIgnoreCase));

            // 旧模板 <section id="sN"> 无 class 但可能有 data-slide-id；两者都无则跳过。
            if (!isSlide && !id.Success) continue;

            string slideId = id.Success ? id.Groups["v"].Value.Trim() : $"p{n + 1:00}";
            var title = TitleRx.Match(attrs);
            string text = PlainText(m.Groups["body"].Value);
            if (string.IsNullOrWhiteSpace(text) && n < notes.Count) text = notes[n];

            cards.Add(new CueCard
            {
                CardId = $"{stem}-{slideId}",
                Title = title.Success && !string.IsNullOrWhiteSpace(title.Groups["v"].Value)
                    ? title.Groups["v"].Value.Trim()
                    : slideId,
                Body = text,
                FileName = file,
                IsHtmlSlide = true
            });
            n++;
        }

        if (cards.Count == 0) cards.Add(FileCard(path));
        return cards;
    }

    /// <summary>非 HTML 讲义（PPTX/PPT/PDF）：只登记文件名，正文提示交系统程序打开。</summary>
    public static CueCard FileCard(string path)
    {
        string file = Path.GetFileName(path);
        return new CueCard
        {
            CardId = $"file-{file}",
            Title = file,
            Body = "（该文件由系统默认程序打开；工具不解析其内容，仅登记到讲义列表。）",
            FileName = file,
            IsHtmlSlide = false
        };
    }

    /// <summary>读取 const SPEAKER_NOTES = [ ... ]; 里的字符串备注（按页序补充提示卡正文）。</summary>
    public static List<string> ExtractSpeakerNotes(string html)
    {
        var list = new List<string>();
        if (string.IsNullOrEmpty(html)) return list;
        var m = SpeakerNotesRx.Match(html);
        if (!m.Success) return list;
        foreach (Match s in JsStringRx.Matches(m.Groups["inner"].Value))
        {
            string v = s.Groups["v"].Value.Trim();
            if (v.Length > 0) list.Add(v);
        }
        return list;
    }

    private static string PlainText(string html)
    {
        string s = TagRx.Replace(html, " ");
        s = System.Net.WebUtility.HtmlDecode(s);
        s = Regex.Replace(s, @"\s+", " ").Trim();
        return s.Length > 500 ? s[..500] + "…" : s;
    }
}
