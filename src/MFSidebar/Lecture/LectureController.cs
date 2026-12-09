using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Threading;
using MFSidebar.Core.Display;
using MFSidebar.Core.Lecture;
using MFSidebar.Core.Llm;
using MFSidebar.Documents;
using MFSidebar.Llm;
using MFSidebar.Windows;

namespace MFSidebar.Lecture;

/// <summary>
/// Phase 4 讲课增强编排（宿主层）：讲义两层列表、计时、聚光灯/激光笔、讲解要点(P1)。
/// 全部配置落 exe 同目录 lecture.json（U 盘便携）；打开讲义交系统默认程序、失败仅降级提示，绝不锁死。
/// 通用 LLM 问答复用 Phase 3 LlmController.AskAsync；未配置时讲解要点给出中文降级提示。
/// 聚光灯/激光笔改由独立穿透指示窗口（LectureIndicatorService）承载：开关即自动显示并跟随鼠标，
/// 不依赖标注覆盖层的展开/穿透状态，浏览器交互不受影响。
/// </summary>
public sealed class LectureController
{
    private readonly SessionController _session;
    private readonly LlmController? _llm;
    private readonly OverlayWindow _overlay;
    private readonly LectureIndicatorService _indicator;
    private readonly LectureTimerState _timer = new();
    private readonly DispatcherTimer _tick;
    private LectureConfig _config;
    private List<CueCard> _cards = new();

    /// <summary>计时/列表状态变化，面板订阅后刷新显示。</summary>
    public event Action? StateChanged;

    public LectureController(SessionController session, LlmController? llm, OverlayWindow overlay)
    {
        _session = session;
        _llm = llm;
        _overlay = overlay;
        _config = LectureConfigStore.Load();
        _timer.TotalMinutes = _config.TotalMinutes > 0 ? _config.TotalMinutes : 45;
        _indicator = new LectureIndicatorService(() =>
        {
            try { return DpiHelper.Scale(DpiHelper.GetDpi(_overlay.Handle)); }
            catch { return 1.0; }
        });
        ApplyCanvasConfig();
        _indicator.ApplyConfig(_config);

        _tick = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
        _tick.Tick += (_, _) =>
        {
            _timer.Tick(TimeSpan.FromSeconds(1));
            StateChanged?.Invoke();
        };
        RefreshCards();
    }

    public LectureConfig Config() => _config;

    public string? StorageError => LectureConfigStore.ProbeWritable();

    public IReadOnlyList<CueCard> Cards => _cards;

    public LectureTimerState Timer => _timer;

    /// <summary>指示层聚光灯/激光笔开关态（供面板复选框与右键菜单同步）。</summary>
    public bool SpotlightOn => _indicator.SpotlightOn;
    public bool LaserOn => _indicator.LaserOn;
    public bool ProjectionOn => _indicator.ProjectionOn;
    public string IndicatorStatus() => _indicator.Status();

    public void SaveConfig(LectureConfig cfg)
    {
        _config = cfg;
        LectureConfigStore.Save(cfg);
        _timer.TotalMinutes = cfg.TotalMinutes > 0 ? cfg.TotalMinutes : 45;
        ApplyCanvasConfig();
        _indicator.ApplyConfig(cfg);
        RefreshCards();
        StateChanged?.Invoke();
    }

    /// <summary>重建两层提示卡列表：目录白名单文件 + 可选 cue-cards.md，合并去重。</summary>
    public string RefreshCards()
    {
        var list = CueCardService.Build(_config.LectureDir, _config.FileWhitelist);
        string md = _config.Configured
            ? Path.Combine(_config.LectureDir, "cue-cards.md")
            : "";
        if (md.Length > 0 && File.Exists(md))
            list = CueCardService.Merge(list.Concat(CueCardService.LoadMarkdown(md)));
        _cards = list;

        int files = _cards.Select(c => c.FileName).Where(f => !string.IsNullOrEmpty(f)).Distinct().Count();
        int slides = _cards.Count(c => c.IsHtmlSlide);
        return _config.Configured
            ? $"已载入 {_cards.Count} 张提示卡（{files} 个讲义文件、{slides} 张页级卡）。目录：{_config.LectureDir}"
            : "尚未设置讲义目录：点「配置讲义目录…」选择存放 HTML/PPT/PDF 的文件夹（本地优先，随 U 盘带走）。";
    }

