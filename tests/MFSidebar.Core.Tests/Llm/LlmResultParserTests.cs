using MFSidebar.Core.Documents;
using MFSidebar.Core.Llm;
using Xunit;

namespace MFSidebar.Core.Tests;

public class LlmResultParserTests
{
    private const int Purple = unchecked((int)0xFFA855F7);

    [Fact]
    public void ExtractContent_reads_choices_message_content()
    {
        const string body = "{\"choices\":[{\"message\":{\"content\":\"你好\"}}]}";
        Assert.Equal("你好", LlmResultParser.ExtractContent(body));
    }

    [Fact]
    public void ExtractContent_supports_first_text_and_top_level_content()
    {
        Assert.Equal("hi", LlmResultParser.ExtractContent("{\"choices\":[{\"text\":\"hi\"}]}"));
        Assert.Equal("yo", LlmResultParser.ExtractContent("{\"content\":\"yo\"}"));
    }

    [Fact]
    public void ExtractContent_missing_content_throws_Parse()
    {
        var ex = Assert.Throws<LlmException>(() =>
            LlmResultParser.ExtractContent("{\"choices\":[{\"message\":{}}]}"));
        Assert.Equal(LlmErrorKind.Parse, ex.Kind);
    }

    [Fact]
    public void ExtractContent_empty_body_throws_Parse()
    {
        var ex = Assert.Throws<LlmException>(() => LlmResultParser.ExtractContent("   "));
        Assert.Equal(LlmErrorKind.Parse, ex.Kind);
    }

    [Fact]
    public void ParseAnnotations_handles_fenced_json_with_surrounding_prose()
    {
        const string content = "这是模型给的结果：\n```json\n" +
            "[{\"kind\":\"Check\",\"start\":{\"x\":10,\"y\":20},\"end\":{\"x\":30,\"y\":40}}," +
            "{\"type\":\"Wave\",\"x1\":50,\"y1\":60,\"x2\":70,\"y2\":80}]\n" +
            "```\n以上请查收。";
        var list = LlmResultParser.ParseAnnotations(content, 1920, 1080);
        Assert.Equal(2, list.Count);
        Assert.Equal(AnnoKind.Check, list[0].Kind);
        Assert.Equal(10, list[0].Start!.X);
        Assert.Equal(40, list[0].End!.Y);
        Assert.Equal(AnnoKind.Wave, list[1].Kind);
        Assert.Equal(50, list[1].Start!.X);
        Assert.Equal(80, list[1].End!.Y);
    }

    [Fact]
    public void ParseAnnotations_bare_array_forces_llm_layer_and_purple()
    {
        var list = LlmResultParser.ParseAnnotations(
            "[{\"Kind\":\"RECT\",\"Start\":{\"X\":1,\"Y\":2},\"End\":{\"X\":3,\"Y\":4},\"Size\":5}]",
            100, 200);
        Assert.Single(list);
        var a = list[0];
        Assert.Equal(AnnoKind.Rect, a.Kind);
        Assert.Equal(1, a.Layer);
        Assert.Equal(Purple, a.ColorArgb);
        Assert.Equal(5, a.Size);
        Assert.False(string.IsNullOrEmpty(a.Id));
        Assert.False(string.IsNullOrEmpty(a.CreatedAt));
    }

    [Fact]
    public void ParseAnnotations_drops_unknown_kinds()
    {
        var list = LlmResultParser.ParseAnnotations(
            "[{\"kind\":\"UFO\",\"start\":{\"x\":1,\"y\":1},\"end\":{\"x\":2,\"y\":2}}," +
            "{\"kind\":\"Line\",\"start\":{\"x\":3,\"y\":3},\"end\":{\"x\":4,\"y\":4}}]",
            100, 100);
        Assert.Single(list);
        Assert.Equal(AnnoKind.Line, list[0].Kind);
    }

    [Fact]
    public void ParseAnnotations_clamps_coordinates_into_canvas()
    {
        var list = LlmResultParser.ParseAnnotations(
            "[{\"kind\":\"Check\",\"start\":{\"x\":-5,\"y\":99999},\"end\":{\"x\":9999,\"y\":-3}}]",
            100, 50);
        Assert.Single(list);
        Assert.Equal(0, list[0].Start!.X);
        Assert.Equal(50, list[0].Start!.Y);
        Assert.Equal(100, list[0].End!.X);
        Assert.Equal(0, list[0].End!.Y);
    }

    [Fact]
    public void ParseAnnotations_stroke_points_and_text_pos()
    {
        var list = LlmResultParser.ParseAnnotations(
            "[{\"kind\":\"Stroke\",\"points\":[{\"x\":1,\"y\":2},{\"x\":300,\"y\":400}]}," +
            "{\"kind\":\"Text\",\"pos\":{\"x\":5,\"y\":6},\"text\":\"批注\",\"fontSize\":24}]",
            100, 50);
        Assert.Equal(2, list.Count);
        Assert.Equal(2, list[0].Points!.Count);
        Assert.Equal(100, list[0].Points![1].X); // 300 被夹取到 100
        Assert.Equal(50, list[0].Points![1].Y);  // 400 被夹取到 50
        Assert.Equal(5, list[1].Pos!.X);
        Assert.Equal("批注", list[1].Text);
        Assert.Equal(24, list[1].FontSize);
    }

    [Fact]
    public void ParseAnnotations_invalid_content_returns_empty()
    {
        Assert.Empty(LlmResultParser.ParseAnnotations("模型说：没有标注", 100, 100));
        Assert.Empty(LlmResultParser.ParseAnnotations(null, 100, 100));
    }

    [Fact]
    public void ParseKeyPoints_strips_bullets_and_numbering()
    {
        var points = LlmResultParser.ParseKeyPoints(
            "- 第一点\n* 第二点\n• 第三点\n1. 第四点\n2) 第五点\n\n3、第六点");
        Assert.Equal(6, points.Count);
        Assert.Equal("第一点", points[0]);
        Assert.Equal("第四点", points[3]);
        Assert.Equal("第六点", points[5]);
    }
}
