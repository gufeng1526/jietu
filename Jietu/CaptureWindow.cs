using System.Windows;
using System.Windows.Automation;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Microsoft.Win32;

namespace Jietu;

internal sealed class CaptureWindow : Window
{
    private readonly BitmapSource _screen;
    private readonly Canvas _canvas = new() { Background = Brushes.Transparent };
    private readonly Image _image = new() { Stretch = Stretch.Fill, IsHitTestVisible = false };
    private readonly Rectangle _frame = new() { Stroke = Brushes.DodgerBlue, StrokeThickness = 2, IsHitTestVisible = false };
    private readonly Border _toolbar;
    private SelectionImage? _selection;
    private Point? _start;
    private Tool? _tool;
    private Rect _highlight = Rect.Empty;
    private long _pressed;
    private bool _manual;
    internal bool Completed { get; private set; }

    public CaptureWindow(BitmapSource screen, IReadOnlyList<Rect>? windows = null)
    {
        _screen = screen;
        WindowStyle = WindowStyle.None;
        ResizeMode = ResizeMode.NoResize;
        WindowStartupLocation = WindowStartupLocation.Manual;
        Left = Top = 0;
        WindowState = WindowState.Maximized;
        Topmost = true;
        Title = "截图编辑";
        _canvas.Cursor = Cursors.Cross;
        _canvas.Children.Add(_image);
        _canvas.Children.Add(_frame);
        _toolbar = BuildToolbar();
        Content = new Grid { Children = { new Image { Source = screen, Stretch = Stretch.Fill }, _canvas,
            new Canvas { Children = { _toolbar } } } };
        PreviewKeyDown += (_, e) => { if (e.Key == Key.Escape) Close(); };
        PreviewMouseDown += (_, e) =>
        {
            if (e.ChangedButton != MouseButton.Right) return;
            e.Handled = true;
            Close();
        };

        void Highlight(Point point)
        {
            if (_selection != null || _start != null || windows == null) return;
            _highlight = WindowPicker.Hit(windows, point, _canvas.RenderSize, new Size(screen.PixelWidth, screen.PixelHeight));
            if (_highlight.IsEmpty) _frame.Visibility = Visibility.Collapsed;
            else
            {
                _frame.Stroke = Brushes.OrangeRed;
                _frame.StrokeThickness = 3;
                Place(_frame, _highlight);
            }
        }
        Loaded += (_, _) => Highlight(Mouse.GetPosition(_canvas));
        _canvas.MouseLeave += (_, _) =>
        {
            if (_start == null && _selection == null) _frame.Visibility = Visibility.Collapsed;
        };
        _canvas.MouseLeftButtonDown += (_, e) =>
        {
            var point = e.GetPosition(_canvas);
            if (_selection != null && (_tool == null || !_selection.Area.Contains(point))) return;
            Highlight(point);
            if (!_canvas.CaptureMouse()) return;
            _start = point;
            _pressed = Environment.TickCount64;
            _manual = false;
        };
        _canvas.MouseMove += (_, e) =>
        {
            if (_start == null) Highlight(e.GetPosition(_canvas));
            else Drag(e.GetPosition(_canvas), false);
        };
        _canvas.MouseLeftButtonUp += (_, e) => Drag(e.GetPosition(_canvas), true);
        _canvas.LostMouseCapture += (_, _) =>
        {
            _start = null;
            _selection?.ClearPreview();
            if (_selection == null) _frame.Visibility = Visibility.Collapsed;
        };
    }

    private Border BuildToolbar()
    {
        var row = new WrapPanel();
        Button Add(string label, Action? action, string? hint = null)
        {
            var button = new Button
            {
                Content = label, Padding = new Thickness(8, 5, 8, 5), Margin = new Thickness(1),
                BorderThickness = new Thickness(0), Background = Brushes.Transparent, MinWidth = 32,
                ToolTip = hint ?? label, Cursor = Cursors.Hand, FontSize = 14
            };
            AutomationProperties.SetName(button, hint ?? label);
            if (action != null) button.Click += (_, _) => action();
            row.Children.Add(button);
            return button;
        }

        Button? active = null;
        foreach (var (tool, label) in new[] { (Tool.Arrow, "箭头"), (Tool.Rectangle, "矩形"),
                     (Tool.Ellipse, "画圈"), (Tool.Mosaic, "马赛克") })
        {
            var button = Add(label, null);
            button.Click += (_, _) =>
            {
                if (active != null) active.Background = Brushes.Transparent;
                active = button;
                active.Background = Brushes.LightSkyBlue;
                _tool = tool;
                _canvas.Cursor = Cursors.Cross;
            };
        }
        Add("提取文字", () => ReadText(false));
        Add("翻译", () => ReadText(true));
        Add("保存到本地", () => Finish(true));
        Add("×", Close, "放弃截图 (右键或 Esc)").Foreground = Brushes.Firebrick;
        Add("✓", () => Finish(false), "复制图片到剪贴板").Background = Brushes.PaleGreen;
        return new Border
        {
            Background = Brushes.White, BorderBrush = Brushes.LightGray, BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(7), Padding = new Thickness(4), Child = row,
            Visibility = Visibility.Collapsed, Effect = new System.Windows.Media.Effects.DropShadowEffect
                { BlurRadius = 10, ShadowDepth = 2, Opacity = .25 }
        };
    }

