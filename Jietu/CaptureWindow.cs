using System.Threading;
using System.Threading.Tasks;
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
    private const double MinimumSide = 3;

    private readonly BitmapSource _screen;
    private readonly IReadOnlyList<Rect>? _windows;
    private readonly Canvas _canvas = new() { Background = Brushes.Transparent };
    private readonly Canvas _toolbarCanvas = new();
    private readonly Slider _brushSizeSlider = new()
    {
        Minimum = 4, Maximum = 100, Value = 24, Width = 190, TickFrequency = 1,
        IsMoveToPointEnabled = true, Margin = new Thickness(0, 4, 0, 0)
    };
    private readonly TextBlock _brushSizeText = new()
    {
        FontSize = 12, Foreground = new SolidColorBrush(Color.FromRgb(51, 65, 85))
    };
    private readonly Image _image = new() { Stretch = Stretch.Fill, IsHitTestVisible = false };
    private readonly Rectangle[] _shadeParts = Enumerable.Range(0, 4).Select(_ => new Rectangle
    {
        Fill = new SolidColorBrush(Color.FromArgb(115, 15, 23, 42)), IsHitTestVisible = false,
        Visibility = Visibility.Collapsed
    }).ToArray();
    private readonly Rectangle _frame = new() { Stroke = Brushes.DodgerBlue, StrokeThickness = 2, IsHitTestVisible = false };
    private readonly Ellipse _brushCursor = new()
    {
        Fill = Brushes.Transparent, Stroke = Brushes.DeepSkyBlue, IsHitTestVisible = false,
        Visibility = Visibility.Collapsed
    };
    private readonly Dictionary<ResizeHandle, Rectangle> _handles = new();
    private readonly Border _toolbar;
    private readonly Border _brushPanel;
    private SelectionImage? _selection;
    private Point? _start;
    private Point _resizeStartPoint;
    private Rect _resizeStartArea;
    private ResizeHandle _resizeHandle;
    private Tool? _tool;
    private Rect _highlight = Rect.Empty;
    private long _pressed;
    private bool _manual;
    private bool _rightCancelPending;
    private CancellationTokenSource? _translating;
    private Button _translate = null!;
    internal bool Completed { get; private set; }

    public CaptureWindow(BitmapSource screen, IReadOnlyList<Rect>? windows = null)
    {
        _screen = screen;
        _windows = windows;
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
        _canvas.Children.Add(_brushCursor);
        foreach (var handle in Enum.GetValues<ResizeHandle>().Where(h => h is not (ResizeHandle.None or ResizeHandle.Move)))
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
        _brushPanel = BuildBrushPanel();
        _toolbarCanvas.Children.Add(_toolbar);
        _toolbarCanvas.Children.Add(_brushPanel);
        Content = new Grid { Children = { new Image { Source = screen, Stretch = Stretch.Fill }, shade, _canvas,
            _toolbarCanvas } };
        PreviewKeyDown += (_, e) => { if (e.Key == Key.Escape) Close(); };
        PreviewMouseRightButtonDown += (_, e) =>
        {
            e.Handled = true;
            _rightCancelPending = true;
        };
        PreviewMouseRightButtonUp += (_, e) =>
        {
            e.Handled = true;
            if (!_rightCancelPending) return;
            _rightCancelPending = false;
            Dispatcher.BeginInvoke(Close, System.Windows.Threading.DispatcherPriority.Input);
        };

        Closed += (_, _) => _translating?.Cancel();
        Loaded += (_, _) => Highlight(Mouse.GetPosition(_canvas));
        _canvas.MouseLeave += (_, _) =>
        {
            _brushCursor.Visibility = Visibility.Collapsed;
            if (_start == null && _selection == null)
            {
                _highlight = Rect.Empty;
                _frame.Visibility = Visibility.Collapsed;
                ClearShade();
            }
        };
        _canvas.MouseLeftButtonDown += (_, e) => BeginDrag(e.GetPosition(_canvas));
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
                else if (_tool == Tool.Mosaic) UpdateBrushCursor(point);
                else Highlight(point);
            }
            else
            {
                var point = e.GetPosition(_canvas);
                Drag(point, false);
                UpdateBrushCursor(point);
            }
        };
        _canvas.MouseLeftButtonUp += (_, e) =>
        {
            var point = e.GetPosition(_canvas);
            Drag(point, true);
            UpdateBrushCursor(point);
        };
        _canvas.LostMouseCapture += (_, _) =>
        {
            _start = null;
            _resizeHandle = ResizeHandle.None;
            _selection?.ClearPreview();
            if (_selection != null) UpdateSelectionVisuals();
            if (_selection == null)
            {
                _highlight = Rect.Empty;
                _frame.Visibility = Visibility.Collapsed;
                ClearShade();
            }
        };
    }

    private void BeginDrag(Point point)
    {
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
        CancelTranslation();
        Highlight(point);
        _start = point;
        _pressed = Environment.TickCount64;
        _manual = false;
        if (!_canvas.CaptureMouse())
        {
            _start = null;
            return;
        }
        if (_selection == null)
        {
            ClearShade();
            _frame.Visibility = Visibility.Collapsed;
        }
        else if (_tool == Tool.Mosaic)
            _selection.BeginMosaicBrush(point, (int)Math.Round(_brushSizeSlider.Value));
    }

    private void Highlight(Point point)
    {
        if (_selection != null || _start != null || _windows == null) return;
        _highlight = WindowPicker.Hit(_windows, point, _canvas.RenderSize,
            new Size(_screen.PixelWidth, _screen.PixelHeight));
        if (_highlight.IsEmpty)
        {
            _frame.Visibility = Visibility.Collapsed;
            ClearShade();
            return;
        }
        _frame.Stroke = Brushes.DeepSkyBlue;
        _frame.StrokeThickness = 3;
        Place(_frame, _highlight);
        UpdateShade(_highlight);
    }

    private Border BuildToolbar()
    {
        var row = new WrapPanel { VerticalAlignment = VerticalAlignment.Center };
        var buttonStyle = new Style(typeof(Button));
        buttonStyle.Setters.Add(new Setter(Control.BackgroundProperty, Brushes.Transparent));
        buttonStyle.Setters.Add(new Setter(Control.ForegroundProperty, new SolidColorBrush(Color.FromRgb(31, 41, 55))));
        buttonStyle.Setters.Add(new Setter(Control.BorderThicknessProperty, new Thickness(0)));
        buttonStyle.Setters.Add(new Setter(Control.WidthProperty, 48d));
        buttonStyle.Setters.Add(new Setter(Control.HeightProperty, 48d));
        buttonStyle.Setters.Add(new Setter(Control.MarginProperty, new Thickness(2)));
        buttonStyle.Setters.Add(new Setter(Control.HorizontalContentAlignmentProperty, HorizontalAlignment.Center));
        buttonStyle.Setters.Add(new Setter(Control.VerticalContentAlignmentProperty, VerticalAlignment.Center));
        buttonStyle.Setters.Add(new Setter(Control.CursorProperty, Cursors.Hand));
        var hover = new Trigger { Property = Button.IsMouseOverProperty, Value = true };
        hover.Setters.Add(new Setter(Control.BackgroundProperty, new SolidColorBrush(Color.FromRgb(239, 246, 255))));
        buttonStyle.Triggers.Add(hover);

        Button Add(string icon, Action? action, string hint, Brush? foreground = null)
        {
            var button = new Button
            {
                Content = new TextBlock
                {
                    Text = icon, FontSize = icon == "Aa" ? 15 : 22,
                    FontFamily = new FontFamily("Segoe UI Symbol"),
                    HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center
                },
                Style = buttonStyle, ToolTip = hint
            };
            if (foreground != null) button.Foreground = foreground;
            AutomationProperties.SetName(button, hint);
            if (action != null) button.Click += (_, _) => action();
            row.Children.Add(button);
            return button;
        }

        void Separator()
        {
            row.Children.Add(new Border { Width = 1, Height = 34, Background = new SolidColorBrush(Color.FromRgb(229, 231, 235)),
                Margin = new Thickness(5, 0, 5, 0), VerticalAlignment = VerticalAlignment.Center });
        }

        Button? active = null;
        foreach (var (tool, icon, hint) in new[] { (Tool.Arrow, "↗", "箭头"), (Tool.Rectangle, "▭", "矩形"),
                     (Tool.Ellipse, "○", "画圈"), (Tool.Mosaic, "▦", "马赛克") })
        {
            var button = Add(icon, null, hint);
            button.Click += (_, _) =>
            {
                if (active != null) active.ClearValue(Control.BackgroundProperty);
                active = button;
                active.Background = new SolidColorBrush(Color.FromRgb(219, 234, 254));
                _tool = tool;
                _brushPanel.Visibility = tool == Tool.Mosaic ? Visibility.Visible : Visibility.Collapsed;
                _canvas.Cursor = tool == Tool.Mosaic ? Cursors.Arrow : Cursors.Cross;
                if (tool != Tool.Mosaic) _brushCursor.Visibility = Visibility.Collapsed;
                if (_selection != null) LayoutToolbar(_selection.Area);
            };
        }
        Separator();
        Add("Aa", ReadText, "提取文字");
        _translate = Add("翻", async () => await TranslateSelection(), "翻译");
        UpdateTranslationButton();
        Separator();
        Add("↓", () => Finish(true), "保存到本地");
        Add("✓", () => Finish(false), "复制图片到剪贴板",
            new SolidColorBrush(Color.FromRgb(22, 101, 52)));
        Add("×", Close, "放弃截图 (右键或 Esc)",
            new SolidColorBrush(Color.FromRgb(185, 28, 28)));
        return new Border
        {
            Background = new SolidColorBrush(Color.FromArgb(248, 255, 255, 255)),
            BorderBrush = new SolidColorBrush(Color.FromRgb(226, 232, 240)), BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(12), Padding = new Thickness(7, 5, 7, 5), Child = row,
            Visibility = Visibility.Collapsed, Effect = new System.Windows.Media.Effects.DropShadowEffect
                { BlurRadius = 16, ShadowDepth = 3, Opacity = .22, Color = Colors.Black }
        };
    }

    private Border BuildBrushPanel()
    {
        _brushSizeText.Text = $"马赛克画笔 · {(int)Math.Round(_brushSizeSlider.Value)} px";
        _brushSizeSlider.ValueChanged += (_, _) =>
        {
            _brushSizeText.Text = $"马赛克画笔 · {(int)Math.Round(_brushSizeSlider.Value)} px";
            UpdateBrushCursor(Mouse.GetPosition(_canvas));
        };
        var content = new StackPanel();
        content.Children.Add(_brushSizeText);
        content.Children.Add(_brushSizeSlider);
        return new Border
        {
            Background = new SolidColorBrush(Color.FromArgb(248, 255, 255, 255)),
            BorderBrush = new SolidColorBrush(Color.FromRgb(226, 232, 240)), BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(10), Padding = new Thickness(10, 7, 10, 7), Child = content,
            Visibility = Visibility.Collapsed, Effect = new System.Windows.Media.Effects.DropShadowEffect
                { BlurRadius = 14, ShadowDepth = 2, Opacity = .2, Color = Colors.Black }
        };
    }

    private void UpdateBrushCursor(Point point)
    {
        if (_selection == null || _tool != Tool.Mosaic || !_selection.Area.Contains(point) ||
            _canvas.RenderSize.Width <= 0 || _canvas.RenderSize.Height <= 0)
        {
            if (_tool == Tool.Mosaic) _canvas.Cursor = Cursors.Arrow;
            _brushCursor.Visibility = Visibility.Collapsed;
            return;
        }
        _canvas.Cursor = Cursors.None;
        var sx = _screen.PixelWidth / _canvas.RenderSize.Width;
        var sy = _screen.PixelHeight / _canvas.RenderSize.Height;
        var diameter = _brushSizeSlider.Value;
        var width = diameter / sx;
        var height = diameter / sy;
        var stroke = 1 / Math.Max(sx, sy);
        _brushCursor.StrokeThickness = stroke;
        _brushCursor.Width = Math.Max(.1, width - stroke);
        _brushCursor.Height = Math.Max(.1, height - stroke);
        Canvas.SetLeft(_brushCursor, point.X - width / 2 + stroke / 2);
        Canvas.SetTop(_brushCursor, point.Y - height / 2 + stroke / 2);
        _brushCursor.Visibility = Visibility.Visible;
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
        // 小选区的中间一半留给整体移动，外侧仍可抓住边框。
        var insetX = Math.Min(12, area.Width / 4);
        var insetY = Math.Min(12, area.Height / 4);
        bool left = point.X >= area.Left - 12 && point.X <= area.Left + insetX;
        bool right = point.X <= area.Right + 12 && point.X >= area.Right - insetX;
        bool top = point.Y >= area.Top - 12 && point.Y <= area.Top + insetY;
        bool bottom = point.Y <= area.Bottom + 12 && point.Y >= area.Bottom - insetY;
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

    private void UpdateSelectionVisuals(Rect? visibleArea = null)
    {
        if (_selection == null) return;
        var area = visibleArea ?? _selection.Area;
        Place(_image, area);
        _image.Visibility = visibleArea.HasValue ? Visibility.Collapsed : Visibility.Visible;
        Place(_frame, area);
        UpdateShade(area);
        _frame.Stroke = Brushes.DodgerBlue;
        _frame.StrokeThickness = 2;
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
        LayoutToolbar(area);
    }

    private void UpdateShade(Rect area)
    {
        var view = _canvas.RenderSize;
        var parts = ShadeAreas(area, view);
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

    internal static Rect[] ShadeAreas(Rect area, Size view) =>
    [
        new Rect(0, 0, view.Width, Math.Max(0, area.Top)),
        new Rect(0, area.Bottom, view.Width, Math.Max(0, view.Height - area.Bottom)),
        new Rect(0, area.Top, Math.Max(0, area.Left), Math.Max(0, area.Height)),
        new Rect(area.Right, area.Top, Math.Max(0, view.Width - area.Right), Math.Max(0, area.Height))
    ];

    private void ClearShade()
    {
        foreach (var part in _shadeParts) part.Visibility = Visibility.Collapsed;
    }

    private void LayoutToolbar(Rect area)
    {
        var view = _canvas.RenderSize;
        _toolbar.MaxWidth = view.Width;
        _toolbar.Measure(view);
        var size = _toolbar.DesiredSize;
        var below = area.Bottom + 10;
        var left = Math.Clamp(area.Left, 8, Math.Max(8, view.Width - size.Width - 8));
        var top = below + size.Height <= view.Height - 8
            ? below : Math.Max(8, Math.Min(area.Top - size.Height - 10, view.Height - size.Height - 80));
        Canvas.SetLeft(_toolbar, left);
        Canvas.SetTop(_toolbar, top);
        if (_brushPanel.Visibility == Visibility.Visible)
        {
            _brushPanel.Measure(view);
            var panel = _brushPanel.DesiredSize;
            var panelTop = top >= panel.Height + 8
                ? top - panel.Height - 8 : Math.Min(view.Height - panel.Height - 8, top + size.Height + 8);
            Canvas.SetLeft(_brushPanel, Math.Clamp(left, 8, Math.Max(8, view.Width - panel.Width - 8)));
            Canvas.SetTop(_brushPanel, Math.Max(8, panelTop));
        }
    }

    private void ResizeSelection(Point point, bool finish)
    {
        if (_selection == null) return;
        var view = _canvas.RenderSize;
        var startArea = _resizeStartArea;
        var dx = point.X - _resizeStartPoint.X;
        var dy = point.Y - _resizeStartPoint.Y;
        var left = startArea.Left;
        var top = startArea.Top;
        var right = startArea.Right;
        var bottom = startArea.Bottom;
        if (_resizeHandle is ResizeHandle.Left or ResizeHandle.TopLeft or ResizeHandle.BottomLeft)
            left = Math.Clamp(startArea.Left + dx, 0, Math.Max(0, right - MinimumSide));
        if (_resizeHandle is ResizeHandle.Right or ResizeHandle.TopRight or ResizeHandle.BottomRight)
            right = Math.Clamp(startArea.Right + dx, Math.Min(view.Width, left + MinimumSide), view.Width);
        if (_resizeHandle is ResizeHandle.Top or ResizeHandle.TopLeft or ResizeHandle.TopRight)
            top = Math.Clamp(startArea.Top + dy, 0, Math.Max(0, bottom - MinimumSide));
        if (_resizeHandle is ResizeHandle.Bottom or ResizeHandle.BottomLeft or ResizeHandle.BottomRight)
            bottom = Math.Clamp(startArea.Bottom + dy, Math.Min(view.Height, top + MinimumSide), view.Height);
        var next = new Rect(new Point(left, top), new Point(right, bottom));
        if (finish) { _selection.Resize(_screen, next); UpdateTranslationButton(); }
        UpdateSelectionVisuals(finish ? null : next);
    }

    private void MoveSelection(Point point, bool finish)
    {
        if (_selection == null) return;
        var view = _canvas.RenderSize;
        var area = _resizeStartArea;
        var dx = point.X - _resizeStartPoint.X;
        var dy = point.Y - _resizeStartPoint.Y;
        var left = Math.Clamp(area.Left + dx, 0, Math.Max(0, view.Width - area.Width));
        var top = Math.Clamp(area.Top + dy, 0, Math.Max(0, view.Height - area.Height));
        var next = new Rect(left, top, area.Width, area.Height);
        if (finish) { _selection.Move(_screen, next); UpdateTranslationButton(); }
        UpdateSelectionVisuals(finish ? null : next);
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
                MoveSelection(end, finish);
            }
            else if (_resizeHandle != ResizeHandle.None)
            {
                ResizeSelection(end, finish);
            }
            else if (_tool == Tool.Mosaic)
            {
                _selection.ContinueMosaicBrush(end, (int)Math.Round(_brushSizeSlider.Value));
                if (finish) _selection.Commit();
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
            if (finish && rect.Width >= MinimumSide && rect.Height >= MinimumSide)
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
        CancelTranslation();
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

    private void UpdateTranslationButton(string? progress = null)
    {
        bool translated = _selection?.HasTranslation == true;
        var caption = (TextBlock)_translate.Content;
        caption.Text = progress ?? (translated ? "原文" : "翻");
        caption.FontSize = progress != null ? 12 : translated ? 15 : 22;
        _translate.ToolTip = progress != null ? "正在翻译，点击取消" : translated ? "恢复原文" :
            "原位翻译 · 仅发送识别文字到 MyMemory，不上传截图";
        AutomationProperties.SetName(_translate, progress != null ? "取消翻译" : translated ? "恢复原文" : "翻译");
    }

    private void CancelTranslation()
    {
        if (_translating == null) return;
        _translating.Cancel();
        _translating = null;
        UpdateTranslationButton();
    }

    internal async Task TranslateSelection(Func<string, CancellationToken, Task<string>>? fetch = null)
    {
        if (_selection == null) return;
        if (_translating != null) { CancelTranslation(); return; }
        if (_selection.HasTranslation)
        {
            _selection.SetTranslation(null);
            UpdateTranslationButton();
            return;
        }

        using var request = new CancellationTokenSource();
        _translating = request;
        UpdateTranslationButton("识别中");
        try
        {
            var image = _selection.Render();
            var lines = new List<PositionedLine>();
            await TextWindow.Recognize(_selection.ForRecognition(image), lines);
            request.Token.ThrowIfCancellationRequested();
            var layer = await InlineTranslation.Create(image, lines, request.Token,
                (i, n) => UpdateTranslationButton(n == 1 ? "翻译中" : $"{i}/{n}"), fetch);
            if (!request.IsCancellationRequested) _selection.SetTranslation(layer);
        }
        catch (Exception ex)
        {
            if (!request.IsCancellationRequested && IsVisible)
                MessageBox.Show(this, ex is InvalidOperationException ? ex.Message : "翻译失败，请检查网络后重试。", "原位翻译");
        }
        finally
        {
            if (_translating == request)
            {
                _translating = null;
                UpdateTranslationButton();
            }
        }
    }

    private void ReadText()
    {
        CancelTranslation();
        try
        {
            var image = _selection!.Render();
            var input = _selection.ForRecognition(image);
            new TextWindow(image, TextWindow.Recognize(input)) { Owner = this }.ShowDialog();
        }
        catch (Exception ex)
        {
            if (IsVisible) MessageBox.Show(this, ex.Message, "文字处理失败");
        }
    }
}
