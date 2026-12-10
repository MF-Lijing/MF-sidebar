using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace MFSidebar.Drawing;

/// <summary>
/// 全屏标注画布控件。渲染所有标注并处理鼠标交互：
///  Pen/Line/Check/Cross/Wave/Arrow/Rect/Circle —— 按下定起点，拖动实时预览，松开定终点；
///  Eraser—— 鼠标移动时擦除命中区域内的整条标注（与 HTML 版一致）；
///  OcrRegion—— 框选区域并通过 RegionRequested 请求 OCR；PickColor—— 点击取色。
/// </summary>
public class AnnotationCanvas : Control
{
    public AnnoTool Tool { get; set; } = AnnoTool.Pen;
    public Color StrokeColor { get; set; } = Colors.Red;
    public double StrokeSize { get; set; } = 3;

    public List<Annotation> Annotations { get; } = new();

    /// <summary>橡皮擦命中半径（像素）。</summary>
    public double EraseRadius { get; set; } = 16;

    // ---------- Phase 4 讲课增强：聚光灯 / 激光笔（additive；全关闭时 OnRender 逐字一致）----------
    /// <summary>是否显示聚光灯暗罩（挖空圆形高亮当前位置）。默认关。</summary>
    public bool SpotlightEnabled { get; set; }

    /// <summary>是否显示激光笔红点。默认关。</summary>
    public bool LaserEnabled { get; set; }

    /// <summary>聚光灯高亮半径（DIP）。</summary>
    public double SpotlightRadius { get; set; } = 160;

    /// <summary>暗罩不透明度（0..1）。</summary>
    public double DimOpacity { get; set; } = 0.55;

    /// <summary>激光笔红点直径（DIP）。</summary>
    public double LaserPointSize { get; set; } = 6;

    /// <summary>聚光灯/激光笔中心（画布 DIP 坐标，由 OverlayWindow 鼠标移动更新）。</summary>
    public Point SpotlightCenter { get; set; } = new Point(0, 0);

    private Annotation? _current;
    private bool _isDrawing;
    private Point _dragStart;

    /// <summary>OCR 框选完成，参数为画布坐标矩形。</summary>
    public event Action<Rect>? RegionRequested;

    /// <summary>取色工具点击，参数为画布坐标点。</summary>
    public event Action<Point>? ColorPointRequested;

    private Point _regionEnd;

    // 端点编辑态：标注完成后对 Arrow/Line/Wave 显示端点圆圈，点击圆圈拖动调整方向/长度。
    private ShapeAnnotation? _editing;
    private bool _isDraggingEndpoint;
    private bool _dragStartEndpoint;

    /// <summary>文字工具下用户点击屏幕某点（请求显示文本输入框），参数为画布坐标。</summary>
    public event Action<Point>? TextPointRequested;

    private static readonly string DiagLog = System.IO.Path.Combine(AppContext.BaseDirectory, "mfs_log.txt");

    // 命中背景：WPF 元素命中测试要求该点渲染了内容，空内容控件会跳过命中。
    // alpha=1 黑色肉眼不可见，但保证全屏任何位置都命中本画布（鼠标事件路由到控件）。
    private static readonly Brush HitBrush = new SolidColorBrush(Color.FromArgb(0x01, 0, 0, 0));

    // 思源字体（思源黑体 / 思源宋体），带回退链；绘制文字与命中包围盒共用，保证一致。
    private static readonly Typeface HandFont = new Typeface(
        new FontFamily("Noto Sans SC, Noto Serif SC, Microsoft YaHei"),
        FontStyles.Normal, FontWeights.Normal, FontStretches.Normal);

    private static void Log(string msg)
    {
        try { System.IO.File.AppendAllText(DiagLog, $"{DateTime.Now:HH:mm:ss.fff} {msg}\n"); } catch { }
    }

    public AnnotationCanvas()
    {
        // 命中测试说明：覆盖层窗口是 WPF AllowsTransparency（UpdateLayeredWindow）窗口，
        // 系统按窗口位图逐像素 alpha 做命中测试——alpha=0 的区域鼠标穿透到下层应用。
        // 保证全屏可命中的关键在 OverlayWindow.Background="#01000000"（窗口位图 alpha=1，
        // 肉眼不可见但整屏可命中）。本控件为无模板 Control，Background 属性不参与渲染，
        // 故此处不再设置 Background，笔迹由 OnRender 直接绘制。
        Focusable = false;
    }

