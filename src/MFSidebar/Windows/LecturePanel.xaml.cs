using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using Microsoft.Win32;
using MFSidebar.Core.Lecture;
using MFSidebar.Lecture;

namespace MFSidebar.Windows;

/// <summary>
/// 讲课增强面板（仅主讲屏可见）：讲义两层列表、计时进度、聚光灯/激光笔、讲解要点(P1)。
/// 全部逻辑委托 LectureController；async void 处理器内部统一 try/catch，绝不把异常抛到 UI。
/// </summary>
public partial class LecturePanel : Window
{
    private readonly LectureController _controller;
    private CancellationTokenSource? _cts;
    private bool _busy;
    private bool _syncing;
    // Refresh/FillDeckList 会程序化改 ItemsSource/SelectedIndex，期间抑制「选中即打开」，避免刷新弹浏览器。
    private bool _suppressDeckOpen;

    public LecturePanel(LectureController controller)
    {
        InitializeComponent();
        _controller = controller;
        _controller.StateChanged += OnStateChanged;
        // 关闭面板只取消进行中的请求并解订阅；计时器继续跑（关面板去讲课是正常流程），
        // 由 App.OnExit 统一 StopTimer。
        Closed += (_, _) => { _controller.StateChanged -= OnStateChanged; try { _cts?.Cancel(); } catch { } };
        Refresh();
    }

    /// <summary>外部（悬浮球菜单）触发时刷新并显示即时消息。</summary>
    public void Refresh(string? message = null)
    {
        var cfg = _controller.Config();
        TxtDir.Text = cfg.Configured ? cfg.LectureDir : "（未设置；点右侧「配置讲义目录…」）";
        string status = _controller.RefreshCards();
        FillDeckList();
        RefreshTimer();
        SyncToggles();
        string? err = _controller.StorageError;
        string indicator = _controller.IndicatorStatus();
        StatusText.Text = err is not null
            ? $"⚠ 配置目录不可写：{err}（请换可写 U 盘或设置 MF_LECTURE_CONFIG）"
            : $"{message ?? status}  {indicator}";
        if (message != null) SetStatus($"{message}  {indicator}");
    }

    public void SetStatus(string text) => StatusText.Text = text;

    /// <summary>把右键菜单改动的聚光灯/激光笔开关态同步回面板复选框（避免触发 Changed 回环）。</summary>
    public void SyncToggles()
    {
        _syncing = true;
        ChkSpotlight.IsChecked = _controller.SpotlightOn;
        ChkLaser.IsChecked = _controller.LaserOn;
        ChkProjection.IsChecked = _controller.ProjectionOn;
        _syncing = false;
    }

    private void FillDeckList()
    {
        var names = _controller.Cards
            .Select(c => c.FileName)
            .Where(f => !string.IsNullOrEmpty(f))
            .Distinct()
            .OrderBy(f => f)
            .ToList();
        int prev = DeckList.SelectedIndex;
        _suppressDeckOpen = true;
        try
        {
            DeckList.ItemsSource = names;
            if (prev >= 0 && prev < names.Count) DeckList.SelectedIndex = prev;
            else if (names.Count > 0) DeckList.SelectedIndex = 0;
        }
        finally { _suppressDeckOpen = false; }
        FillCardList();
    }

    private void FillCardList()
    {
        string? deck = DeckList.SelectedItem as string;
        var cards = _controller.Cards
            .Where(c => deck == null || c.FileName == deck)
            .ToList();
        CardList.ItemsSource = cards;
        if (cards.Count > 0) CardList.SelectedIndex = 0;
        else CardBody.Text = "";
    }

    private void OnStateChanged() => RefreshTimer();

    private void RefreshTimer()
    {
        var t = _controller.Timer;
        TimerProgress.Value = t.Progress;
        TimerLabel.Text = _controller.TimerText();
        TimerHint.Text = t.Expired ? "时间到" : (t.IsWarning ? "即将结束" : "");
    }

    // ---------- 列表交互 ----------
    private void DeckList_SelectionChanged(object sender, System.Windows.Controls.SelectionChangedEventArgs e)
    {
        FillCardList();
        // 选中①即自动用系统浏览器打开（用户 m0930 选择）。刷新引起的程序化选中已被抑制。
        if (!_suppressDeckOpen) OpenSelectedDeck();
    }

