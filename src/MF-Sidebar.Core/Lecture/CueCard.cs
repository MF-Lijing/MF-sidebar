namespace MFSidebar.Core.Lecture;

/// <summary>讲稿提示卡（Core 纯数据）。两层列表：第 1 层按讲义文件，第 2 层按 slide/页。</summary>
public sealed class CueCard
{
    public string CardId { get; set; } = "";
    public string Title { get; set; } = "";
    public string Body { get; set; } = "";
    /// <summary>所属讲义文件名：第 1 层分组键；非 HTML 文件卡片也用它显示来源。</summary>
    public string FileName { get; set; } = "";
    /// <summary>是否解析出页级内容（HTML deck 的 slide 卡为 true，普通文件卡为 false）。</summary>
    public bool IsHtmlSlide { get; set; }

    public string Label => string.IsNullOrEmpty(FileName) ? Title : $"{Title}（{FileName}）";
}
