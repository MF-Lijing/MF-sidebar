using Xunit;
using MFSidebar.Core.Lecture;

namespace MFSidebar.Integration.Tests;

/// <summary>
/// Phase 4 P0 全链路（纯本地、不联网、不依赖 WPF 宿主）：
/// 两层讲义列表 → HTML slide 解析 / 非 HTML 只列文件名 → 讲稿 md 切卡 → 合并去重 →
/// 计时进度 → 配置往返。验证「不解析 PPT/PDF 内容」与 U 盘便携配置。
/// </summary>
public class LectureP0ChainTests
{
    private static string NewDir()
    {
        string d = Path.Combine(Path.GetTempPath(), "mflecture-p0-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(d);
        return d;
    }

    [Fact]
    public void Full_P0_chain_produces_two_layer_cards_and_never_parses_binary()
    {
        string dir = NewDir();
        try
        {
            // 1 个 mf-lecture 风格 HTML（2 个 slide）+ 1 个 PDF + 1 个讲稿 md 提示卡
            File.WriteAllText(Path.Combine(dir, "deck.html"),
                "<!doctype html><html><body>" +
                "<section class=\"slide\" data-slide-id=\"p01\" data-title=\"开场\">" +
                "<h1 class=\"pt\">第一页</h1><p>欢迎各位</p></section>" +
                "<section class=\"slide\" data-slide-id=\"p02\" data-title=\"要点\">" +
                "第二页讲三点</section>" +
                "<script>const SPEAKER_NOTES = [\"先问好。\", \"强调结构体系。\"];</script>" +
                "</body></html>");
            File.WriteAllText(Path.Combine(dir, "slides.pdf"), "NOT-REAL-PDF-JUST-A-BINARY-STUB");
            File.WriteAllText(Path.Combine(dir, "cue-cards.md"),
                "## 术语卡\r\n\r\n框剪结构：框架+剪力墙。\r\n\r\n## 互动\r\n\r\n这里提一个问题。");

            // ① 第 1 层：白名单文件列表（PDF 与 HTML，cue-cards.md 不在白名单）
            var files = LectureDeckIndex.ListFiles(dir, "*.html;*.htm;*.pptx;*.ppt;*.pdf");
            Assert.Equal(2, files.Count);
            Assert.Contains(files, f => f.EndsWith("deck.html"));
            Assert.Contains(files, f => f.EndsWith("slides.pdf"));

            // ② 第 2 层：HTML 解析出 2 张 slide 卡；PDF 只 1 张文件卡、正文不解析
            var cards = CueCardService.Build(dir, "*.html;*.htm;*.pptx;*.ppt;*.pdf");
            Assert.Equal(3, cards.Count); // 2 slide + 1 文件卡
            var slides = cards.Where(c => c.IsHtmlSlide).ToList();
            Assert.Equal(2, slides.Count);
            Assert.Contains(slides, c => c.CardId == "deck-p01" && c.Title == "开场");
            Assert.Contains(slides, c => c.CardId == "deck-p02" && c.Title == "要点");
            Assert.Contains("欢迎", slides[0].Body); // 页级正文被解析
            var pdfCard = cards.Single(c => c.FileName == "slides.pdf");
            Assert.False(pdfCard.IsHtmlSlide);
            Assert.DoesNotContain("NOT-REAL-PDF", pdfCard.Body); // 二进制内容没被读进卡
            Assert.Contains("不解析", pdfCard.Body);

            // ③ 讲稿 md 的 ## 段切成提示卡
            var mdCards = CueCardService.LoadMarkdown(Path.Combine(dir, "cue-cards.md"));
            Assert.Equal(2, mdCards.Count);
            Assert.Equal("术语卡", mdCards[0].Title);
            Assert.Contains("框剪结构", mdCards[0].Body);

            // ④ 合并去重（同名 CardId 只保留一次）
            var merged = CueCardService.Merge(cards.Concat(mdCards).Concat(mdCards));
            Assert.Equal(cards.Count + mdCards.Count, merged.Count);

            // ⑤ 计时进度
            var timer = new LectureTimerState { TotalMinutes = 10 };
            timer.WarningAt = TimeSpan.FromMinutes(2);
            timer.Start();
            timer.Tick(TimeSpan.FromMinutes(8));
            Assert.InRange(timer.Progress, 0.79, 0.81);
            Assert.True(timer.IsWarning);
            Assert.False(timer.Expired);
            timer.Tick(TimeSpan.FromMinutes(10));
            Assert.True(timer.Expired);
            Assert.Equal(1, timer.Progress);

            // ⑥ 配置往返（落到临时文件，不碰 exe 同目录）
            string cfgPath = Path.Combine(dir, "lecture.json");
            var cfg = new LectureConfig
            {
                LectureDir = dir,
                TotalMinutes = 30,
                SpotlightRadius = 200,
                DimOpacity = 0.7,
                LaserPointSize = 8,
                FileWhitelist = "*.html;*.pdf"
            };
            LectureConfigStore.SaveTo(cfgPath, cfg);
            var loaded = LectureConfigStore.LoadFrom(cfgPath, _ => null);
            Assert.Equal(dir, loaded.LectureDir);
            Assert.Equal(30, loaded.TotalMinutes);
            Assert.True(loaded.Configured);
            Assert.Equal(0.7, loaded.DimOpacity);
        }
        finally { Directory.Delete(dir, recursive: true); }
    }

    [Fact]
    public void Html_without_slides_degrades_to_a_single_file_card_not_zero()
    {
        string dir = NewDir();
        try
        {
            string p = Path.Combine(dir, "plain.html");
            File.WriteAllText(p, "<html><body><p>普通网页，无 section slide</p></body></html>");
            var cards = LectureDeckIndex.ParseHtml(p);
            Assert.Single(cards);                 // 降级：仍出现在列表，不锁死
            Assert.False(cards[0].IsHtmlSlide);
        }
        finally { Directory.Delete(dir, recursive: true); }
    }

    [Fact]
    public void Open_file_path_guard_rejects_dotdot_escape()
    {
        string dir = NewDir();
        try
        {
            Assert.True(LectureDeckIndex.IsUnderDirectory(dir, Path.Combine(dir, "deck.html")));
            Assert.False(LectureDeckIndex.IsUnderDirectory(dir, Path.Combine(dir, "..", "secret.pdf")));
        }
        finally { Directory.Delete(dir, recursive: true); }
    }

    /// <summary>
    /// 多屏镜像链路（选项 2 的 Core 侧验证，不依赖 WPF 宿主、不启动窗口）：
    /// 主屏在右侧 (1920,0)、投影屏在左侧负坐标 (-1600,0)；光标落在投影屏中央时，
    /// 以「光标所在屏」为源算相对比例，再把同一比例投影到两块屏，挖洞始终落在各自窗口内。
    /// </summary>
    [Fact]
    public void Indicator_map_mirrors_cursor_across_projection_and_presenter()
    {
        var presenter = (Left: 0, Top: 0, Width: 1920, Height: 1080);            // 主讲屏
        var projection = (Left: -1600, Top: 0, Width: 1600, Height: 900);         // 投影屏（负坐标）
        int cx = -800, cy = 450;                                                    // 投影屏正中

        Assert.False(LectureIndicatorMap.IsInside(cx, cy, presenter));
        Assert.True(LectureIndicatorMap.IsInside(cx, cy, projection));

        var (fx, fy) = LectureIndicatorMap.Fraction(cx, cy, projection);
        Assert.InRange(fx, 0.49, 0.51);
        Assert.InRange(fy, 0.49, 0.51);

        double dip = 1.0; // 100% 缩放：物理像素 == DIP
        var onProjection = LectureIndicatorMap.FromFraction(fx, fy, projection, dip);
        Assert.InRange(onProjection.X, 799, 801);
        Assert.InRange(onProjection.Y, 449, 451);

        var onPresenter = LectureIndicatorMap.FromFraction(fx, fy, presenter, dip);
        Assert.InRange(onPresenter.X, 959, 961);   // 同比例 → 1920 宽的主屏正中
        Assert.InRange(onPresenter.Y, 539, 541);

        // 窗口边界换算含负原点，尺寸为正，保证 WPF 窗口能盖住投影屏。
        var wb = LectureIndicatorMap.WindowBounds(projection, dip);
        Assert.Equal(-1600, wb.Left);
        Assert.Equal(1600, wb.Width);
        Assert.Equal(900, wb.Height);
    }
}