    protected override void OnRender(DrawingContext dc)
    {
        base.OnRender(dc);
        dc.DrawRectangle(HitBrush, null, new Rect(0, 0, RenderSize.Width, RenderSize.Height));
        foreach (var a in Annotations)
            DrawAnnotation(dc, a);
        if (_current != null)
            DrawAnnotation(dc, _current);

        if (Tool == AnnoTool.OcrRegion && _isDrawing)
        {
            var region = new Rect(_dragStart, _regionEnd);
            var dashPen = new Pen(new SolidColorBrush(Colors.Cyan), 2)
            {
                DashStyle = DashStyles.Dash
            };
            dc.DrawRectangle(null, dashPen, region);
        }

        // 绘制编辑态标注的端点圆圈
        if (_editing != null)
        {
            var epBrush = new SolidColorBrush(Colors.White);
            var epPen = new Pen(new SolidColorBrush(_editing.Color), 2);
            dc.DrawEllipse(epBrush, epPen, _editing.Start, 6, 6);
            dc.DrawEllipse(epBrush, epPen, _editing.End, 6, 6);
        }

        // ---------- Phase 4 聚光灯 / 激光笔（仅在开关打开时绘制；关闭时上方逐字不变）----------
        // 注意：导出走 RenderToBitmap(rtb.Render(this))，因此 ExportSnapshot 会在渲染前临时关闭这两个开关，
        // 避免暗罩/红点被烤进导出的 PNG；此处只负责画屏幕上看得见的讲课辅助视觉。
        if (SpotlightEnabled)
        {
            byte alpha = (byte)(Math.Max(0, Math.Min(1, DimOpacity)) * 255);
            var dim = new SolidColorBrush(Color.FromArgb(alpha, 0, 0, 0));
            dim.Freeze();
            var full = new RectangleGeometry(new Rect(0, 0, RenderSize.Width, RenderSize.Height));
            var hole = new EllipseGeometry(SpotlightCenter, SpotlightRadius, SpotlightRadius);
            var ring = new CombinedGeometry(GeometryCombineMode.Exclude, full, hole);
            dc.DrawGeometry(dim, null, ring);
        }
        if (LaserEnabled)
        {
            var red = new SolidColorBrush(Color.FromRgb(0xEF, 0x44, 0x44));
            red.Freeze();
            double r = Math.Max(1, LaserPointSize / 2);
            dc.DrawEllipse(red, null, SpotlightCenter, r, r);
        }
    }

    // ---------- 绘制 ----------

    private static void DrawAnnotation(DrawingContext dc, Annotation a)
    {
        switch (a)
        {
            case StrokeAnnotation s: DrawStroke(dc, s); break;
            case ArrowAnnotation ar: DrawArrow(dc, ar); break;
            case RectAnnotation r: DrawRect(dc, r); break;
            case CircleAnnotation c: DrawCircle(dc, c); break;
            case LineAnnotation l: DrawLine(dc, l); break;
            case CheckAnnotation ck: DrawCheck(dc, ck); break;
            case CrossAnnotation cr: DrawCross(dc, cr); break;
            case WaveAnnotation w: DrawWave(dc, w); break;
            case TextAnnotation t: DrawText(dc, t); break;
        }
    }

    // ---------- 手写感绘制工具 ----------
    // 抖动全部基于标注坐标的确定性函数（不使用 Random），
    // 因此同一标注在预览、重绘、导出（RenderToBitmap）中形态完全一致。

    /// <summary>确定性伪随机抖动：两个不同频率的正弦叠加，幅度由调用方控制。</summary>
    private static double Wobble(double t, double amp, int seed)
        => (Math.Sin(t * 37.0 + seed) * 0.6 + Math.Sin(t * 13.0 + seed * 1.7 + 1.3) * 0.4) * amp;

