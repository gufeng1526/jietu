using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media.Imaging;
using System.Windows.Media;
using System.Windows.Controls;
using Microsoft.Win32;

namespace Jietu;

public partial class MainWindow : Window
{
    private const int HotkeyId = 1;
    private const int WmHotkey = 0x0312;
    private const uint ModAlt = 0x0001;
    private const uint VkA = 0x41;
    private HwndSource? _source;
    private BitmapSource? _capture;
    private CaptureWindow? _captureWindow;

    [DllImport("user32.dll", SetLastError = true)] private static extern bool RegisterHotKey(IntPtr hwnd, int id, uint modifiers, uint key);
    [DllImport("user32.dll")] private static extern bool UnregisterHotKey(IntPtr hwnd, int id);

    public MainWindow() => InitializeComponent();

    private void Window_Loaded(object sender, RoutedEventArgs e)
    {
        _source = HwndSource.FromHwnd(new WindowInteropHelper(this).Handle);
        _source.AddHook(WndProc);
        if (!RegisterHotKey(_source.Handle, HotkeyId, ModAlt, VkA))
            MessageBox.Show("Alt+A 无法注册，可能正被其他程序占用。仍可点击“开始截图”。", "快捷键不可用", MessageBoxButton.OK, MessageBoxImage.Information);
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
        Hide();
        Dispatcher.BeginInvoke(() =>
        {
            var bounds = System.Windows.Forms.Screen.PrimaryScreen!.Bounds;
            using var bitmap = new Bitmap(bounds.Width, bounds.Height, System.Drawing.Imaging.PixelFormat.Format32bppPArgb);
            using (var graphics = Graphics.FromImage(bitmap)) graphics.CopyFromScreen(bounds.Location, System.Drawing.Point.Empty, bounds.Size);
            using var stream = new MemoryStream();
            bitmap.Save(stream, ImageFormat.Png);
            stream.Position = 0;
            _capture = BitmapFrame.Create(stream, BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad);
            var overlay = new CaptureWindow(_capture);
            _captureWindow = overlay;
            overlay.SelectionMade += (_, rect) =>
            {
                _capture = Crop(_capture!, rect);
                overlay.SetSelection(rect);
            };
            overlay.Confirmed += (_, _) => CopyCapture();
            overlay.SaveRequested += (_, _) => SaveCapture();
            overlay.Cancelled += (_, _) => Show();
            overlay.Show();
        }, System.Windows.Threading.DispatcherPriority.ApplicationIdle);
    }

    private static BitmapSource Crop(BitmapSource source, Rect rect)
    {
        var x = Math.Clamp((int)Math.Floor(rect.X), 0, source.PixelWidth - 1);
        var y = Math.Clamp((int)Math.Floor(rect.Y), 0, source.PixelHeight - 1);
        var width = Math.Clamp((int)Math.Ceiling(rect.Right) - x, 1, source.PixelWidth - x);
        var height = Math.Clamp((int)Math.Ceiling(rect.Bottom) - y, 1, source.PixelHeight - y);
        return new CroppedBitmap(source, new Int32Rect(x, y, width, height));
    }

    private void ShowEditor(BitmapSource image)
    {
        _capture = image;
        EditorImage.Source = image;
        EditorCanvas.Children.Clear();
        EditorPanel.Visibility = Visibility.Visible;
        Show();
        Activate();
    }

    private string _tool = "Arrow";
    private System.Windows.Point _start;
    private bool _dragging;

