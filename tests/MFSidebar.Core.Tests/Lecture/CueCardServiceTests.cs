using Xunit;
using MFSidebar.Core.Lecture;

namespace MFSidebar.Core.Tests;

public class CueCardServiceTests
{
    private static string NewDir()
    {
        string d = Path.Combine(Path.GetTempPath(), "mflecture-svc-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(d);
        return d;
    }

    [Fact]
    public void LoadMarkdown_splits_h2_into_cards()
    {
        string d = NewDir();
        try
        {
            string p = Path.Combine(d, "讲稿.md");
            File.WriteAllText(p, "# 标题\r\n\r\n## 开场\r\n先问好\r\n## 要点\r\n讲三点\r\n## 收尾\r\n谢谢");
            var cards = CueCardService.LoadMarkdown(p);
            Assert.Equal(3, cards.Count);
            Assert.Equal("开场", cards[0].Title);
            Assert.Contains("先问好", cards[0].Body);
            Assert.Equal("要点", cards[1].Title);
            Assert.Equal("收尾", cards[2].Title);
            Assert.Contains("谢谢", cards[2].Body);
            Assert.All(cards, c => Assert.StartsWith("md-讲稿-", c.CardId));
        }
        finally { Directory.Delete(d, recursive: true); }
    }

    [Fact]
    public void LoadMarkdown_without_h2_returns_single_card()
    {
        string d = NewDir();
        try
        {
            string p = Path.Combine(d, "note.md");
            File.WriteAllText(p, "纯文本一段，没有二级标题。");
            var cards = CueCardService.LoadMarkdown(p);
            Assert.Single(cards);
            Assert.Contains("纯文本一段", cards[0].Body);
        }
        finally { Directory.Delete(d, recursive: true); }
    }

    [Fact]
    public void LoadMarkdown_missing_file_returns_empty()
    {
        var cards = CueCardService.LoadMarkdown(Path.Combine(Path.GetTempPath(), "no-such-" + Guid.NewGuid().ToString("N") + ".md"));
        Assert.Empty(cards);
    }

    [Fact]
    public void FromNotes_wraps_page_notes_into_a_card()
    {
        var c = CueCardService.FromNotes("p-3", "这里要强调结构体系。");
        Assert.Equal("notes-p-3", c.CardId);
        Assert.Contains("p-3", c.Title);
        Assert.Equal("这里要强调结构体系。", c.Body);
        Assert.Equal("", c.FileName);
    }

    [Fact]
    public void Merge_dedupes_by_cardid_and_keeps_first()
    {
        var input = new[]
        {
            new CueCard { CardId = "a", Title = "第一" },
            new CueCard { CardId = "b", Title = "第二" },
            new CueCard { CardId = "a", Title = "重复" },
            new CueCard { CardId = "", Title = "空 id" },
        };
        var merged = CueCardService.Merge(input);
        Assert.Equal(3, merged.Count);
        Assert.Equal("第一", merged[0].Title);
        Assert.Equal("第二", merged[1].Title);
        Assert.StartsWith("card-", merged[2].CardId);
    }

    [Fact]
    public void Build_over_directory_returns_slide_cards_plus_file_card()
    {
        string d = NewDir();
        try
        {
            File.WriteAllText(Path.Combine(d, "deck.html"),
                "<section class=\"slide\" data-slide-id=\"p01\" data-title=\"开场\">第一页</section>" +
                "<section class=\"slide\" data-slide-id=\"p02\" data-title=\"要点\">第二页</section>");
            File.WriteAllText(Path.Combine(d, "slides.pdf"), "fake");
            File.WriteAllText(Path.Combine(d, "ignore.txt"), "no");

            var cards = CueCardService.Build(d, "*.html;*.pdf");
            Assert.Equal(3, cards.Count); // 2 slide + 1 文件卡；txt 被白名单排除
            Assert.Equal(2, cards.Count(c => c.IsHtmlSlide));
            Assert.Single(cards, c => c.FileName == "slides.pdf");
        }
        finally { Directory.Delete(d, recursive: true); }
    }
}