    /// <summary>
    /// 把线段 a→b 细分，并沿法向叠加轻微确定性抖动，生成"手写笔画"点列。
    /// env=sin(πt) 使端点抖动收敛为 0，保证笔画端点与交汇点严格对齐。
    /// pts 已有内容时跳过重复起点，便于把多段笔画连成一条连续路径。
    /// </summary>
    private static void AppendHandSegment(List<Point> pts, Point a, Point b, double size, int seed)
    {
        double dx = b.X - a.X, dy = b.Y - a.Y;
        double len = Math.Sqrt(dx * dx + dy * dy);
        if (len < 1) { pts.Add(b); return; }
        double nx = -dy / len, ny = dx / len; // 单位法向
        int steps = Math.Max(6, (int)(len / 8));
        double amp = Math.Min(2.2, size * 0.45 + 0.6);
        int start = pts.Count > 0 ? 1 : 0;
        for (int i = start; i <= steps; i++)
        {
            double t = (double)i / steps;
            double env = Math.Sin(Math.PI * t);
            double j = Wobble(t, amp * env, seed);
            pts.Add(new Point(a.X + dx * t + nx * j, a.Y + dy * t + ny * j));
        }
    }

    /// <summary>
    /// 用二次贝塞尔把点列连成平滑路径：以相邻点中点为端点、原顶点为控制点，
    /// 使折线转角圆润不锐利（对勾交汇处、波浪波峰都因此变柔和）。
    /// </summary>
    private static void DrawSmoothPath(DrawingContext dc, Pen pen, IReadOnlyList<Point> pts)
    {
        if (pts.Count < 2) return;
        var geo = new StreamGeometry();
        using (var gc = geo.Open())
        {
            gc.BeginFigure(pts[0], false, false);
            if (pts.Count == 2)
            {
                gc.LineTo(pts[1], true, false);
            }
            else
            {
                for (int i = 1; i < pts.Count - 1; i++)
                {
                    var mid = new Point((pts[i].X + pts[i + 1].X) * 0.5,
                                        (pts[i].Y + pts[i + 1].Y) * 0.5);
                    gc.QuadraticBezierTo(pts[i], mid, true, false);
                }
                gc.LineTo(pts[pts.Count - 1], true, false);
            }
        }
        geo.Freeze();
        dc.DrawGeometry(null, pen, geo);
    }

    private static void DrawStroke(DrawingContext dc, StrokeAnnotation s)
    {
        var pts = s.Points;
        if (pts.Count == 0) return;

        var brush = new SolidColorBrush(s.Color);
        var pen = new Pen(brush, s.Size)
        {
            StartLineCap = PenLineCap.Round,
            EndLineCap = PenLineCap.Round,
            LineJoin = PenLineJoin.Round
        };

        if (pts.Count == 1)
        {
            dc.DrawEllipse(brush, null, pts[0], s.Size / 2, s.Size / 2);
            return;
        }

        for (int i = 0; i < pts.Count - 1; i++)
            dc.DrawLine(pen, pts[i], pts[i + 1]);
    }

    /// <summary>矛头形箭头（三叉戟）：主线 + End 端三条向后张开的矛头线（中杆 + 左右翼）。随箭杆方向旋转，单向。</summary>
    private static void DrawArrow(DrawingContext dc, ArrowAnnotation a)
    {
        var brush = new SolidColorBrush(a.Color);
        var pen = new Pen(brush, a.Size + 2)
        {
            StartLineCap = PenLineCap.Round,
            EndLineCap = PenLineCap.Round,
            LineJoin = PenLineJoin.Round
        };
        dc.DrawLine(pen, a.Start, a.End); // 箭杆

        double angle = Math.Atan2(a.End.Y - a.Start.Y, a.End.X - a.Start.X);
        double headLen = 24 + a.Size * 3;    // 矛头长度
        double shaftLen = headLen * 1.3;     // 中间矛杆（略长，突出后缘）
        double wing = headLen * 0.5;         // 左右翼张开宽度
        double dx = Math.Cos(angle), dy = Math.Sin(angle); // 沿箭杆单位方向
        double px = -dy, py = dx;            // 垂直方向

        var midTail = new Point(a.End.X - dx * shaftLen, a.End.Y - dy * shaftLen);   // 中杆尾
        var rearL = new Point(a.End.X - dx * headLen + px * wing, a.End.Y - dy * headLen + py * wing); // 左翼
        var rearR = new Point(a.End.X - dx * headLen - px * wing, a.End.Y - dy * headLen - py * wing); // 右翼

        // 三条矛头线：中杆 + 左右翼
        dc.DrawLine(pen, a.End, midTail);
        dc.DrawLine(pen, a.End, rearL);
        dc.DrawLine(pen, a.End, rearR);
    }

