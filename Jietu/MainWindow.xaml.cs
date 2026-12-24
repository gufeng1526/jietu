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
    private const int SystemHotkeyId = 2;
    private const int WmHotkey = 0x0312;
    private const uint ModAlt = 0x0001;
    private const uint ModShift = 0x0004;
    private const uint ModWin = 0x0008;
    private const uint VkA = 0x41;
    private const uint VkS = 0x53;
    private const int WhKeyboardLl = 13;
    private const int WmKeyDown = 0x0100;
    private const int WmSysKeyDown = 0x0104;
    private const int WmKeyUp = 0x0101;
    private const int WmSysKeyUp = 0x0105;
    private const int VkShift = 0x10;
    private const int VkLWin = 0x5B;
    private const int VkRWin = 0x5C;
    private HwndSource? _source;
    private IntPtr _keyboardHook;
    private LowLevelKeyboardProc? _keyboardProc;
    private bool _swallowSystemKey;
    private bool _capturing;

    [DllImport("user32.dll", SetLastError = true)] private static extern bool RegisterHotKey(IntPtr hwnd, int id, uint modifiers, uint key);
    [DllImport("user32.dll")] private static extern bool UnregisterHotKey(IntPtr hwnd, int id);
    [DllImport("user32.dll", SetLastError = true)] private static extern IntPtr SetWindowsHookEx(int idHook, LowLevelKeyboardProc callback, IntPtr module, uint threadId);
    [DllImport("user32.dll")] private static extern bool UnhookWindowsHookEx(IntPtr hook);
    [DllImport("user32.dll")] private static extern IntPtr CallNextHookEx(IntPtr hook, int code, IntPtr wParam, IntPtr lParam);
    [DllImport("user32.dll")] private static extern short GetAsyncKeyState(int key);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] private static extern IntPtr GetModuleHandle(string? name);

    private delegate IntPtr LowLevelKeyboardProc(int code, IntPtr wParam, IntPtr lParam);

    [StructLayout(LayoutKind.Sequential)]
    private struct KeyboardData
    {
        public uint VirtualKey;
        public uint ScanCode;
        public uint Flags;
        public uint Time;
        public IntPtr ExtraInfo;
    }

    public MainWindow() => InitializeComponent();

    private void Window_Loaded(object sender, RoutedEventArgs e)
    {
        _source = HwndSource.FromHwnd(new WindowInteropHelper(this).Handle);
        _source.AddHook(WndProc);
        RegisterStartup();
        if (!RegisterHotKey(_source.Handle, HotkeyId, ModAlt, VkA))
            MessageBox.Show("Alt+A 无法注册，可能正被其他程序占用。", "快捷键不可用", MessageBoxButton.OK, MessageBoxImage.Information);
        if (!RegisterHotKey(_source.Handle, SystemHotkeyId, ModWin | ModShift, VkS)) InstallSystemShortcutHook();
        Hide();
    }

    private void InstallSystemShortcutHook()
    {
        _keyboardProc = KeyboardHook;
        _keyboardHook = SetWindowsHookEx(WhKeyboardLl, _keyboardProc, GetModuleHandle(null), 0);
    }

    private IntPtr KeyboardHook(int code, IntPtr wParam, IntPtr lParam)
    {
        if (code >= 0)
        {
            var message = wParam.ToInt32();
            var data = Marshal.PtrToStructure<KeyboardData>(lParam);
            if ((message == WmKeyDown || message == WmSysKeyDown) && data.VirtualKey == VkS &&
                (GetAsyncKeyState(VkShift) & 0x8000) != 0 &&
                ((GetAsyncKeyState(VkLWin) & 0x8000) != 0 || (GetAsyncKeyState(VkRWin) & 0x8000) != 0))
            {
                _swallowSystemKey = true;
                Dispatcher.BeginInvoke(StartCapture, System.Windows.Threading.DispatcherPriority.Input);
                return (IntPtr)1;
            }
            if ((message == WmKeyUp || message == WmSysKeyUp) && data.VirtualKey == VkS && _swallowSystemKey)
            {
                _swallowSystemKey = false;
                return (IntPtr)1;
            }
        }
        return CallNextHookEx(_keyboardHook, code, wParam, lParam);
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
        if (_source is not null) UnregisterHotKey(_source.Handle, SystemHotkeyId);
        if (_keyboardHook != IntPtr.Zero) UnhookWindowsHookEx(_keyboardHook);
    }

    private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (msg == WmHotkey && (wParam.ToInt32() == HotkeyId || wParam.ToInt32() == SystemHotkeyId))
        {
            StartCapture();
            handled = true;
        }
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
