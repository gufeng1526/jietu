using System.Windows;
using System.Windows.Automation;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Microsoft.Win32;

namespace Jietu;

internal sealed class CaptureWindow : Window
{
    private enum ResizeHandle { None, Move, Left, Top, Right, Bottom, TopLeft, TopRight, BottomLeft, BottomRight }

    private readonly BitmapSource _screen;
    private readonly Canvas _canvas = new() { Background = Brushes.Transparent };
    private readonly Image _image = new() { Stretch = Stretch.Fill, IsHitTestVisible = false };
    private readonly Rectangle[] _shadeParts = Enumerable.Range(0, 4).Select(_ => new Rectangle
    {
        Fill = new SolidColorBrush(Color.FromArgb(115, 15, 23, 42)), IsHitTestVisible = false,
        Visibility = Visibility.Collapsed
    }).ToArray();
    private readonly Rectangle _frame = new() { Stroke = Brushes.DodgerBlue, StrokeThickness = 2, IsHitTestVisible = false };
    private readonly Dictionary<ResizeHandle, Rectangle> _handles = new();
    private readonly Border _toolbar;
    private readonly TextBlock _sizeText = new() { Foreground = new SolidColorBrush(Color.FromRgb(107, 114, 128)), FontSize = 12, VerticalAlignment = VerticalAlignment.Center };
    private SelectionImage? _selection;
    private Point? _start;
    private Point _resizeStartPoint;
    private Rect _resizeStartArea;
    private ResizeHandle _resizeHandle;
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
        var shade = new Canvas { IsHitTestVisible = false };
        foreach (var part in _shadeParts) shade.Children.Add(part);
        _canvas.Children.Add(_image);
        _canvas.Children.Add(_frame);
        foreach (var handle in Enum.GetValues<ResizeHandle>().Where(h => h != ResizeHandle.None))
        {
            var marker = new Rectangle
            {
                Width = 10, Height = 10, Fill = Brushes.White, Stroke = Brushes.DodgerBlue,
                StrokeThickness = 2, RadiusX = 2, RadiusY = 2, IsHitTestVisible = false,
                Visibility = Visibility.Collapsed
            };
            _handles[handle] = marker;
            _canvas.Children.Add(marker);
        }
        _toolbar = BuildToolbar();
        Content = new Grid { Children = { new Image { Source = screen, Stretch = Stretch.Fill }, shade, _canvas,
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
            if (_selection != null)
            {
                if (_tool == null)
                {
                    _resizeHandle = HitResizeHandle(point);
                    if (_resizeHandle == ResizeHandle.None && _selection.Area.Contains(point))
                        _resizeHandle = ResizeHandle.Move;
                    if (_resizeHandle == ResizeHandle.None) return;
                    _resizeStartPoint = point;
                    _resizeStartArea = _selection.Area;
                }
                else if (!_selection.Area.Contains(point)) return;
            }
            Highlight(point);
            if (!_canvas.CaptureMouse()) return;
            _start = point;
            _pressed = Environment.TickCount64;
            _manual = false;
        };
        _canvas.MouseMove += (_, e) =>
        {
            if (_start == null)
            {
                var point = e.GetPosition(_canvas);
                if (_selection != null && _tool == null)
                {
                    var handle = HitResizeHandle(point);
                    _canvas.Cursor = handle == ResizeHandle.None && _selection.Area.Contains(point)
                        ? Cursors.SizeAll : CursorFor(handle);
                }
                else Highlight(point);
            }
            else Drag(e.GetPosition(_canvas), false);
        };
        _canvas.MouseLeftButtonUp += (_, e) => Drag(e.GetPosition(_canvas), true);
        _canvas.LostMouseCapture += (_, _) =>
        {
            _start = null;
            _resizeHandle = ResizeHandle.None;
            _selection?.ClearPreview();
            if (_selection == null) _frame.Visibility = Visibility.Collapsed;
        };
    }