    private static void DrawRect(DrawingContext dc, RectAnnotation a)
    {
        var pen = new Pen(new SolidColorBrush(a.Color), a.Size)
        {
            StartLineCap = PenLineCap.Round,
            EndLineCap = PenLineCap.Round,
            LineJoin = PenLineJoin.Round
        };
        var rect = new Rect(a.Start, a.End);
        // 圆角矩形：转角不再锐利，半径随较短边自适应，最大 8 DIP。
        double radius = Math.Min(8, Math.Min(rect.Width, rect.Height) / 6);
        dc.DrawRoundedRectangle(null, pen, rect, radius, radius);
    }

    private static void DrawCircle(DrawingContext dc, CircleAnnotation a)
    {
        var pen = new Pen(new SolidColorBrush(a.Color), a.Size)
        {
            StartLineCap = PenLineCap.Round,
            EndLineCap = PenLineCap.Round
        };
        var geo = new EllipseGeometry(new Rect(a.Start, a.End));
        dc.DrawGeometry(null, pen, geo);
    }

    /// <summary>直线：Start→End 单线段，Round 线帽/连接使端点与转角圆润。</summary>
    private static void DrawLine(DrawingContext dc, LineAnnotation a)
    {
        var pen = new Pen(new SolidColorBrush(a.Color), a.Size)
        {
            StartLineCap = PenLineCap.Round,
            EndLineCap = PenLineCap.Round,
            LineJoin = PenLineJoin.Round
        };
        dc.DrawLine(pen, a.Start, a.End);
    }

    /// <summary>
    /// 对勾（标准对号 ✓）：Start 为短笔顶端（左上顶点），End 只决定整体尺寸。
    /// 两笔方向固定（标准 ✓ 姿态：短笔从左上顶点斜向右下到最低点，长笔从最低点斜向右上，
    /// 长短比例 2:1，最低点是两笔交汇的最低处），不随拖动方向旋转，只随尺寸等比缩放。
    /// </summary>
    private static void DrawCheck(DrawingContext dc, CheckAnnotation a)
    {
        var pen = new Pen(new SolidColorBrush(a.Color), a.Size)
        {
            StartLineCap = PenLineCap.Round,
            EndLineCap = PenLineCap.Round,
            LineJoin = PenLineJoin.Round
        };
        // Start = 短笔顶端（左上顶点），s = 拖拽距离作为整体尺寸（总跨度）
        double dx = a.End.X - a.Start.X;
        double dy = a.End.Y - a.Start.Y;
        double s = Math.Sqrt(dx * dx + dy * dy);
        if (s < 6) s = 6; // 最小尺寸，避免退化
        // 短笔 L1 = s/√5，长笔 L2 = 2·L1 = 2s/√5（长短比例 2:1）
        // 短笔向右下 45°，长笔向右上 45°，最低点 = 两笔交汇处
        double k = s / Math.Sqrt(5);           // L1 = k
        var bottom = new Point(a.Start.X + k / Math.Sqrt(2), a.Start.Y + k / Math.Sqrt(2)); // 最低点
        var longEnd = new Point(bottom.X + 2 * k / Math.Sqrt(2), bottom.Y - 2 * k / Math.Sqrt(2)); // 右上顶点
        // 手写感：把两笔细分为带确定性轻抖动的点列，再连成一条平滑路径（交汇转角圆润）。
        var pts = new List<Point>();
        int seed = (int)(a.Start.X + a.End.Y) & 0x7f;
        AppendHandSegment(pts, a.Start, bottom, a.Size, seed);
        AppendHandSegment(pts, bottom, longEnd, a.Size, seed + 11);
        DrawSmoothPath(dc, pen, pts);
    }

    /// <summary>叉：以 Start/End 为对角点的两条交叉线（X 形），手写抖动 + 圆润笔端。</summary>
    private static void DrawCross(DrawingContext dc, CrossAnnotation a)
    {
        var pen = new Pen(new SolidColorBrush(a.Color), a.Size)
        {
            StartLineCap = PenLineCap.Round,
            EndLineCap = PenLineCap.Round,
            LineJoin = PenLineJoin.Round
        };
        var anti = new Point(a.Start.X, a.End.Y);
        var anti2 = new Point(a.End.X, a.Start.Y);
        int seed = (int)(a.Start.X + a.End.X) & 0x7f;
        var p1 = new List<Point>();
        AppendHandSegment(p1, a.Start, a.End, a.Size, seed);
        DrawSmoothPath(dc, pen, p1);
        var p2 = new List<Point>();
        AppendHandSegment(p2, anti, anti2, a.Size, seed + 23);
        DrawSmoothPath(dc, pen, p2);
    }