    private void Tool_Click(object sender, RoutedEventArgs e) => _tool = (string)((FrameworkElement)sender).Tag;
    private void Editor_MouseLeftButtonDown(object sender, System.Windows.Input.MouseButtonEventArgs e)
    {
        if (_capture is null) return;
        _start = e.GetPosition(EditorImage); _dragging = true; EditorImage.CaptureMouse();
    }
    private void Editor_MouseLeftButtonUp(object sender, System.Windows.Input.MouseButtonEventArgs e)
    {
        if (!_dragging) return;
        _dragging = false; EditorImage.ReleaseMouseCapture();
        var end = e.GetPosition(EditorImage);
        var x = Math.Min(_start.X, end.X); var y = Math.Min(_start.Y, end.Y);
        var w = Math.Abs(end.X - _start.X); var h = Math.Abs(end.Y - _start.Y);
        if (w < 2 || h < 2) return;
        System.Windows.Shapes.Shape shape = _tool switch
        {
            "Rect" => new System.Windows.Shapes.Rectangle { Width = w, Height = h, Stroke = System.Windows.Media.Brushes.Red, StrokeThickness = 3 },
            "Circle" => new System.Windows.Shapes.Ellipse { Width = w, Height = h, Stroke = System.Windows.Media.Brushes.Red, StrokeThickness = 3 },
            _ => MakeArrow(x, y, end.X, end.Y)
        };
        Canvas.SetLeft(shape, _tool == "Arrow" ? 0 : x); Canvas.SetTop(shape, _tool == "Arrow" ? 0 : y);
        EditorCanvas.Children.Add(shape);
    }
    private static System.Windows.Shapes.Path MakeArrow(double x1, double y1, double x2, double y2)
    {
        var dx = x2 - x1; var dy = y2 - y1; var angle = Math.Atan2(dy, dx); const double size = 14;
        var geometry = new StreamGeometry();
        using (var c = geometry.Open())
        {
            c.BeginFigure(new System.Windows.Point(x1, y1), false, false); c.LineTo(new System.Windows.Point(x2, y2), true, false);
            c.BeginFigure(new System.Windows.Point(x2 - size * Math.Cos(angle - .5), y2 - size * Math.Sin(angle - .5)), false, false);
            c.LineTo(new System.Windows.Point(x2, y2), true, false); c.LineTo(new System.Windows.Point(x2 - size * Math.Cos(angle + .5), y2 - size * Math.Sin(angle + .5)), true, false);
        }
        return new System.Windows.Shapes.Path { Data = geometry, Stroke = System.Windows.Media.Brushes.Red, StrokeThickness = 3 };
    }

    private void Mosaic_Click(object sender, RoutedEventArgs e) => MessageBox.Show("马赛克区域选择即将添加。", "马赛克");
    private void Ocr_Click(object sender, RoutedEventArgs e) => MessageBox.Show("文字识别尚未接通。", "提取文字");
    private void Translate_Click(object sender, RoutedEventArgs e) => MessageBox.Show("翻译服务尚未配置。", "翻译文字");

    private void Copy_Click(object sender, RoutedEventArgs e)
    {
        CopyCapture();
    }
    private void CopyCapture()
    {
        if (_capture is null) return;
        Clipboard.SetImage(_capture);
        _captureWindow?.Close(); _captureWindow = null; _capture = null; Show(); Activate();
    }
    private void Save_Click(object sender, RoutedEventArgs e)
    {
        SaveCapture();
    }
    private void SaveCapture()
    {
        if (_capture is null) return;
        var dialog = new SaveFileDialog { Filter = "PNG 图片|*.png|JPEG 图片|*.jpg", FileName = "截图.png", DefaultExt = ".png" };
        if (dialog.ShowDialog() != true) return;
        BitmapEncoder encoder = System.IO.Path.GetExtension(dialog.FileName).Equals(".jpg", StringComparison.OrdinalIgnoreCase) ? new JpegBitmapEncoder() : new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(_capture));
        using var file = File.Create(dialog.FileName); encoder.Save(file);
        _captureWindow?.Close(); _captureWindow = null; _capture = null; Show(); Activate();
    }
    private BitmapSource RenderEditor()
    {
        var visual = new DrawingVisual();
        using (var dc = visual.RenderOpen())
        {
            dc.DrawImage(_capture, new Rect(0, 0, _capture!.PixelWidth, _capture.PixelHeight));
            foreach (UIElement child in EditorCanvas.Children)
            {
                var bounds = VisualTreeHelper.GetDescendantBounds(child);
                var x = Canvas.GetLeft(child); var y = Canvas.GetTop(child);
                dc.DrawRectangle(new VisualBrush(child), null, new Rect(x, y, Math.Max(1, bounds.Width), Math.Max(1, bounds.Height)));
            }
        }
        var result = new RenderTargetBitmap(_capture!.PixelWidth, _capture.PixelHeight, _capture.DpiX, _capture.DpiY, PixelFormats.Pbgra32);
        result.Render(visual); result.Freeze(); return result;
    }
    private void Cancel_Click(object sender, RoutedEventArgs e) { EditorPanel.Visibility = Visibility.Collapsed; _capture = null; Hide(); }
}
