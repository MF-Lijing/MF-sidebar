using System.Windows;
using MFSidebar.Documents;

namespace MFSidebar.Windows;

/// <summary>
/// 文档会话面板（仅主讲屏可见）：上方只读状态、中间可编辑「本页备注」、下方操作按钮。
/// 具体逻辑委托 SessionController；本窗口只做展示与转发。
/// </summary>
public partial class SessionPanel : Window
{
    private readonly SessionController _controller;
    private bool _loadingNotes;

    /// <summary>请求宿主选择导出目录（文件夹对话框由 App 负责）。</summary>
    public event Action? ExportRequested;

    public SessionPanel(SessionController controller)
    {
        InitializeComponent();
        _controller = controller;
        Refresh();
    }

    /// <summary>刷新状态信息与当前页备注。</summary>
    public void Refresh()
    {
        InfoText.Text = _controller.InfoText();
        StatusText.Text = _controller.Active
            ? "自动保存已开启（每 1 秒）· 切换页面后标注与备注留在对应页"
            : "当前无进行中的会话";

        // 程序化加载备注时不触发 TextChanged，避免把旧页文字写进新页。
        _loadingNotes = true;
        NotesBox.Text = _controller.CurrentNotes();
        _loadingNotes = false;
    }

    /// <summary>外部（悬浮球菜单）触发登记后，显示明确的状态文字。</summary>
    public void SetStatus(string message) => StatusText.Text = message;

    private void NotesBox_TextChanged(object sender, System.Windows.Controls.TextChangedEventArgs e)
    {
        if (_loadingNotes) return;
        _controller.SetNotes(NotesBox.Text);
    }

    private void Register_Click(object sender, RoutedEventArgs e)
    {
        string result = _controller.RegisterPage(false);
        Refresh();
        StatusText.Text = result;
    }

    private void ForceNew_Click(object sender, RoutedEventArgs e)
    {
        string result = _controller.RegisterPage(true);
        Refresh();
        StatusText.Text = result;
    }

    private void Export_Click(object sender, RoutedEventArgs e)
        => ExportRequested?.Invoke();

    private void Close_Click(object sender, RoutedEventArgs e) => Close();
}