    /// <summary>
    /// 波浪线〰️：Start→End 的正弦曲线。每个波的形状固定（固定波长 WaveLen、固定幅度），
    /// 拉长时增加波浪数量而不是改变波形。
    /// </summary>
    private static void DrawWave(DrawingContext dc, WaveAnnotation a)
    {
        var pen = new Pen(new SolidColorBrush(a.Color), a.Size)
        {
            StartLineCap = PenLineCap.Round,
            EndLineCap = PenLineCap.Round,
            LineJoin = PenLineJoin.Round
        };
        double dx = a.End.X - a.Start.X;
        double dy = a.End.Y - a.Start.Y;
        double len = Math.Sqrt(dx * dx + dy * dy);
        if (len < 4) return;
        double angle = Math.Atan2(dy, dx);
        // 每个波固定波长与幅度（波形形状固定），拉长 → 波数增加
        double waveLen = 26.0;            // 单个波的波长（固定）
        double amplitude = a.Size + 2;    // 幅度（固定，仅随粗细略变）
        int waves = Math.Max(1, (int)Math.Round(len / waveLen)); // 波数随长度增加
        int segments = Math.Max(16, waves * 20);
        int seed = (int)(a.Start.X + a.End.Y) & 0x7f;
        var pts = new List<Point>(segments + 1);
        for (int i = 0; i <= segments; i++)
        {
            double t = (double)i / segments;
            double along = t * len;
            // 基础正弦波 + 两个不同频率的确定性轻抖动 → 手写、非机械光滑；
            // env 使首尾抖动收敛为 0，保证起止点仍落在 Start/End。
            double env = Math.Sin(Math.PI * t);
            double wobble = (Math.Sin(t * 41.0 + seed) * 0.22
                           + Math.Sin(t * 17.0 + seed * 1.3 + 1.3) * 0.12) * amplitude * env;
            double perp = Math.Sin(t * waves * 2 * Math.PI) * amplitude + wobble;
            double px = a.Start.X + along * Math.Cos(angle) - perp * Math.Sin(angle);
            double py = a.Start.Y + along * Math.Sin(angle) + perp * Math.Cos(angle);
            pts.Add(new Point(px, py));
        }
        DrawSmoothPath(dc, pen, pts);
    }

    /// <summary>文字标注：用 FormattedText 绘制（原生支持中文，字号可放大）。</summary>
    private static void DrawText(DrawingContext dc, TextAnnotation t)
    {
        if (string.IsNullOrEmpty(t.Text)) return;
        var ft = new FormattedText(
            t.Text,
            System.Globalization.CultureInfo.CurrentUICulture,
            FlowDirection.LeftToRight,
            HandFont,
            t.FontSize,
            new SolidColorBrush(t.Color),
            1.0); // PixelsPerDip：主屏默认 96 DPI
        dc.DrawText(ft, t.Pos);
    }

