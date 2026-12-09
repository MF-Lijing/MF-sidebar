using Xunit;
using MFSidebar.Core.Lecture;

namespace MFSidebar.Core.Tests;

public class LectureDeckIndexTests
{
    private static string NewDir()
    {
        string d = Path.Combine(Path.GetTempPath(), "mflecture-idx-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(d);
        return d;
    }

    [Fact]
    public void ParseHtml_extracts_slide_id_and_title()
    {
        string d = NewDir();
        try
        {
            string p = Path.Combine(d, "deck.html");
            File.WriteAllText(p,
                "<html><body>" +
                "<section class=\"slide\" data-slide-id=\"p01\" data-title=\"开场\">" +
                "<h1 class=\"pt\">第一页</h1><p>欢迎</p></section>" +
                "<section class=\"slide\" data-slide-id=\"p02\" data-title=\"要点\">第二页</section>" +
                "</body></html>");
            var cards = LectureDeckIndex.ParseHtml(p);
            Assert.Equal(2, cards.Count);
            Assert.All(cards, c => Assert.True(c.IsHtmlSlide));
            Assert.Equal("deck-p01", cards[0].CardId);
            Assert.Equal("开场", cards[0].Title);
            Assert.Contains("欢迎", cards[0].Body);
            Assert.Equal("deck-p02", cards[1].CardId);
            Assert.Equal("要点", cards[1].Title);
            Assert.Equal("deck.html", cards[0].FileName);
        }
        finally { Directory.Delete(d, recursive: true); }
    }

    [Fact]
    public void ParseHtml_uses_speaker_notes_when_section_body_is_empty()
    {
        string d = NewDir();
        try
        {
            string p = Path.Combine(d, "deck.html");
            File.WriteAllText(p,
                "<section class=\"slide\" data-slide-id=\"p01\" data-title=\"开场\"></section>\n" +
                "<script>const SPEAKER_NOTES = [\"先问好，再点题。\", \"强调三点。\"];</script>");
            var cards = LectureDeckIndex.ParseHtml(p);
            Assert.Single(cards);
            Assert.Contains("先问好", cards[0].Body);
        }
        finally { Directory.Delete(d, recursive: true); }
    }

    [Fact]
    public void ParseHtml_with_no_sections_degrades_to_file_card()
    {
        string d = NewDir();
        try
        {
            string p = Path.Combine(d, "plain.html");
            File.WriteAllText(p, "<html><body><p>没有 section</p></body></html>");
            var cards = LectureDeckIndex.ParseHtml(p);
            Assert.Single(cards);
            Assert.False(cards[0].IsHtmlSlide);
            Assert.Equal("plain.html", cards[0].FileName);
        }
        finally { Directory.Delete(d, recursive: true); }
    }

    [Fact]
    public void ParseDeck_non_html_returns_single_file_card_without_parsing()
    {
        string d = NewDir();
        try
        {
            string p = Path.Combine(d, "slides.pptx");
            File.WriteAllText(p, "PPTX-BINARY-PLACEHOLDER");
            var cards = LectureDeckIndex.ParseDeck(p);
            Assert.Single(cards);
            Assert.False(cards[0].IsHtmlSlide);
            Assert.Equal("slides.pptx", cards[0].Title);
            Assert.Contains("不解析", cards[0].Body);
        }
        finally { Directory.Delete(d, recursive: true); }
    }

    [Fact]
    public void ListFiles_respects_whitelist_and_sorts()
    {
        string d = NewDir();
        try
        {
            File.WriteAllText(Path.Combine(d, "b.html"), "b");
            File.WriteAllText(Path.Combine(d, "a.pdf"), "a");
            File.WriteAllText(Path.Combine(d, "c.txt"), "c");
            File.WriteAllText(Path.Combine(d, "d.htm"), "d");
            var files = LectureDeckIndex.ListFiles(d, "*.html;*.htm;*.pdf");
            Assert.Equal(3, files.Count);
            Assert.All(files, f => Assert.True(LectureDeckIndex.IsUnderDirectory(d, f)));
            Assert.DoesNotContain(files, f => f.EndsWith("c.txt"));
        }
        finally { Directory.Delete(d, recursive: true); }
    }

    [Fact]
    public void ListFiles_missing_dir_returns_empty()
    {
        Assert.Empty(LectureDeckIndex.ListFiles(
            Path.Combine(Path.GetTempPath(), "no-such-" + Guid.NewGuid().ToString("N")), "*.html"));
    }

    [Fact]
    public void IsUnderDirectory_rejects_dotdot_escape()
    {
        string d = NewDir();
        try
        {
            Assert.True(LectureDeckIndex.IsUnderDirectory(d, Path.Combine(d, "ok.html")));
            Assert.False(LectureDeckIndex.IsUnderDirectory(d, Path.Combine(d, "..", "evil.html")));
        }
        finally { Directory.Delete(d, recursive: true); }
    }

    [Fact]
    public void ExtractSpeakerNotes_reads_js_string_array()
    {
        var notes = LectureDeckIndex.ExtractSpeakerNotes(
            "var SPEAKER_NOTES = [\"第一条\", '第二条', `第三条`];");
        Assert.Equal(3, notes.Count);
        Assert.Equal("第一条", notes[0]);
        Assert.Equal("第三条", notes[2]);
    }
}