    private Border BuildToolbar()
    {
        var row = new WrapPanel { VerticalAlignment = VerticalAlignment.Center };
        var buttonStyle = new Style(typeof(Button));
        buttonStyle.Setters.Add(new Setter(Control.BackgroundProperty, Brushes.Transparent));
        buttonStyle.Setters.Add(new Setter(Control.ForegroundProperty, new SolidColorBrush(Color.FromRgb(31, 41, 55))));
        buttonStyle.Setters.Add(new Setter(Control.BorderThicknessProperty, new Thickness(0)));
        buttonStyle.Setters.Add(new Setter(Control.PaddingProperty, new Thickness(9, 6, 9, 6)));
        buttonStyle.Setters.Add(new Setter(Control.MarginProperty, new Thickness(2, 0, 2, 0)));
        buttonStyle.Setters.Add(new Setter(Control.FontSizeProperty, 13d));
        buttonStyle.Setters.Add(new Setter(Control.CursorProperty, Cursors.Hand));
        var hover = new Trigger { Property = Button.IsMouseOverProperty, Value = true };
        hover.Setters.Add(new Setter(Control.BackgroundProperty, new SolidColorBrush(Color.FromRgb(239, 246, 255))));
        buttonStyle.Triggers.Add(hover);

        Button Add(string icon, string label, Action? action, string? hint = null)
        {
            var button = new Button
            {
                Content = new StackPanel
                {
                    Orientation = Orientation.Horizontal,
                    Children =
                    {
                        new TextBlock { Text = icon, FontSize = 15, Margin = new Thickness(0, 0, 5, 0),
                            VerticalAlignment = VerticalAlignment.Center },
                        new TextBlock { Text = label, VerticalAlignment = VerticalAlignment.Center }
                    }
                },
                Style = buttonStyle, MinWidth = 58, ToolTip = hint ?? label
            };
            AutomationProperties.SetName(button, hint ?? label);
            if (action != null) button.Click += (_, _) => action();
            row.Children.Add(button);
            return button;
        }

        void Separator()
        {
            row.Children.Add(new Border { Width = 1, Height = 26, Background = new SolidColorBrush(Color.FromRgb(229, 231, 235)),
                Margin = new Thickness(4, 0, 4, 0), VerticalAlignment = VerticalAlignment.Center });
        }

        Button? active = null;
        foreach (var (tool, label) in new[] { (Tool.Arrow, "箭头"), (Tool.Rectangle, "矩形"),
                     (Tool.Ellipse, "画圈"), (Tool.Mosaic, "马赛克") })
        {
            var icon = tool switch { Tool.Arrow => "↗", Tool.Rectangle => "▭", Tool.Ellipse => "○", _ => "▦" };
            var button = Add(icon, label, null);
            button.Click += (_, _) =>
            {
                if (active != null) active.ClearValue(Control.BackgroundProperty);
                active = button;
                active.Background = new SolidColorBrush(Color.FromRgb(219, 234, 254));
                _tool = tool;
                _canvas.Cursor = Cursors.Cross;
            };
        }
        Separator();
        Add("Aa", "提取文字", () => ReadText(false));
        Add("文", "翻译", () => ReadText(true));
        Separator();
        Add("↓", "保存", () => Finish(true));
        var copy = Add("✓", "复制", () => Finish(false), "复制图片到剪贴板");
        copy.Foreground = new SolidColorBrush(Color.FromRgb(22, 101, 52));
        Add("×", "取消", Close, "放弃截图 (右键或 Esc)").Foreground = new SolidColorBrush(Color.FromRgb(185, 28, 28));
        row.Children.Insert(0, _sizeText);
        return new Border
        {
            Background = new SolidColorBrush(Color.FromArgb(248, 255, 255, 255)),
            BorderBrush = new SolidColorBrush(Color.FromRgb(226, 232, 240)), BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(12), Padding = new Thickness(7, 5, 7, 5), Child = row,
            Visibility = Visibility.Collapsed, Effect = new System.Windows.Media.Effects.DropShadowEffect
                { BlurRadius = 16, ShadowDepth = 3, Opacity = .22, Color = Colors.Black }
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

    private ResizeHandle HitResizeHandle(Point point)
    {
        if (_selection == null) return ResizeHandle.None;
        var area = _selection.Area;
        const double edge = 12;
        bool left = Math.Abs(point.X - area.Left) <= edge;
        bool right = Math.Abs(point.X - area.Right) <= edge;
        bool top = Math.Abs(point.Y - area.Top) <= edge;
        bool bottom = Math.Abs(point.Y - area.Bottom) <= edge;
        if (left && top) return ResizeHandle.TopLeft;
        if (right && top) return ResizeHandle.TopRight;
        if (left && bottom) return ResizeHandle.BottomLeft;
        if (right && bottom) return ResizeHandle.BottomRight;
        if (left && point.Y >= area.Top && point.Y <= area.Bottom) return ResizeHandle.Left;
        if (right && point.Y >= area.Top && point.Y <= area.Bottom) return ResizeHandle.Right;
        if (top && point.X >= area.Left && point.X <= area.Right) return ResizeHandle.Top;
        if (bottom && point.X >= area.Left && point.X <= area.Right) return ResizeHandle.Bottom;
        return ResizeHandle.None;
    }

    private static Cursor CursorFor(ResizeHandle handle) => handle switch
    {
        ResizeHandle.Move => Cursors.SizeAll,
        ResizeHandle.Left or ResizeHandle.Right => Cursors.SizeWE,
        ResizeHandle.Top or ResizeHandle.Bottom => Cursors.SizeNS,
        ResizeHandle.TopLeft or ResizeHandle.BottomRight => Cursors.SizeNWSE,
        ResizeHandle.TopRight or ResizeHandle.BottomLeft => Cursors.SizeNESW,
        _ => Cursors.Arrow
    };

    private void UpdateSelectionVisuals()
    {
        if (_selection == null) return;
        Place(_image, _selection.Area);
        Place(_frame, _selection.Area);
        UpdateShade(_selection.Area);
        _frame.Stroke = Brushes.DodgerBlue;
        _frame.StrokeThickness = 2;
        var area = _selection.Area;
        var size = 10d;
        foreach (var (handle, marker) in _handles)
        {
            var x = handle switch
            {
                ResizeHandle.Left or ResizeHandle.TopLeft or ResizeHandle.BottomLeft => area.Left,
                ResizeHandle.Right or ResizeHandle.TopRight or ResizeHandle.BottomRight => area.Right,
                _ => area.Left + area.Width / 2
            };
            var y = handle switch
            {
                ResizeHandle.Top or ResizeHandle.TopLeft or ResizeHandle.TopRight => area.Top,
                ResizeHandle.Bottom or ResizeHandle.BottomLeft or ResizeHandle.BottomRight => area.Bottom,
                _ => area.Top + area.Height / 2
            };
            Place(marker, new Rect(x - size / 2, y - size / 2, size, size));
        }
        _sizeText.Text = $"{Math.Max(1, (int)Math.Round(area.Width))} × {Math.Max(1, (int)Math.Round(area.Height))}";
        LayoutToolbar(area);
    }

    private void UpdateShade(Rect area)
    {
        var view = _canvas.RenderSize;
        var parts = new[]
        {
            new Rect(0, 0, view.Width, Math.Max(0, area.Top)),
            new Rect(0, area.Bottom, view.Width, Math.Max(0, view.Height - area.Bottom)),
            new Rect(0, area.Top, Math.Max(0, area.Left), Math.Max(0, area.Height)),
            new Rect(area.Right, area.Top, Math.Max(0, view.Width - area.Right), Math.Max(0, area.Height))
        };
        for (var i = 0; i < _shadeParts.Length; i++)
        {
            if (parts[i].Width < 1 || parts[i].Height < 1)
            {
                _shadeParts[i].Visibility = Visibility.Collapsed;
                continue;
            }
            Place(_shadeParts[i], parts[i]);
        }
    }

    private void LayoutToolbar(Rect area)
    {
        var view = _canvas.RenderSize;
        _toolbar.MaxWidth = view.Width;
        _toolbar.Measure(view);
        var size = _toolbar.DesiredSize;
        var below = area.Bottom + 10;
        Canvas.SetLeft(_toolbar, Math.Clamp(area.Left, 8, Math.Max(8, view.Width - size.Width - 8)));
        Canvas.SetTop(_toolbar, below + size.Height <= view.Height - 8
            ? below : Math.Max(8, Math.Min(area.Top - size.Height - 10, view.Height - size.Height - 80)));
    }

    private void ResizeSelection(Point point)
    {
        if (_selection == null) return;
        var view = _canvas.RenderSize;
        var area = _resizeStartArea;
        var dx = point.X - _resizeStartPoint.X;
        var dy = point.Y - _resizeStartPoint.Y;
        const double minimum = 12;
        var left = area.Left;
        var top = area.Top;
        var right = area.Right;
        var bottom = area.Bottom;
        if (_resizeHandle is ResizeHandle.Left or ResizeHandle.TopLeft or ResizeHandle.BottomLeft)
            left = Math.Clamp(area.Left + dx, 0, right - minimum);
        if (_resizeHandle is ResizeHandle.Right or ResizeHandle.TopRight or ResizeHandle.BottomRight)
            right = Math.Clamp(area.Right + dx, left + minimum, view.Width);
        if (_resizeHandle is ResizeHandle.Top or ResizeHandle.TopLeft or ResizeHandle.TopRight)
            top = Math.Clamp(area.Top + dy, 0, bottom - minimum);
        if (_resizeHandle is ResizeHandle.Bottom or ResizeHandle.BottomLeft or ResizeHandle.BottomRight)
            bottom = Math.Clamp(area.Bottom + dy, top + minimum, view.Height);
        _selection.Resize(_screen, new Rect(new Point(left, top), new Point(right, bottom)));
        UpdateSelectionVisuals();
    }

    private void MoveSelection(Point point)
    {
        if (_selection == null) return;
        var view = _canvas.RenderSize;
        var area = _resizeStartArea;
        var dx = point.X - _resizeStartPoint.X;
        var dy = point.Y - _resizeStartPoint.Y;
        var left = Math.Clamp(area.Left + dx, 0, Math.Max(0, view.Width - area.Width));
        var top = Math.Clamp(area.Top + dy, 0, Math.Max(0, view.Height - area.Height));
        _selection.Move(_screen, new Rect(left, top, area.Width, area.Height));
        UpdateSelectionVisuals();
    }

    internal static bool IsClick(Point start, Point end, long elapsed) =>
        elapsed <= 350 && (end - start).LengthSquared < 16;

    private void Drag(Point end, bool finish)
    {
        if (_start is not Point start) return;
        if (_selection != null)
        {
            if (_resizeHandle == ResizeHandle.Move)
            {
                MoveSelection(end);
            }
            else if (_resizeHandle != ResizeHandle.None)
            {
                ResizeSelection(end);
            }
            else if (_tool is Tool tool)
            {
                _selection.Preview(tool, start, end);
                if (finish) _selection.Commit();
            }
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
                _handles.Values.ToList().ForEach(h => h.Visibility = Visibility.Visible);
                _canvas.Cursor = Cursors.Arrow;
                _toolbar.Visibility = Visibility.Visible;
                UpdateSelectionVisuals();
            }
        }
        if (finish)
        {
            _start = null;
            _resizeHandle = ResizeHandle.None;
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
            var image = _selection!.Render();
            var text = await TextWindow.Recognize(image);
            if (!IsVisible) return;
            new TextWindow(image, text, translate) { Owner = this }.ShowDialog();
        }
        catch (Exception ex)
        {
            if (IsVisible) MessageBox.Show(this, ex.Message, "文字处理失败");
        }
        finally
        {
            Cursor = Cursors.Arrow;
            _toolbar.IsEnabled = _canvas.IsEnabled = true;
        }
    }
}