    // ---------- 鼠标交互 ----------

    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
    {
        base.OnMouseLeftButtonDown(e);
        var p = e.GetPosition(this);
        Log($"DOWN at ({p.X:F0},{p.Y:F0}) tool={Tool}");

        // 文字工具：单击即触发文本输入请求（不进入拖拽绘制）。
        if (Tool == AnnoTool.Text)
        {
            TextPointRequested?.Invoke(p);
            return;
        }

        if (Tool == AnnoTool.OcrRegion)
        {
            _isDrawing = true;
            _dragStart = p;
            _regionEnd = p;
            CaptureMouse();
            Log($"OCR region start at {p}");
            return;
        }

        if (Tool == AnnoTool.PickColor)
        {
            ColorPointRequested?.Invoke(p);
            return;
        }

        // 端点编辑态：若命中 _editing 的某个端点圆圈，进入端点拖动；否则点击空白取消编辑态。
        if (_editing != null)
        {
            if (Distance(p, _editing.Start) <= 12)
            {
                _isDraggingEndpoint = true; _dragStartEndpoint = true;
                CaptureMouse(); Log("EDIT start endpoint"); InvalidateVisual(); return;
            }
            if (Distance(p, _editing.End) <= 12)
            {
                _isDraggingEndpoint = true; _dragStartEndpoint = false;
                CaptureMouse(); Log("EDIT end endpoint"); InvalidateVisual(); return;
            }
            // 点击空白：取消编辑态（同时允许开始画新标注）
            _editing = null; Log("EDIT cancelled"); InvalidateVisual();
        }

        _isDrawing = true;
        _dragStart = p;
        CaptureMouse();

        switch (Tool)
        {
            case AnnoTool.Pen:
                var stroke = new StrokeAnnotation { Color = StrokeColor, Size = StrokeSize };
                stroke.Points.Add(p);
                _current = stroke;
                break;
            case AnnoTool.Arrow:
                _current = new ArrowAnnotation { Color = StrokeColor, Size = StrokeSize, Start = p, End = p };
                break;
            case AnnoTool.Rect:
                _current = new RectAnnotation { Color = StrokeColor, Size = StrokeSize, Start = p, End = p };
                break;
            case AnnoTool.Circle:
                _current = new CircleAnnotation { Color = StrokeColor, Size = StrokeSize, Start = p, End = p };
                break;
            case AnnoTool.Line:
                _current = new LineAnnotation { Color = StrokeColor, Size = StrokeSize, Start = p, End = p };
                break;
            case AnnoTool.Check:
                _current = new CheckAnnotation { Color = StrokeColor, Size = StrokeSize, Start = p, End = p };
                break;
            case AnnoTool.Cross:
                _current = new CrossAnnotation { Color = StrokeColor, Size = StrokeSize, Start = p, End = p };
                break;
            case AnnoTool.Wave:
                _current = new WaveAnnotation { Color = StrokeColor, Size = StrokeSize, Start = p, End = p };
                break;
        }
        InvalidateVisual();
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        var pos = e.GetPosition(this);

        if (Tool == AnnoTool.OcrRegion && _isDrawing)
        {
            _regionEnd = pos;
            InvalidateVisual();
            return;
        }

        // 端点拖动：更新编辑标注的 Start 或 End
        if (_isDraggingEndpoint && _editing != null)
        {
            if (_dragStartEndpoint) _editing.Start = pos;
            else _editing.End = pos;
            InvalidateVisual();
            return;
        }

        if (Tool == AnnoTool.Pen && _isDrawing && _current is StrokeAnnotation s)
        {
            s.Points.Add(pos);
            InvalidateVisual();
        }
        else if ((Tool != AnnoTool.Pen && Tool != AnnoTool.Eraser)
                 && _isDrawing && _current is ShapeAnnotation sh)
        {
            sh.End = pos;
            InvalidateVisual();
        }
        else if (Tool == AnnoTool.Eraser)
        {
            EraseNear(pos, EraseRadius);
        }
    }

    protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
    {
        base.OnMouseLeftButtonUp(e);

        // 端点拖动结束（优先于 !_isDrawing 判断：编辑拖动时 _isDrawing=false，
        // 若放在后面会被跳过，从而 _isDraggingEndpoint 长期留 true 导致后续点击被误命中端点）
        if (_isDraggingEndpoint)
        {
            _isDraggingEndpoint = false;
            ReleaseMouseCapture();
            InvalidateVisual();
            return;
        }

        if (Tool == AnnoTool.OcrRegion)
        {
            _isDrawing = false;
            ReleaseMouseCapture();
            var region = new Rect(_dragStart, _regionEnd);
            _current = null;
            InvalidateVisual();
            if (region.Width >= 8 && region.Height >= 8) RegionRequested?.Invoke(region);
            return;
        }

        if (!_isDrawing) return;

        _isDrawing = false;
        ReleaseMouseCapture();

        if (_current != null)
        {
            if (_current is StrokeAnnotation s && s.Points.Count < 2)
            {
                // 少于 2 个采样点的笔迹视为误触，丢弃。
            }
            else if (_current is ShapeAnnotation sh)
            {
                // 起点终点过于接近视为误触。
                double d = Distance(sh.Start, sh.End);
                if (d >= 4) Annotations.Add(_current);
            }
            else
            {
                Annotations.Add(_current);
            }

            // 完成后，对箭头/直线/波浪线进入端点编辑态
            if (_current is ShapeAnnotation shp
                && Distance(shp.Start, shp.End) >= 4
                && (shp is ArrowAnnotation || shp is LineAnnotation || shp is WaveAnnotation))
            {
                _editing = shp;
                Log("EDIT enabled");
            }
            else
            {
                _editing = null;
            }
            _current = null;
        }
        InvalidateVisual();
    }

    // ---------- 擦除 ----------

