using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;

namespace Jietu;

internal sealed class CaptureWindow : Window
{
    private readonly Canvas _canvas = new();
    private readonly Rectangle _selection = new() { Stroke = Brushes.DodgerBlue, StrokeThickness = 2, Fill = new SolidColorBrush(Color.FromArgb(28, 40, 130, 255)), Visibility = Visibility.Collapsed };
    private readonly Border _toolbar;
    private Point _start;
    private Rect _selectedRect;
    private bool _dragging;
    private bool _selected;

    public event EventHandler<Rect>? SelectionMade;
    public event EventHandler? Confirmed;
    public event EventHandler? SaveRequested;
    public event EventHandler? Cancelled;

    public CaptureWindow(BitmapSource screen)
    {
        WindowStyle = WindowStyle.None;
        ResizeMode = ResizeMode.NoResize;
        WindowState = WindowState.Maximized;
        Topmost = true;
        Cursor = Cursors.Cross;
        Background = Brushes.Black;
        _canvas.Children.Add(new Image { Source = screen, Stretch = Stretch.Fill, IsHitTestVisible = false });
        _canvas.Children.Add(_selection);
        _toolbar = BuildToolbar();
        _toolbar.Visibility = Visibility.Collapsed;
        _canvas.Children.Add(_toolbar);
        Content = _canvas;
        KeyDown += (_, e) => { if (e.Key == Key.Escape) { Cancelled?.Invoke(this, EventArgs.Empty); Close(); } };
        MouseLeftButtonDown += OnMouseDown;
        MouseMove += OnMouseMove;
        MouseLeftButtonUp += OnMouseUp;
    }

    private Border BuildToolbar()
    {
        var row = new StackPanel { Orientation = Orientation.Horizontal };
        AddButton(row, "×", () => { Cancelled?.Invoke(this, EventArgs.Empty); Close(); });
        AddButton(row, "✓", () => Confirmed?.Invoke(this, EventArgs.Empty), "#D9F5DF");
        AddButton(row, "保存到本地", () => SaveRequested?.Invoke(this, EventArgs.Empty));
        AddButton(row, "提取文字", () => MessageBox.Show("文字识别尚未接通。", "提取文字"));
        AddButton(row, "翻译", () => MessageBox.Show("翻译服务尚未配置。", "翻译文字"));
        AddButton(row, "马赛克", () => MessageBox.Show("马赛克工具尚未接通。", "马赛克"));
        AddButton(row, "箭头", () => MessageBox.Show("箭头标注即将接入。", "箭头"));
        AddButton(row, "画圈", () => MessageBox.Show("画圈标注即将接入。", "画圈"));
        AddButton(row, "矩形", () => MessageBox.Show("矩形标注即将接入。", "矩形"));
        return new Border { Background = Brushes.White, BorderBrush = new SolidColorBrush(Color.FromRgb(220, 223, 228)), BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(8), Padding = new Thickness(5), Child = row, Effect = new System.Windows.Media.Effects.DropShadowEffect { BlurRadius = 14, ShadowDepth = 2, Opacity = .2 } };
    }

    private static void AddButton(Panel panel, string label, Action action, string? background = null)
    {
        var button = new Button { Content = label, Padding = new Thickness(9, 6, 9, 6), Margin = new Thickness(2), BorderThickness = new Thickness(0), Background = background is null ? Brushes.Transparent : (Brush)new BrushConverter().ConvertFromString(background)! };
        button.Click += (_, _) => action();
        panel.Children.Add(button);
    }

    public void SetSelection(Rect rect)
    {
        _selected = true;
        _selectedRect = rect;
        _selection.Visibility = Visibility.Visible;
        Canvas.SetLeft(_selection, rect.X); Canvas.SetTop(_selection, rect.Y);
        _selection.Width = rect.Width; _selection.Height = rect.Height;
        _toolbar.Visibility = Visibility.Visible;
        _toolbar.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        var x = Math.Clamp(rect.Left, 0, Math.Max(0, ActualWidth - _toolbar.DesiredSize.Width));
        var below = rect.Bottom + 8;
        var y = below + _toolbar.DesiredSize.Height <= ActualHeight ? below : Math.Max(0, rect.Top - _toolbar.DesiredSize.Height - 8);
        Canvas.SetLeft(_toolbar, x); Canvas.SetTop(_toolbar, y);
        Cursor = Cursors.Arrow;
    }

    private void OnMouseDown(object sender, MouseButtonEventArgs e)
    {
        if (_selected) return;
        _start = e.GetPosition(_canvas); _dragging = true; _selection.Visibility = Visibility.Visible; CaptureMouse();
    }

    private void OnMouseMove(object sender, MouseEventArgs e)
    {
        if (!_dragging) return;
        var p = e.GetPosition(_canvas);
        Canvas.SetLeft(_selection, Math.Min(_start.X, p.X)); Canvas.SetTop(_selection, Math.Min(_start.Y, p.Y));
        _selection.Width = Math.Abs(p.X - _start.X); _selection.Height = Math.Abs(p.Y - _start.Y);
    }

    private void OnMouseUp(object sender, MouseButtonEventArgs e)
    {
        if (!_dragging) return;
        _dragging = false; ReleaseMouseCapture();
        var end = e.GetPosition(_canvas);
        var rect = new Rect(Math.Min(_start.X, end.X), Math.Min(_start.Y, end.Y), Math.Abs(end.X - _start.X), Math.Abs(end.Y - _start.Y));
        if (rect.Width >= 3 && rect.Height >= 3) SelectionMade?.Invoke(this, rect);
        else { _selection.Visibility = Visibility.Collapsed; }
    }
}
