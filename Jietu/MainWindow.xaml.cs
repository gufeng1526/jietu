using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media.Imaging;
using Microsoft.Win32;

namespace Jietu;

public partial class MainWindow : Window
{
    private const int HotkeyId = 1;
    private const int WmHotkey = 0x0312;
    private const uint ModAlt = 0x0001;
    private const uint VkA = 0x41;
    private HwndSource? _source;
    private bool _capturing;

    [DllImport("user32.dll", SetLastError = true)] private static extern bool RegisterHotKey(IntPtr hwnd, int id, uint modifiers, uint key);
    [DllImport("user32.dll")] private static extern bool UnregisterHotKey(IntPtr hwnd, int id);

    public MainWindow() => InitializeComponent();

    private void Window_Loaded(object sender, RoutedEventArgs e)
    {
        _source = HwndSource.FromHwnd(new WindowInteropHelper(this).Handle);
        _source.AddHook(WndProc);
        RegisterStartup();
        if (!RegisterHotKey(_source.Handle, HotkeyId, ModAlt, VkA))
            MessageBox.Show("Alt+A 无法注册，可能正被其他程序占用。", "快捷键不可用", MessageBoxButton.OK, MessageBoxImage.Information);
        Hide();
    }

    private static void RegisterStartup()
    {
        var path = Environment.ProcessPath;
        if (string.IsNullOrWhiteSpace(path) || !string.Equals(System.IO.Path.GetFileName(path), "Jietu.exe", StringComparison.OrdinalIgnoreCase)) return;
        using var key = Registry.CurrentUser.CreateSubKey("Software\\Microsoft\\Windows\\CurrentVersion\\Run");
        key?.SetValue("Jietu", $"\"{path}\"");
    }

    private void Window_Closed(object? sender, EventArgs e)
    {
        if (_source is not null) { UnregisterHotKey(_source.Handle, HotkeyId); _source.RemoveHook(WndProc); }
    }

    private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (msg == WmHotkey && wParam.ToInt32() == HotkeyId) { StartCapture(); handled = true; }
        return IntPtr.Zero;
    }

    private void StartCapture_Click(object sender, RoutedEventArgs e) => StartCapture();

    private void StartCapture()
    {
        if (_capturing) return;
        _capturing = true;
        Opacity = 0;
        Hide();
        Dispatcher.BeginInvoke(async () =>
        {
            try
            {
                // 等待窗口从 DWM 合成画面中完全移除，避免把隐藏过程的半透明残影截进去。
                await Task.Delay(16);
                WindowPicker.DwmFlush();
                var bounds = System.Windows.Forms.Screen.PrimaryScreen!.Bounds;
                var windows = WindowPicker.Snapshot(bounds);
                using var bitmap = new Bitmap(bounds.Width, bounds.Height, PixelFormat.Format32bppRgb);
                using (var graphics = Graphics.FromImage(bitmap))
                    graphics.CopyFromScreen(bounds.Location, System.Drawing.Point.Empty, bounds.Size);
                using var stream = new MemoryStream();
                bitmap.Save(stream, ImageFormat.Png);
                stream.Position = 0;
                var screen = BitmapFrame.Create(stream, BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad);
                var overlay = new CaptureWindow(screen, windows);
                overlay.ShowDialog();
            }
            catch (Exception ex)
            {
                MessageBox.Show(ex.Message, "截图失败", MessageBoxButton.OK, MessageBoxImage.Error);
            }
            finally
            {
                _capturing = false;
                Opacity = 0;
                Hide();
            }
        }, System.Windows.Threading.DispatcherPriority.ApplicationIdle);
    }
}