    /// <summary>
    /// 擦除以 (p, radius) 为圆心的命中区域内所有标注（整条删除，与 HTML 版行为一致）。
    /// </summary>
    public void EraseNear(Point p, double radius)
    {
        bool changed = false;
        for (int i = Annotations.Count - 1; i >= 0; i--)
        {
            if (HitTest(Annotations[i], p, radius))
            {
                Annotations.RemoveAt(i);
                changed = true;
            }
        }
        if (changed) InvalidateVisual();
    }

    private bool HitTest(Annotation a, Point p, double r)
    {
        switch (a)
        {
            case StrokeAnnotation s:
                return StrokeHit(s, p, r);
            case ArrowAnnotation ar:
                return ArrowHit(ar, p, r);
            case RectAnnotation rt:
                return RectHit(rt, p, r);
            case CircleAnnotation c:
                return CircleHit(c, p, r);
            case LineAnnotation l:
                return DistanceToSegment(p, l.Start, l.End) <= r;
            case CheckAnnotation ck:
            {
                // 与 DrawCheck 一致：Start 为短笔顶端（左上顶点），bottom 为最低点，longEnd 为右上顶点
                double dx = ck.End.X - ck.Start.X;
                double dy = ck.End.Y - ck.Start.Y;
                double s = Math.Sqrt(dx * dx + dy * dy);
                if (s < 6) s = 6;
                double k = s / Math.Sqrt(5);
                var bottom = new Point(ck.Start.X + k / Math.Sqrt(2), ck.Start.Y + k / Math.Sqrt(2));
                var longEnd = new Point(bottom.X + 2 * k / Math.Sqrt(2), bottom.Y - 2 * k / Math.Sqrt(2));
                return DistanceToSegment(p, ck.Start, bottom) <= r
                    || DistanceToSegment(p, bottom, longEnd) <= r;
            }
            case CrossAnnotation cr:
            {
                var anti = new Point(cr.Start.X, cr.End.Y);
                var anti2 = new Point(cr.End.X, cr.Start.Y);
                return DistanceToSegment(p, cr.Start, cr.End) <= r
                    || DistanceToSegment(p, anti, anti2) <= r;
            }
            case WaveAnnotation w:
            {
                // 波浪线命中：用主线段近似（Start→End）——波浪幅度小，可接受。
                return DistanceToSegment(p, w.Start, w.End) <= r;
            }
            case TextAnnotation t:
            {
                // 文本命中：按文本包围盒矩形判断。
                if (string.IsNullOrEmpty(t.Text)) return false;
                var ft = new FormattedText(t.Text,
                    System.Globalization.CultureInfo.CurrentUICulture,
                    FlowDirection.LeftToRight,
                    HandFont, t.FontSize,
                    new SolidColorBrush(t.Color), 1.0);
                var rect = new Rect(t.Pos, new Size(ft.Width, ft.Height));
                rect.Inflate(r, r);
                return rect.Contains(p);
            }
        }
        return false;
    }

    private bool StrokeHit(StrokeAnnotation s, Point p, double r)
    {
        var pts = s.Points;
        if (pts.Count == 0) return false;
        if (pts.Count == 1) return Distance(pts[0], p) <= r;

        for (int j = 0; j < pts.Count - 1; j++)
            if (DistanceToSegment(p, pts[j], pts[j + 1]) <= r)
                return true;
        return false;
    }

    private bool ArrowHit(ArrowAnnotation a, Point p, double r)
    {
        if (DistanceToSegment(p, a.Start, a.End) <= r) return true; // 箭杆

        // 矛头三条线命中（与绘制参数一致）
        double angle = Math.Atan2(a.End.Y - a.Start.Y, a.End.X - a.Start.X);
        double headLen = 24 + a.Size * 3;
        double shaftLen = headLen * 1.3;
        double wing = headLen * 0.5;
        double dx = Math.Cos(angle), dy = Math.Sin(angle);
        double px = -dy, py = dx;
        var midTail = new Point(a.End.X - dx * shaftLen, a.End.Y - dy * shaftLen);
        var rearL = new Point(a.End.X - dx * headLen + px * wing, a.End.Y - dy * headLen + py * wing);
        var rearR = new Point(a.End.X - dx * headLen - px * wing, a.End.Y - dy * headLen - py * wing);
        return DistanceToSegment(p, a.End, midTail) <= r
            || DistanceToSegment(p, a.End, rearL) <= r
            || DistanceToSegment(p, a.End, rearR) <= r;
    }

