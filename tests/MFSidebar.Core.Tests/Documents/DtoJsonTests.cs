using System.Text.Json;
using MFSidebar.Core.Documents;
using Xunit;

namespace MFSidebar.Core.Tests;

public class DtoJsonTests
{
    public static IEnumerable<object[]> AllKinds()
    {
        foreach (AnnoKind k in Enum.GetValues<AnnoKind>())
            yield return new object[] { k };
    }

    private static AnnotationDto Sample(AnnoKind kind) => new()
    {
        Id = "abc123",
        DocId = "d-deadbeef",
        PageId = "p-1",
        Layer = 0,
        CreatedAt = "2026-12-08T10:00:00.0000000+00:00",
        ColorArgb = unchecked((int)0xFFFF0000),
        Size = 5.5,
        Kind = kind,
        Points = new List<PointDto> { new(1.25, 2.5), new(3.75, 4.0) },
        Start = new PointDto(10, 20),
        End = new PointDto(30, 40),
        Pos = new PointDto(50, 60),
        Text = "批注文字",
        FontSize = 48,
    };

    [Theory]
    [MemberData(nameof(AllKinds))]
    public void Every_kind_roundtrips_all_fields(AnnoKind kind)
    {
        var dto = Sample(kind);
        string json = JsonSerializer.Serialize(dto);
        var back = JsonSerializer.Deserialize<AnnotationDto>(json)!;

        Assert.Equal(dto.Id, back.Id);
        Assert.Equal(dto.DocId, back.DocId);
        Assert.Equal(dto.PageId, back.PageId);
        Assert.Equal(dto.Layer, back.Layer);
        Assert.Equal(dto.CreatedAt, back.CreatedAt);
        Assert.Equal(dto.ColorArgb, back.ColorArgb);
        Assert.Equal(dto.Size, back.Size);
        Assert.Equal(kind, back.Kind);
        Assert.Equal(2, back.Points!.Count);
        Assert.Equal(3.75, back.Points[1].X);
        Assert.Equal(10, back.Start!.X);
        Assert.Equal(40, back.End!.Y);
        Assert.Equal(50, back.Pos!.X);
        Assert.Equal("批注文字", back.Text);
        Assert.Equal(48, back.FontSize);
    }

    [Fact]
    public void Kind_is_serialized_as_string()
    {
        string json = JsonSerializer.Serialize(Sample(AnnoKind.Check));
        Assert.Contains("\"Kind\":\"Check\"", json);
    }

    [Fact]
    public void DocumentSession_roundtrips_nested_pages()
    {
        var s = new DocumentSession
        {
            DocId = "d-1",
            DisplayName = "测试.pdf",
            SourcePath = "C:\\docs\\测试.pdf",
            SourceHash = "hash",
        };
        s.Pages.Add(new PageRecord
        {
            PageId = "p-1",
            Fingerprint = PageFingerprint.Hex(0xdeadbeefUL),
            FingerprintValid = true,
            Region = new RectDto(1, 2, 3, 4),
            Annotations = { Sample(AnnoKind.Wave) }
        });

        string json = JsonSerializer.Serialize(s);
        var back = JsonSerializer.Deserialize<DocumentSession>(json)!;

        Assert.Equal(1, back.SchemaVersion);
        Assert.Equal("测试.pdf", back.DisplayName);
        Assert.Single(back.Pages);
        Assert.Equal("p-1", back.Pages[0].PageId);
        Assert.Equal(3, back.Pages[0].Region!.Width);
        Assert.Single(back.Pages[0].Annotations);
        Assert.Equal(AnnoKind.Wave, back.Pages[0].Annotations[0].Kind);
    }
}
