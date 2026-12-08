using System.Windows.Media;
using MFSidebar.Core.Documents;
using MFSidebar.Drawing;

namespace MFSidebar.Documents;

/// <summary>
/// WPF Annotation ⇄ 纯数据 AnnotationDto 的双向映射。
/// 只有宿主工程引用 WPF；Core 测试项目不引用本文件。
/// </summary>
public static class AnnotationMapper
{
    public static int ToArgb(Color c) => (c.A << 24) | (c.R << 16) | (c.G << 8) | c.B;

    public static Color FromArgb(int argb) => Color.FromArgb(
        (byte)(argb >> 24), (byte)(argb >> 16), (byte)(argb >> 8), (byte)argb);

    private static PointDto P(System.Windows.Point p) => new(p.X, p.Y);

    public static AnnotationDto ToDto(Annotation a)
    {
        var dto = new AnnotationDto
        {
            Id = a.Id,
            DocId = a.DocId ?? "",
            PageId = a.PageId ?? "",
            Layer = a.Layer,
            CreatedAt = a.CreatedAt.ToString("O"),
            ColorArgb = ToArgb(a.Color),
            Size = a.Size,
        };

        switch (a)
        {
            case StrokeAnnotation s:
                dto.Kind = AnnoKind.Stroke;
                dto.Points = s.Points.ConvertAll(P);
                break;
            case TextAnnotation t:
                dto.Kind = AnnoKind.Text;
                dto.Pos = P(t.Pos);
                dto.Text = t.Text;
                dto.FontSize = t.FontSize;
                break;
            case ArrowAnnotation x: SetShape(dto, AnnoKind.Arrow, x); break;
            case RectAnnotation x: SetShape(dto, AnnoKind.Rect, x); break;
            case CircleAnnotation x: SetShape(dto, AnnoKind.Circle, x); break;
            case LineAnnotation x: SetShape(dto, AnnoKind.Line, x); break;
            case CheckAnnotation x: SetShape(dto, AnnoKind.Check, x); break;
            case CrossAnnotation x: SetShape(dto, AnnoKind.Cross, x); break;
            case WaveAnnotation x: SetShape(dto, AnnoKind.Wave, x); break;
            default:
                throw new NotSupportedException($"未支持的标注类型：{a.GetType().Name}");
        }
        return dto;
    }

    private static void SetShape(AnnotationDto dto, AnnoKind kind, ShapeAnnotation s)
    {
        dto.Kind = kind;
        dto.Start = P(s.Start);
        dto.End = P(s.End);
    }

    /// <summary>从 DTO 还原 WPF 标注（恢复会话时把标注放回画布）。</summary>
    public static Annotation? FromDto(AnnotationDto d)
    {
        Annotation a;
        switch (d.Kind)
        {
            case AnnoKind.Stroke:
                var stroke = new StrokeAnnotation();
                if (d.Points is not null)
                    foreach (var p in d.Points) stroke.Points.Add(new System.Windows.Point(p.X, p.Y));
                a = stroke;
                break;
            case AnnoKind.Text:
                a = new TextAnnotation
                {
                    Pos = d.Pos is null ? default : new System.Windows.Point(d.Pos.X, d.Pos.Y),
                    Text = d.Text ?? "",
                    FontSize = d.FontSize,
                };
                break;
            case AnnoKind.Arrow: a = Shape<ArrowAnnotation>(d); break;
            case AnnoKind.Rect: a = Shape<RectAnnotation>(d); break;
            case AnnoKind.Circle: a = Shape<CircleAnnotation>(d); break;
            case AnnoKind.Line: a = Shape<LineAnnotation>(d); break;
            case AnnoKind.Check: a = Shape<CheckAnnotation>(d); break;
            case AnnoKind.Cross: a = Shape<CrossAnnotation>(d); break;
            case AnnoKind.Wave: a = Shape<WaveAnnotation>(d); break;
            default: return null;
        }

        a.Id = string.IsNullOrEmpty(d.Id) ? Guid.NewGuid().ToString("N") : d.Id;
        a.DocId = d.DocId;
        a.PageId = d.PageId;
        a.Layer = d.Layer;
        a.Color = FromArgb(d.ColorArgb);
        a.Size = d.Size;
        if (DateTimeOffset.TryParse(d.CreatedAt, out var created)) a.CreatedAt = created;
        return a;
    }

    private static T Shape<T>(AnnotationDto d) where T : ShapeAnnotation, new() => new()
    {
        Start = d.Start is null ? default : new System.Windows.Point(d.Start.X, d.Start.Y),
        End = d.End is null ? default : new System.Windows.Point(d.End.X, d.End.Y),
    };
}