    private static void Place(FrameworkElement element, Rect rect)
    {
        Canvas.SetLeft(element, rect.X);
        Canvas.SetTop(element, rect.Y);
        element.Width = rect.Width;
        element.Height = rect.Height;
        element.Visibility = Visibility.Visible;
    }

    internal static bool IsClick(Point start, Point end, long elapsed) =>
        elapsed <= 350 && (end - start).LengthSquared < 16;

    private void Drag(Point end, bool finish)
    {
        if (_start is not Point start) return;
        if (_selection != null)
        {
            _selection.Preview(_tool!.Value, start, end);
            if (finish) _selection.Commit();
        }
        else
        {
            var view = _canvas.RenderSize;
            _manual |= !IsClick(start, end, Environment.TickCount64 - _pressed);
            if (!_manual && !finish) return;
            var rect = _manual ? Rect.Intersect(new Rect(start, end), new Rect(view)) : _highlight;
            _frame.Stroke = Brushes.DodgerBlue;
            _frame.StrokeThickness = 2;
            if (!rect.IsEmpty) Place(_frame, rect);
            if (finish && rect.Width >= 3 && rect.Height >= 3)
            {
                _selection = new SelectionImage(_screen, view, rect);
                _image.Source = _selection.Image;
                Place(_image, _selection.Area);
                Place(_frame, _selection.Area);
                _canvas.Cursor = Cursors.Arrow;
                _toolbar.MaxWidth = view.Width;
                _toolbar.Visibility = Visibility.Visible;
                _toolbar.Measure(view);
                var size = _toolbar.DesiredSize;
                var below = rect.Bottom + 8;
                Canvas.SetLeft(_toolbar, Math.Clamp(rect.Left, 0, Math.Max(0, view.Width - size.Width)));
                Canvas.SetTop(_toolbar, below + size.Height <= view.Height ? below : Math.Max(0, rect.Top - size.Height - 8));
            }
        }
        if (finish)
        {
            _start = null;
            _canvas.ReleaseMouseCapture();
        }
    }

    private void Finish(bool save)
    {
        try
        {
            if (save)
            {
                var dialog = new SaveFileDialog
                {
                    Filter = "PNG 图片|*.png|JPEG 图片|*.jpg;*.jpeg", FileName = "截图",
                    AddExtension = true, OverwritePrompt = true
                };
                if (dialog.ShowDialog(this) != true) return;
                using var buffer = new MemoryStream();
                Encode(_selection!.Render(), dialog.FileName, buffer);
                File.WriteAllBytes(dialog.FileName, buffer.ToArray());
            }
            else Clipboard.SetImage(_selection!.Render());
            Completed = true;
            Close();
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, ex.Message, save ? "保存失败" : "复制失败");
        }
    }

    internal static void Encode(BitmapSource image, string name, Stream stream)
    {
        BitmapEncoder encoder = System.IO.Path.GetExtension(name).ToLowerInvariant() switch
        {
            ".jpg" or ".jpeg" => new JpegBitmapEncoder { QualityLevel = 95 },
            ".png" => new PngBitmapEncoder(),
            _ => throw new ArgumentException("请选择 .png、.jpg 或 .jpeg 文件名。")
        };
        encoder.Frames.Add(BitmapFrame.Create(image));
        encoder.Save(stream);
    }

    private async void ReadText(bool translate)
    {
        _toolbar.IsEnabled = _canvas.IsEnabled = false;
        Cursor = Cursors.Wait;
        try
        {
            var text = await TextWindow.Recognize(_selection!.Render());
            if (!IsVisible) return;
            new TextWindow(text, translate) { Owner = this }.ShowDialog();
        }
        catch (Exception ex)
        {
            if (IsVisible) MessageBox.Show(this, ex.Message, "提取文字失败");
        }
        finally
        {
            Cursor = Cursors.Arrow;
            _toolbar.IsEnabled = _canvas.IsEnabled = true;
        }
    }
}