    /// <summary>
    /// 打开讲义文件：交系统默认浏览器/PowerPoint/阅读器，工具不渲染、不解析内容。
    /// 缺失程序时仅返回中文提示（审阅决议：不抛异常、不弹阻断框、不锁死其余功能）。
    /// </summary>
    public string OpenCard(CueCard? card)
    {
        if (card is null || string.IsNullOrEmpty(card.FileName))
            return "该卡片没有对应的讲义文件。";
        if (!_config.Configured) return "请先配置讲义目录。";
        string full;
        try { full = Path.GetFullPath(Path.Combine(_config.LectureDir, card.FileName)); }
        catch (Exception ex) { return "路径无效：" + ex.Message; }
        if (!LectureDeckIndex.IsUnderDirectory(_config.LectureDir, full))
            return "该文件不在讲义目录内，已拒绝打开（路径安全）。";
        if (!File.Exists(full)) return "文件不存在，请手动确认：" + full;
        try
        {
            // HTML/HTM 显式启动现代浏览器（绕开 .html 常关联的已退役 IE），仍不内嵌渲染；
            // PPT/PDF 或本机无浏览器时回退系统默认关联（PowerPoint / 阅读器）。
            string? browser = LectureBrowser.Resolve(full);
            if (browser is not null)
            {
                var psi = new ProcessStartInfo(browser) { UseShellExecute = false };
                psi.ArgumentList.Add(full);
                Process.Start(psi);
                string via = "已用 " + Path.GetFileName(browser) + " 打开：" + card.FileName +
                             "（在系统浏览器窗口查看；工具不内嵌浏览器、不渲染讲义）。";
                Log(via);
                return via;
            }
            Process.Start(new ProcessStartInfo(full) { UseShellExecute = true });
            string shell = "已交给系统默认程序打开：" + card.FileName + "（工具不解析其内容）。";
            Log(shell);
            return shell;
        }
        catch (Exception ex)
        {
            string fail = "未找到可打开该文件的程序，请手动双击：" + full + "（" + ex.Message + "）";
            Log(fail);
            return fail;
        }
    }

    /// <summary>把打开结果写入 exe 同目录日志（U 盘便携），便于现场诊断「点了没反应」。</summary>
    private static void Log(string msg)
    {
        try
        {
            File.AppendAllText(
                Path.Combine(AppContext.BaseDirectory, "mfs_log.txt"),
                $"{DateTime.Now:HH:mm:ss.fff} LectureOpen {msg}{Environment.NewLine}");
        }
        catch { /* 日志失败绝不影响打开讲义 */ }
    }

    // ---------- 计时 ----------
    public void StartTimer() { _timer.Start(); if (!_tick.IsEnabled) _tick.Start(); StateChanged?.Invoke(); }
    public void PauseTimer() { _timer.Pause(); StateChanged?.Invoke(); }
    public void ResetTimer() { _timer.Reset(); StateChanged?.Invoke(); }
    public void StopTimer() { if (_tick.IsEnabled) _tick.Stop(); }
    public string TimerText() => (_timer.Running ? "▶ " : "⏸ ") + _timer.RemainingText();

    // ---------- 聚光灯 / 激光笔：委托独立穿透指示窗口（开关即自动显示并跟随鼠标）----------
    public void SetSpotlight(bool on)
    {
        _indicator.SetSpotlight(on);
        StateChanged?.Invoke();
    }

    public void SetLaser(bool on)
    {
        _indicator.SetLaser(on);
        StateChanged?.Invoke();
    }

    /// <summary>投影屏同步指示开关（选项 2），立即生效并持久化到 lecture.json。</summary>
    public void ForceProjection(bool on)
    {
        _indicator.ForceProjection(on);
        _config.ProjectionEnabled = on;
        try { LectureConfigStore.Save(_config); } catch { /* 保存失败不影响本次开关 */ }
        StateChanged?.Invoke();
    }

    /// <summary>关机：停计时与轮询、关闭全部指示窗口（App.OnExit 调用）。</summary>
    public void Shutdown()
    {
        StopTimer();
        _indicator.Shutdown();
    }

    // ---------- P1：标注生成讲解要点（复用 Phase 3 通用问答）----------
    public async Task<string> GenerateKeyPointsAsync(string? slideTitle, CancellationToken ct = default)
    {
        if (_llm is null) return "AI 模块未启用，无法生成讲解要点。";
        try
        {
            var (annos, notes, _, _) = _session.CurrentPageContext();
            var (sys, usr) = PromptBuilder.BuildKeyPoints(annos, notes, slideTitle);
            string raw = await _llm.AskAsync(sys, usr, ct);
            var points = LlmResultParser.ParseKeyPoints(raw);
            return points.Count == 0 ? raw : string.Join("\n", points.Select((p, i) => $"{i + 1}. {p}"));
        }
        catch (LlmException le) when (le.Kind == LlmErrorKind.NotConfigured)
        {
            return "LLM 未配置：请在 AI 面板填写 BaseUrl/Model，或设置环境变量 MF_LLM_BASE_URL / MF_LLM_MODEL / MF_LLM_API_KEY。" +
                   "讲解要点可稍后启用，其余讲课功能不受影响。";
        }
        catch (Exception ex)
        {
            return "生成讲解要点失败（已降级，不影响其它讲课功能）：" + ex.Message;
        }
    }

    public string AppendKeyPointsToNotes(string text)
    {
        if (string.IsNullOrWhiteSpace(text)) return "要点为空，未写入备注。";
        if (!_session.Active) return "请先开始文档会话，才能写入本页备注。";
        _session.AppendToNotes(text);
        return "讲解要点已写入本页备注。";
    }

    private void ApplyCanvasConfig()
    {
        // 覆盖层画布仍保留同样的半径/暗度/红点配置：其 ExportSnapshot 的临时关闭守卫照旧有效，
        // 且旧标注绘制零回归；真正显示的聚光灯/红点由 _indicator 的独立窗口承载。
        var c = _overlay.Canvas;
        c.SpotlightRadius = _config.SpotlightRadius > 0 ? _config.SpotlightRadius : 160;
        c.DimOpacity = _config.DimOpacity;
        c.LaserPointSize = _config.LaserPointSize > 0 ? _config.LaserPointSize : 6;
    }
}
