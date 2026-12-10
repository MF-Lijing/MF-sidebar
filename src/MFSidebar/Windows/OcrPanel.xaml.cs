using System.Windows;
using MFSidebar.Core.Capture;
using MFSidebar.Core.Native;

namespace MFSidebar.Windows;

public partial class OcrPanel : Window
{
    private readonly PinService _pin;
    private NativeBitmap? _bitmap;

    public OcrPanel(OcrResult result, NativeBitmap? bitmap, int pinX, int pinY, PinService pin)
    {
        InitializeComponent();
        _pin = pin;
        _bitmap = bitmap;
        PinX = pinX;
        PinY = pinY;
        ResultText.Text = result.Text;
        StatusText.Text = $"{result.Lines.Count} 行 · 检测 {result.FindMilliseconds:F0} ms · 识别 {result.ReadMilliseconds:F0} ms";
    }

    private int PinX { get; }
    private int PinY { get; }

    private void Copy_Click(object sender, RoutedEventArgs e)
        => Clipboard.SetText(ResultText.Text);

    private void Pin_Click(object sender, RoutedEventArgs e)
    {
        if (_bitmap == null)
        {
            MessageBox.Show(this, "当前没有可钉住的截图。", "MF-sidebar", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }
        try
        {
            _pin.Pin(_bitmap, PinX, PinY, atCursor: false);
            _bitmap = null;
            Close();
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, ex.Message, "MF-sidebar 钉图", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    private void Close_Click(object sender, RoutedEventArgs e) => Close();

    protected override void OnClosed(EventArgs e)
    {
        _bitmap?.Dispose();
        _bitmap = null;
        base.OnClosed(e);
    }
}