    private void CardList_SelectionChanged(object sender, System.Windows.Controls.SelectionChangedEventArgs e)
        => CardBody.Text = (CardList.SelectedItem as CueCard)?.Body ?? "";

    private void Refresh_Click(object sender, RoutedEventArgs e)
        => Refresh("已刷新讲义列表（不会自动打开讲义）。");

    private void OpenDeck_Click(object sender, RoutedEventArgs e) => OpenSelectedDeck();

    /// <summary>打开①当前选中的讲义文件，并把结果写入状态行。</summary>
    private void OpenSelectedDeck()
    {
        string? deck = DeckList.SelectedItem as string;
        if (string.IsNullOrEmpty(deck)) { SetStatus("请先在左侧选择一个讲义文件。"); return; }
        var fileCard = new CueCard { FileName = deck };
        SetStatus(_controller.OpenCard(fileCard));
    }

    // ---------- 配置讲义目录 ----------
    private void ConfigDir_Click(object sender, RoutedEventArgs e)
    {
        // 沿用本工程已验证的 SaveFileDialog 取目录技巧（不引入未验证的 OpenFolderDialog）。
        var dlg = new SaveFileDialog
        {
            Title = "在讲义所在文件夹里点“保存”即可（文件名仅用于定位文件夹）",
            Filter = "定位文件夹 (*.folder)|*.folder",
            FileName = "选择此文件夹.folder"
        };
        if (dlg.ShowDialog() != true) return;
        string? dir = Path.GetDirectoryName(dlg.FileName);
        if (string.IsNullOrEmpty(dir)) return;
        try
        {
            var cfg = _controller.Config();
            cfg.LectureDir = dir;
            _controller.SaveConfig(cfg);
            Refresh("讲义目录已保存到 exe 同目录 lecture.json（随 U 盘带走）。");
        }
        catch (Exception ex) { SetStatus("保存讲义目录失败：" + ex.Message); }
    }

    // ---------- 计时 ----------
    private void Start_Click(object sender, RoutedEventArgs e) { _controller.StartTimer(); RefreshTimer(); }
    private void Pause_Click(object sender, RoutedEventArgs e) { _controller.PauseTimer(); RefreshTimer(); }
    private void Reset_Click(object sender, RoutedEventArgs e) { _controller.ResetTimer(); RefreshTimer(); }

    // ---------- 聚光灯 / 激光笔 ----------
    private void Spotlight_Changed(object sender, RoutedEventArgs e)
    {
        if (_syncing) return;
        _controller.SetSpotlight(ChkSpotlight.IsChecked == true);
    }

    private void Laser_Changed(object sender, RoutedEventArgs e)
    {
        if (_syncing) return;
        _controller.SetLaser(ChkLaser.IsChecked == true);
    }

    private void Projection_Changed(object sender, RoutedEventArgs e)
    {
        if (_syncing) return;
        _controller.ForceProjection(ChkProjection.IsChecked == true);
        SetStatus(_controller.IndicatorStatus());
    }

    // ---------- P1 讲解要点 ----------
    private async void KeyPoints_Click(object sender, RoutedEventArgs e)
    {
        if (_busy) return;
        _busy = true;
        BtnKeyPoints.IsEnabled = false;
        BtnWriteNotes.IsEnabled = false;
        _cts = new CancellationTokenSource();
        SetStatus("正在生成讲解要点…");
        try
        {
            string? title = (CardList.SelectedItem as CueCard)?.Title;
            string result = await _controller.GenerateKeyPointsAsync(title, _cts.Token);
            KeyPointsBox.Text = result;
            SetStatus("讲解要点已生成。");
        }
        catch (Exception ex) { SetStatus("生成讲解要点失败：" + ex.Message); }
        finally
        {
            _cts.Dispose();
            _cts = null;
            _busy = false;
            BtnKeyPoints.IsEnabled = true;
            BtnWriteNotes.IsEnabled = true;
        }
    }

    private void WriteNotes_Click(object sender, RoutedEventArgs e)
        => SetStatus(_controller.AppendKeyPointsToNotes(KeyPointsBox.Text));

    private void Close_Click(object sender, RoutedEventArgs e) => Close();
}
