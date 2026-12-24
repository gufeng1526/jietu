using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;

namespace Jietu;

internal sealed class CaptureWindow : Window
{
    private readonly BitmapSource _screen;
    private readonly System.Windows.Controls.Image _image;
    private readonly Canvas _canvas;
    private readonly System.Windows.Shapes.Rectangle _selection;
    private System.Windows.Point _start;
    private bool _dragging;

    public event EventHandler<Rect>? SelectionMade;
    public event EventHandler? Cancelled;

    public CaptureWindow(BitmapSource screen)
    {
        _screen = screen;
        WindowStyle = WindowStyle.None;
        ResizeMode = ResizeMode.NoResize;
        WindowState = WindowState.Maximized;
        Topmost = true;
        Cursor = Cursors.Cross;
        Background = Brushes.Black;
        _image = new System.Windows.Controls.Image { Source = screen, Stretch = Stretch.Fill, IsHitTestVisible = false };
        _selection = new System.Windows.Shapes.Rectangle { Stroke = Brushes.DodgerBlue, StrokeThickness = 2, Fill = new SolidColorBrush(Color.FromArgb(35, 40, 130, 255)), Visibility = Visibility.Collapsed };
        _canvas = new Canvas { Background = Brushes.Transparent };
        _canvas.Children.Add(_image);
        _canvas.Children.Add(_selection);
        Content = _canvas;
        KeyDown += (_, e) => { if (e.Key == Key.Escape) { Cancelled?.Invoke(this, EventArgs.Empty); Close(); } };
        MouseLeftButtonDown += OnMouseDown;
        MouseMove += OnMouseMove;
        MouseLeftButtonUp += OnMouseUp;
    }

    private void OnMouseDown(object sender, MouseButtonEventArgs e)
    {
        _start = e.GetPosition(_canvas);
        _dragging = true;
        _selection.Visibility = Visibility.Visible;
        CaptureMouse();
    }

    private void OnMouseMove(object sender, System.Windows.Input.MouseEventArgs e)
    {
        if (!_dragging) return;
        var p = e.GetPosition(_canvas);
        Canvas.SetLeft(_selection, Math.Min(_start.X, p.X));
        Canvas.SetTop(_selection, Math.Min(_start.Y, p.Y));
        _selection.Width = Math.Abs(p.X - _start.X);
        _selection.Height = Math.Abs(p.Y - _start.Y);
    }

    private void OnMouseUp(object sender, MouseButtonEventArgs e)
    {
        if (!_dragging) return;
        _dragging = false;
        ReleaseMouseCapture();
        var end = e.GetPosition(_canvas);
        var rect = new Rect(Math.Min(_start.X, end.X), Math.Min(_start.Y, end.Y), Math.Abs(end.X - _start.X), Math.Abs(end.Y - _start.Y));
        if (rect.Width >= 3 && rect.Height >= 3) SelectionMade?.Invoke(this, rect);
        else Cancelled?.Invoke(this, EventArgs.Empty);
        Close();
    }
}
