using System.Collections.Generic;
using System.Windows;
using System.Windows.Media;

namespace MFSidebar.Drawing;

/// <summary>当前选中的绘图工具。</summary>
public enum AnnoTool
{
    Pen,
    Eraser,
    Arrow,
    Rect,
    Circle,
    Line,
    Check,
    Cross,
    Wave,
    Text,
    OcrRegion,
    PickColor
}

/// <summary>所有标注的基类：颜色 + 粗细 + 文档/页面/图层元数据（Phase 1 不启用持久化）。</summary>
public abstract class Annotation
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public string? DocId { get; set; }
    public string? PageId { get; set; }
    public int Layer { get; set; }
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.Now;
    public Color Color { get; set; } = Colors.Red;
    public double Size { get; set; } = 3;
}

/// <summary>一条自由画笔笔迹（点数组 + 颜色 + 粗细）。</summary>
public class StrokeAnnotation : Annotation
{
    public List<Point> Points { get; } = new();
}

/// <summary>所有"拖拽起点→终点"形状标注的基类（箭头/矩形/圆形/直线等共用）。</summary>
public abstract class ShapeAnnotation : Annotation
{
    public Point Start { get; set; }
    public Point End { get; set; }
}

/// <summary>箭头：主线 + 箭头三角形。</summary>
public class ArrowAnnotation : ShapeAnnotation { }

/// <summary>矩形：以 Start/End 为对角点。</summary>
public class RectAnnotation : ShapeAnnotation { }

/// <summary>圆形：以 Start/End 为外接矩形对角点（椭圆）。</summary>
public class CircleAnnotation : ShapeAnnotation { }

/// <summary>直线：Start→End 单线段。</summary>
public class LineAnnotation : ShapeAnnotation { }

/// <summary>对勾：Start → 折点 → End 的两段折线（勾形）。</summary>
public class CheckAnnotation : ShapeAnnotation { }

/// <summary>叉：以 Start/End 为对角点的两条交叉线（X 形）。</summary>
public class CrossAnnotation : ShapeAnnotation { }

/// <summary>波浪线：Start→End 的正弦曲线。</summary>
public class WaveAnnotation : ShapeAnnotation { }

/// <summary>文字标注：在屏幕某位置显示一段文本（教学重点提示）。</summary>
public class TextAnnotation : Annotation
{
    public Point Pos { get; set; }          // 文本左上角位置（覆盖层客户区坐标）
    public string Text { get; set; } = "";  // 文本内容
    public double FontSize { get; set; } = 48; // 字号（默认大号，突出重点）
}