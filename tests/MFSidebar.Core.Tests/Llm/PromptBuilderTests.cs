using MFSidebar.Core.Documents;
using MFSidebar.Core.Llm;
using Xunit;

namespace MFSidebar.Core.Tests;

public class PromptBuilderTests
{
    private static AnnotationDto Dto(AnnoKind kind) => new()
    {
        Kind = kind,
        Start = new PointDto(10, 20),
        End = new PointDto(110, 120),
        Pos = new PointDto(5, 6),
        Text = "重点：此处需复核",
        Points = new List<PointDto> { new(1, 2), new(3, 4) },
        FontSize = 36,
    };

    [Theory]
    [InlineData(AnnoKind.Stroke)]
    [InlineData(AnnoKind.Arrow)]
    [InlineData(AnnoKind.Rect)]
    [InlineData(AnnoKind.Circle)]
    [InlineData(AnnoKind.Line)]
    [InlineData(AnnoKind.Check)]
    [InlineData(AnnoKind.Cross)]
    [InlineData(AnnoKind.Wave)]
    [InlineData(AnnoKind.Text)]
    public void Describe_covers_all_nine_kinds(AnnoKind kind)
    {
        string s = PromptBuilder.Describe(Dto(kind));
        Assert.False(string.IsNullOrWhiteSpace(s));
        Assert.StartsWith("[", s);
    }

    [Fact]
    public void Describe_includes_full_text_content()
    {
        Assert.Contains("重点：此处需复核", PromptBuilder.Describe(Dto(AnnoKind.Text)));
    }

    [Fact]
    public void Describe_includes_shape_coordinates()
    {
        string s = PromptBuilder.Describe(Dto(AnnoKind.Check));
        Assert.Contains("10", s);
        Assert.Contains("110", s);
    }

    private static readonly List<AnnotationDto> AnnoList = new()
    {
        Dto(AnnoKind.Check), Dto(AnnoKind.Text), Dto(AnnoKind.Wave),
    };

    [Fact]
    public void All_five_pipelines_have_non_empty_system_and_user()
    {
        var (s1, u1) = PromptBuilder.BuildSemantic(AnnoList, "备注甲");
        var (s2, u2) = PromptBuilder.BuildQa(AnnoList, "备注甲", "这段代码什么意思？");
        var (s3, u3) = PromptBuilder.BuildGrading(AnnoList, "备注甲");
        var (s4, u4) = PromptBuilder.BuildAnnotationGeneration("在标题下画波浪线", 1920, 1080);
        var (s5, u5) = PromptBuilder.BuildKeyPoints(AnnoList, "备注甲", "第三讲：结构体系");

        foreach (var (s, u) in new[] { (s1, u1), (s2, u2), (s3, u3), (s4, u4), (s5, u5) })
        {
            Assert.False(string.IsNullOrWhiteSpace(s));
            Assert.False(string.IsNullOrWhiteSpace(u));
        }
        Assert.Contains("备注甲", u1);
        Assert.Contains("这段代码什么意思？", u2);
        Assert.Contains("1920", u4);
        Assert.Contains("1080", u4);
        Assert.Contains("在标题下画波浪线", u4);
        Assert.Contains("第三讲：结构体系", u5);
    }

    [Fact]
    public void Compose_literalizes_annotations_and_notes()
    {
        var (_, u) = PromptBuilder.BuildSemantic(AnnoList, "");
        Assert.Contains("本页共有 3 条用户标注", u);
        Assert.Contains("重点：此处需复核", u); // Text 全文进入 user
        Assert.Contains("（无）", u);
    }
}
