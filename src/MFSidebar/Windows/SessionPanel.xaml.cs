using System.Windows;
using MFSidebar.Documents;

namespace MFSidebar.Windows;

/// <summary>
/// 文档会话信息面板（仅主讲屏可见）：显示会话状态、登记/切换页、导出批注副本。
/// 具体逻辑委托 SessionController；本窗口只做展示与转发。
/// </summary>
public partial class SessionPanel : Window
{
    private readonly SessionController _controller;

    /// <summary>请求宿主选择导出目录（文件夹对话框由 App 负责）。</summary>
    public event Action? ExportRequested;

    public SessionPanel(SessionController controller)
    {
        InitializeComponent();
        _controller = controller;
        Refresh();
    }

    public void Refresh()
    {
        InfoText.Text = _controller.InfoText();
        StatusText.Text = _controller.Active
            ? "自动保存已开启（每 1 秒）· 切换页面后标注留在对应页"
            : "当前无进行中的会话";
    }

    private void Register_Click(object sender, RoutedEventArgs e)
    {
        _controller.RegisterPage(false);
        Refresh();
    }

    private void ForceNew_Click(object sender, RoutedEventArgs e)
    {
        _controller.RegisterPage(true);
        Refresh();
    }

    private void Export_Click(object sender, RoutedEventArgs e)
        => ExportRequested?.Invoke();

    private void Close_Click(object sender, RoutedEventArgs e) => Close();
}