    private bool RectHit(RectAnnotation a, Point p, double r)
    {
        var tl = new Point(Math.Min(a.Start.X, a.End.X), Math.Min(a.Start.Y, a.End.Y));
        var br = new Point(Math.Max(a.Start.X, a.End.X), Math.Max(a.Start.Y, a.End.Y));
        var tr = new Point(br.X, tl.Y);
        var bl = new Point(tl.X, br.Y);
        return DistanceToSegment(p, tl, tr) <= r
            || DistanceToSegment(p, tr, br) <= r
            || DistanceToSegment(p, br, bl) <= r
            || DistanceToSegment(p, bl, tl) <= r;
    }

    private bool CircleHit(CircleAnnotation a, Point p, double r)
    {
        var rect = new Rect(a.Start, a.End);
        var center = new Point(rect.Left + rect.Width / 2, rect.Top + rect.Height / 2);
        double rx = rect.Width / 2, ry = rect.Height / 2;
        if (rx == 0 || ry == 0) return false;

        // 椭圆距离近似：归一化到单位圆后取半径差。
        double nx = (p.X - center.X) / rx, ny = (p.Y - center.Y) / ry;
        double dist = Math.Sqrt(nx * nx + ny * ny);
        double scaledR = Math.Sqrt((r * r) / (rx * rx) + (r * r) / (ry * ry)) / Math.Sqrt(2); // 粗略半径映射
        return Math.Abs(dist - 1) <= scaledR;
    }

    // ---------- 撤销 / 清空 ----------

    /// <summary>撤销最后一个标注。返回是否成功。</summary>
    public bool Undo()
    {
        if (Annotations.Count == 0) return false;
        Annotations.RemoveAt(Annotations.Count - 1);
        InvalidateVisual();
        return true;
    }

    /// <summary>清空全部笔迹。</summary>
    public void Clear()
    {
        Annotations.Clear();
        _current = null;
        _isDrawing = false;
        _editing = null;
        _isDraggingEndpoint = false;
        InvalidateVisual();
    }

    // ---------- 快照导出 ----------

    /// <summary>
    /// 将当前标注渲染为位图（仅标注层，透明背景，alpha=1 命中背景不可见）。
    /// width/height 为目标物理像素尺寸，dpi 为目标设备 DPI（默认 96）。
    /// 画布坐标为覆盖层客户区 DIP；覆盖层按主讲显示器定位，渲染为物理像素时需按该显示器 DPI 与原点换算。
    /// </summary>
    public System.Drawing.Bitmap RenderToBitmap(int width, int height, double dpi = 96)
    {
        var rtb = new RenderTargetBitmap(width, height, dpi, dpi, PixelFormats.Pbgra32);
        rtb.Render(this);

        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(rtb));
        using var ms = new System.IO.MemoryStream();
        encoder.Save(ms);
        ms.Position = 0;
        return new System.Drawing.Bitmap(ms);
    }

    // ---------- 几何工具 ----------

    private static double Distance(Point a, Point b)
    {
        double dx = a.X - b.X, dy = a.Y - b.Y;
        return Math.Sqrt(dx * dx + dy * dy);
    }

    /// <summary>点到线段的最短距离。</summary>
    private static double DistanceToSegment(Point p, Point a, Point b)
    {
        double dx = b.X - a.X, dy = b.Y - a.Y;
        double len2 = dx * dx + dy * dy;
        if (len2 == 0) return Distance(p, a);

        double t = ((p.X - a.X) * dx + (p.Y - a.Y) * dy) / len2;
        t = Math.Clamp(t, 0, 1);
        double cx = a.X + t * dx, cy = a.Y + t * dy;
        return Distance(p, new Point(cx, cy));
    }

    /// <summary>点是否在三角形内（叉积符号法）。</summary>
    private static bool PointInTriangle(Point p, Point a, Point b, Point c)
    {
        double d1 = Sign(p, a, b), d2 = Sign(p, b, c), d3 = Sign(p, c, a);
        bool hasNeg = d1 < 0 || d2 < 0 || d3 < 0;
        bool hasPos = d1 > 0 || d2 > 0 || d3 > 0;
        return !(hasNeg && hasPos);
    }

    private static double Sign(Point p1, Point p2, Point p3)
        => (p1.X - p3.X) * (p2.Y - p3.Y) - (p2.X - p3.X) * (p1.Y - p3.Y);
}