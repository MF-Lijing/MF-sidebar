using System.Text.Json.Serialization;

namespace MFSidebar.Core.Lecture;

/// <summary>
/// 讲课增强配置（Phase 4）。全部落 exe 同目录 lecture.json，随 U 盘带走，
/// 绝不写注册表（换电脑不丢）。讲义目录本地优先；LectureUrl 仅作可选书签，默认不联网。
/// </summary>
public sealed class LectureConfig
{
    /// <summary>讲义根目录（本地路径，优先 U 盘内目录或用户显式指定）。</summary>
    public string LectureDir { get; set; } = "";

    /// <summary>可选在线链接库（GitHub Pages/Release）；现场可能无网，默认空且不使用。</summary>
    public string LectureUrl { get; set; } = "";

    /// <summary>讲课总时长（分钟）。</summary>
    public int TotalMinutes { get; set; } = 45;

    /// <summary>聚光灯半径（DIP）。</summary>
    public double SpotlightRadius { get; set; } = 160;

    /// <summary>聚光灯暗罩不透明度（0..1）。</summary>
    public double DimOpacity { get; set; } = 0.55;

    /// <summary>激光笔红点直径（DIP）。</summary>
    public double LaserPointSize { get; set; } = 6;

    /// <summary>聚光灯/激光笔是否同步指示到除主讲屏外的其它屏幕（投影屏）。</summary>
    public bool ProjectionEnabled { get; set; } = false;

    /// <summary>讲义文件白名单（分号分隔）。</summary>
    public string FileWhitelist { get; set; } = "*.html;*.htm;*.pptx;*.ppt;*.pdf";

    [JsonIgnore]
    public bool Configured => !string.IsNullOrWhiteSpace(LectureDir);
}
