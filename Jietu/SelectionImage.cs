using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Jietu;

internal enum Tool { Arrow, Rectangle, Ellipse, Mosaic }

internal sealed class SelectionImage
{
    private readonly DrawingGroup _drawing = new();
    private Rect _bounds;
    private readonly Pen _pen;
    private BitmapSource? _mosaic;
    private Drawing? _preview;

    public DrawingImage Image { get; }
    public Rect Area { get; private set; }
    private readonly double _sx, _sy;

    public SelectionImage(BitmapSource screen, Size view, Rect selection)
    {
        _sx = screen.PixelWidth / view.Width;
        _sy = screen.PixelHeight / view.Height;
        var crop = Pixels(selection, _sx, _sy, screen.PixelWidth, screen.PixelHeight);
        Area = new Rect(crop.X / _sx, crop.Y / _sy, crop.Width / _sx, crop.Height / _sy);
        _bounds = new Rect(0, 0, crop.Width, crop.Height);
        _pen = new Pen(Brushes.Red, 3 * _sx) { LineJoin = PenLineJoin.Round };
        _drawing.ClipGeometry = new RectangleGeometry(_bounds);
        _drawing.Children.Add(new ImageDrawing(new CroppedBitmap(screen, crop), _bounds));
        Image = new DrawingImage(_drawing);
    }

    public void Resize(BitmapSource screen, Rect selection)
    {
        var oldArea = Area;
        var oldImage = Render();
        var crop = Pixels(selection, _sx, _sy, screen.PixelWidth, screen.PixelHeight);
        Area = new Rect(crop.X / _sx, crop.Y / _sy, crop.Width / _sx, crop.Height / _sy);
        _bounds = new Rect(0, 0, crop.Width, crop.Height);
        _drawing.Children.Clear();
        _drawing.ClipGeometry = new RectangleGeometry(_bounds);
        _drawing.Children.Add(new ImageDrawing(new CroppedBitmap(screen, crop), _bounds));

        var offset = new Vector((oldArea.X - Area.X) * _sx, (oldArea.Y - Area.Y) * _sy);
        _drawing.Children.Add(new ImageDrawing(oldImage,
            new Rect(offset.X, offset.Y, oldImage.PixelWidth, oldImage.PixelHeight)));
        _mosaic = null;
        _preview = null;
    }

    public void Move(BitmapSource screen, Rect selection)
    {
        var crop = Pixels(selection, _sx, _sy, screen.PixelWidth, screen.PixelHeight);
        Area = new Rect(crop.X / _sx, crop.Y / _sy, crop.Width / _sx, crop.Height / _sy);
        _bounds = new Rect(0, 0, crop.Width, crop.Height);
        _drawing.Children.Clear();
        _drawing.ClipGeometry = new RectangleGeometry(_bounds);
        _drawing.Children.Add(new ImageDrawing(new CroppedBitmap(screen, crop), _bounds));
        _mosaic = null;
        _preview = null;
    }

    private static Int32Rect Pixels(Rect r, double sx, double sy, int width, int height)
    {
        int x = Math.Clamp((int)Math.Floor(r.Left * sx), 0, width - 1);
        int y = Math.Clamp((int)Math.Floor(r.Top * sy), 0, height - 1);
        return new Int32Rect(x, y, Math.Clamp((int)Math.Ceiling(r.Right * sx) - x, 1, width - x),
            Math.Clamp((int)Math.Ceiling(r.Bottom * sy) - y, 1, height - y));
    }

    private Point Local(Point p) => new(
        Math.Clamp((p.X - Area.X) * _sx, 0, _bounds.Width),
        Math.Clamp((p.Y - Area.Y) * _sy, 0, _bounds.Height));

    public void ClearPreview()
    {
        if (_preview != null) _drawing.Children.Remove(_preview);
        _preview = null;
    }

    public void Preview(Tool tool, Point start, Point end)
    {
        ClearPreview();
        var a = Local(start);
        var b = Local(end);
        var rect = new Rect(a, b);
        if (tool == Tool.Arrow ? (b - a).Length < 2 : rect.Width < 1 || rect.Height < 1) return;

        if (tool == Tool.Mosaic)
        {
            _mosaic ??= Pixelate();
            var box = Pixels(rect, 1, 1, (int)_bounds.Width, (int)_bounds.Height);
            _preview = new ImageDrawing(new CroppedBitmap(_mosaic, box),
                new Rect(box.X, box.Y, box.Width, box.Height));
        }
        else
        {
            Geometry shape = tool switch
            {
                Tool.Rectangle => new RectangleGeometry(rect),
                Tool.Ellipse => new EllipseGeometry(rect),
                _ => Arrow(a, b)
            };
            _preview = new GeometryDrawing(null, _pen, shape);
        }
        _drawing.Children.Add(_preview);
    }

    public void Commit()
    {
        // 只保留打码区域，避免每次打码都留下一张全尺寸位图。
        if (_preview is ImageDrawing tile) tile.ImageSource = new WriteableBitmap((BitmapSource)tile.ImageSource);
        _preview = null;
        _mosaic = null;
    }

    private Geometry Arrow(Point a, Point b)
    {
        var direction = b - a;
        var back = direction * Math.Min(.6, 12 * _sx / direction.Length);
        var side = new Vector(-back.Y, back.X) * .5;
        var arrow = new StreamGeometry();
        using var path = arrow.Open();
        path.BeginFigure(a, false, false);
        path.LineTo(b, true, false);
        path.BeginFigure(b - back + side, false, false);
        path.LineTo(b, true, false);
        path.LineTo(b - back - side, true, false);
        return arrow;
    }

    private BitmapSource Pixelate()
    {
        var small = new TransformedBitmap(Render(), new ScaleTransform(
            Math.Max(1 / _bounds.Width, 1 / (14 * _sx)),
            Math.Max(1 / _bounds.Height, 1 / (14 * _sy))));
        var visual = new DrawingVisual();
        RenderOptions.SetBitmapScalingMode(visual, BitmapScalingMode.NearestNeighbor);
        using (var dc = visual.RenderOpen()) dc.DrawImage(small, _bounds);
        return Rasterize(visual);
    }

    public BitmapSource Render()
    {
        var visual = new DrawingVisual();
        using (var dc = visual.RenderOpen()) dc.DrawDrawing(_drawing);
        return Rasterize(visual);
    }

    private BitmapSource Rasterize(DrawingVisual visual)
    {
        var result = new RenderTargetBitmap((int)_bounds.Width, (int)_bounds.Height, 96, 96, PixelFormats.Pbgra32);
        result.Render(visual);
        result.Freeze();
        return result;
    }
}
