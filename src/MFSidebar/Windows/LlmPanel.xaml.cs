using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using MFSidebar.Core.Llm;
using MFSidebar.Llm;

namespace MFSidebar.Windows;

/// <summary>
/// AI 批注面板（仅主讲屏可见）：配置 OpenAI 兼容端点、触发三条 LLM 管线、显示回答。
/// 具体逻辑委托 LlmController；async void 处理器内部统一 try/catch，忙时禁用动作按钮。
/// </summary>
public partial class LlmPanel : Window
{
    private readonly LlmController _controller;
    private CancellationTokenSource? _cts;
    private bool _busy;

    public LlmPanel(LlmController controller)
    {
        InitializeComponent();
        _controller = controller;
        RefreshConfig();
        RefreshStatus();
    }

    /// <summary>外部（悬浮球菜单）触发语义摘要时直接调用。</summary>
    public void RunSemantic() => _ = RunAsync(ct => _controller.GenerateSemanticAsync(ct), "正在生成语义摘要…");

    public void SetAnswer(string text) => AnswerBox.Text = text ?? "";

    public void SetStatus(string text) => StatusText.Text = text;

    public void RefreshStatus()
    {
        if (_busy) return;
        string? err = _controller.ConfigStorageError;
        var cfg = _controller.Config();
        string session = _controller.SessionActive ? "会话进行中" : "未开始文档会话（AI 功能需先开始会话）";
        StatusText.Text = err is null
            ? $"{session} · {(cfg.IsConfigured ? "LLM 已配置" : "LLM 未配置")} · 配置文件：{LlmConfigStore.ConfigPath}"
            : $"⚠ 配置目录不可写：{err}（请换可写 U 盘或设置 MF_LLM_CONFIG）";
    }

    private void RefreshConfig()
    {
        var cfg = _controller.Config();
        BaseUrlBox.Text = cfg.BaseUrl;
        ModelBox.Text = cfg.Model;
        TimeoutBox.Text = cfg.TimeoutSeconds.ToString();
        IncludeSnapshotBox.IsChecked = cfg.IncludeSnapshot;
        // 密钥不回填明文：来自环境变量时给出提示，否则留空由用户按需重填。
        ApiKeyBox.Password = "";
        ApiKeyBox.ToolTip = cfg.ApiKeyFromEnv
            ? "密钥由环境变量 MF_LLM_API_KEY 提供，保存时不会写入文件；要改用其它密钥可直接输入。"
            : "留空则沿用已保存密钥；也可设置环境变量 MF_LLM_API_KEY（不写入文件）。";
    }

    private void SaveConfig_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            var cfg = _controller.Config();
            cfg.BaseUrl = BaseUrlBox.Text.Trim();
            cfg.Model = ModelBox.Text.Trim();
            if (int.TryParse(TimeoutBox.Text.Trim(), out int sec) && sec > 0) cfg.TimeoutSeconds = sec;
            cfg.IncludeSnapshot = IncludeSnapshotBox.IsChecked == true;
            // 只有用户显式输入了新密钥才覆盖；否则保留已有/环境变量密钥，绝不写空串覆盖 env。
            if (ApiKeyBox.SecurePassword.Length > 0)
            {
                cfg.ApiKey = new System.Net.NetworkCredential("", ApiKeyBox.SecurePassword).Password;
                cfg.ApiKeyFromEnv = false;
            }
            _controller.SaveConfig(cfg);
            ApiKeyBox.Password = "";
            SetStatus("配置已保存到 exe 同目录 llm.json（随 U 盘带走）。");
        }
        catch (Exception ex)
        {
            SetStatus("保存配置失败：" + ex.Message);
        }
    }

    private async Task RunAsync(Func<CancellationToken, Task<string>> action, string busyLabel)
    {
        if (_busy) return;
        _busy = true;
        SetBusy(true, busyLabel);
        _cts = new CancellationTokenSource();
        try
        {
            string result = await action(_cts.Token);
            SetAnswer(result);
            SetStatus("完成。");
        }
        catch (Exception ex) when (ex is OperationCanceledException ||
                                   (ex is LlmException le && le.Kind == LlmErrorKind.Cancelled))
        {
            SetStatus("已取消。");
        }
        catch (Exception ex)
        {
            SetStatus("失败：" + ex.Message);
        }
        finally
        {
            _cts.Dispose();
            _cts = null;
            _busy = false;
            SetBusy(false, null);
        }
    }

    private void SetBusy(bool busy, string? status)
    {
        BtnSemantic.IsEnabled = !busy;
        BtnQa.IsEnabled = !busy;
        BtnGrading.IsEnabled = !busy;
        BtnGenerate.IsEnabled = !busy;
        BtnClear.IsEnabled = !busy;
        SaveConfigBtn.IsEnabled = !busy;
        BtnCancel.IsEnabled = busy;
        if (status != null) StatusText.Text = status;
    }

    private void Semantic_Click(object sender, RoutedEventArgs e)
        => _ = RunAsync(ct => _controller.GenerateSemanticAsync(ct), "正在生成语义摘要…");

    private void Qa_Click(object sender, RoutedEventArgs e)
        => _ = RunAsync(ct => _controller.GenerateQaAsync(InputBox.Text, ct), "正在回答…");

    private void Grading_Click(object sender, RoutedEventArgs e)
        => _ = RunAsync(ct => _controller.GenerateGradingAsync(ct), "正在批改…");

    private void Generate_Click(object sender, RoutedEventArgs e)
        => _ = RunAsync(ct => _controller.GenerateAnnotationsAsync(InputBox.Text, ct), "正在生成 AI 层标注…");

    private void Clear_Click(object sender, RoutedEventArgs e)
    {
        SetStatus(_controller.ClearGenerated());
    }

    private void Copy_Click(object sender, RoutedEventArgs e)
    {
        if (string.IsNullOrWhiteSpace(AnswerBox.Text)) { SetStatus("回答为空，无可复制内容。"); return; }
        try { Clipboard.SetText(AnswerBox.Text); SetStatus("回答已复制到剪贴板。"); }
        catch (Exception ex) { SetStatus("复制失败：" + ex.Message); }
    }

    private void WriteNotes_Click(object sender, RoutedEventArgs e)
    {
        if (string.IsNullOrWhiteSpace(AnswerBox.Text)) { SetStatus("回答为空，未写入备注。"); return; }
        try { _controller.AppendAnswerToNotes(AnswerBox.Text); SetStatus("回答已追加写入本页备注。"); }
        catch (Exception ex) { SetStatus("写入备注失败：" + ex.Message); }
    }

    private void Cancel_Click(object sender, RoutedEventArgs e)
    {
        try { _cts?.Cancel(); SetStatus("正在取消…"); }
        catch (Exception ex) { SetStatus("取消失败：" + ex.Message); }
    }

    private void Close_Click(object sender, RoutedEventArgs e)
    {
        try { _cts?.Cancel(); } catch { }
        Close();
    }
}
