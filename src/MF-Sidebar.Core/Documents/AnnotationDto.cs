using System.Text.Json.Serialization;

namespace MFSidebar.Core.Documents;

/// <summary>标注种类：与宿主 MFSidebar.Drawing 的 9 种可绘制标注一一对应。</summary>
[JsonConverter(typeof(JsonStringEnumConverter))]
public enum AnnoKind
{
    Stroke, Arrow, Rect, Circle, Line, Check, Cross, Wave, Text
}

/// <summary>纯数据点（DIP 坐标），替代 System.Windows.Point。</summary>
public sealed class PointDto
{
    public double X { get; set; }
    public double Y { get; set; }
    public PointDto() { }
    public PointDto(double x, double y) { X = x; Y = y; }
}

/// <summary>纯数据矩形（页区，物理像素），替代 System.Windows.Rect。</summary>
public sealed class RectDto
{
    public double X { get; set; }
    public double Y { get; set; }
    public double Width { get; set; }
    public double Height { get; set; }
    public RectDto() { }
    public RectDto(double x, double y, double w, double h) { X = x; Y = y; Width = w; Height = h; }
}

/// <summary>
/// 标注的唯一持久化表示。只含 CLR 基元 / 字符串 / 列表，绝不引用 WPF 类型。
/// 几何字段按 Kind 使用：Stroke→Points；8 种形状→Start/End；Text→Pos/Text/FontSize。
/// </summary>
public sealed class AnnotationDto
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public string DocId { get; set; } = "";
    public string PageId { get; set; } = "";
    public int Layer { get; set; } = 0;          // 0=user / 1=llm 预留 / 2=ocr 预留
    public string CreatedAt { get; set; } = DateTimeOffset.UtcNow.ToString("O");
    public int ColorArgb { get; set; }            // #AARRGGBB
    public double Size { get; set; } = 3;
    public AnnoKind Kind { get; set; } = AnnoKind.Stroke;

    public List<PointDto>? Points { get; set; }
    public PointDto? Start { get; set; }
    public PointDto? End { get; set; }
    public PointDto? Pos { get; set; }
    public string? Text { get; set; }
    public double FontSize { get; set; } = 48;
}
