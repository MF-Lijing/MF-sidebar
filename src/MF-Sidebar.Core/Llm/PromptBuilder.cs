using System.Text;
using MFSidebar.Core.Documents;

namespace MFSidebar.Core.Llm;

/// <summary>
/// 三条 LLM 管线 + Phase 4 讲解要点的 system/user 提示构建。纯字符串，便于单测。
/// 默认只发送「标注文字化 + 本页备注」，绝不自动附带屏摄图（由 LlmConfig.IncludeSnapshot 控制）。
/// </summary>
public static class PromptBuilder
{
    /// <summary>把单条标注文字化，包含类型、坐标与文字全文。</summary>
    public static string Describe(AnnotationDto a) => a.Kind switch
    {
        AnnoKind.Stroke => $"[笔迹] {a.Points?.Count ?? 0} 点" +
            (a.Points is { Count: > 0 } ? $"，起 ({a.Points[0].X:F0},{a.Points[0].Y:F0})" : ""),
        AnnoKind.Text => $"[文字] 位于 ({a.Pos?.X:F0},{a.Pos?.Y:F0})，字号 {a.FontSize:F0}，内容：{a.Text}",
        _ => $"[{a.Kind}] ({a.Start?.X:F0},{a.Start?.Y:F0}) → ({a.End?.X:F0},{a.End?.Y:F0})",
    };

    private static string Compose(IReadOnlyList<AnnotationDto> annos, string? notes)
    {
        var sb = new StringBuilder();
        sb.AppendLine($"本页共有 {annos.Count} 条用户标注：");
        for (int i = 0; i < annos.Count; i++)
            sb.AppendLine($"{i + 1}. {Describe(annos[i])}");
        sb.AppendLine();
        sb.AppendLine("本页备注（讲稿/批注文字）：");
        sb.AppendLine(string.IsNullOrWhiteSpace(notes) ? "（无）" : notes);
        return sb.ToString();
    }

    /// <summary>管线 A：标注 → 语义摘要。</summary>
    public static (string system, string user) BuildSemantic(
        IReadOnlyList<AnnotationDto> annos, string? notes)
        => ("你是文档标注语义化助手。请把用户在本页的标注整理为结构化语义摘要：逐条说明标注类型、位置、可能指向的内容，并结合备注归纳本页要点。用中文、条目化输出，不要臆造未出现的信息。",
            Compose(annos, notes));

    /// <summary>管线 C-问答：标注 + 备注 + 用户问题。</summary>
    public static (string system, string user) BuildQa(
        IReadOnlyList<AnnotationDto> annos, string? notes, string question)
        => ("你是文档答疑助手。请仅依据本页标注与备注回答问题；若信息不足，明确说明「根据现有标注无法确定」，不要编造。用中文。",
            Compose(annos, notes) + "\n用户问题：" + question);

    /// <summary>管线 C-批改：依据对勾/叉/波浪线/圈注给出批改反馈。</summary>
    public static (string system, string user) BuildGrading(
        IReadOnlyList<AnnotationDto> annos, string? notes)
        => ("你是批改老师。请依据本页标注（对勾=认可、叉=错误、波浪线=需复查、圈注/文字=重点）判断正误与疑点，给出「总体评价 + 逐条批改 + 修改建议」三段式中文反馈。",
            Compose(annos, notes));

    /// <summary>管线 B：语义 → 标注。要求模型只回一个 JSON 数组。</summary>
    public static (string system, string user) BuildAnnotationGeneration(
        string instruction, int width, int height)
        => ("你是标注生成助手。根据自然语言指令在给定画布上产出标注，只输出一个 JSON 数组，不要任何解释文字。每个元素字段：kind(Stroke/Arrow/Rect/Circle/Line/Check/Cross/Wave/Text 之一)、start/end(形状，{\"x\":0,\"y\":0} 对象)、pos(文字)、points(笔迹,[{\"x\":0,\"y\":0},...])、text(文字内容)、size(线宽)、fontSize(字号)。坐标必须在画布范围内。",
            $"画布尺寸：宽 {width} DIP，高 {height} DIP，原点左上，x∈[0,{width}]，y∈[0,{height}]。\n" +
            $"指令：{instruction}\n只返回 JSON 数组：");

    /// <summary>Phase 4 P1：标注 + 备注 + 幻灯片标题 → 讲解要点（每行一条）。</summary>
    public static (string system, string user) BuildKeyPoints(
        IReadOnlyList<AnnotationDto> annos, string? notes, string? slideTitle)
        => ("你是讲课助手。请依据本页(幻灯片)标注与备注，生成 3-6 条可直接口述的讲解要点，中文，每行一条，除行首序号外不要多余格式。",
            (string.IsNullOrWhiteSpace(slideTitle) ? "" : $"当前页标题：{slideTitle}\n")
            + Compose(annos, notes));
}
