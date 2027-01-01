using System.Collections.Generic;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Jietu;

internal enum Tool { Arrow, Rectangle, Ellipse, Mosaic }

internal sealed class SelectionImage
{
    private readonly DrawingGroup _drawing = new();
    private int _baseLayers = 1;
    private DrawingGroup? _translation;
    public bool HasTranslation => _translation != null;

    public void SetTranslation(DrawingGroup? layer)
    {
        if (_translation != null) _drawing.Children.Remove(_translation);
        _translation = layer;
        // 调整尺寸后第 2 层是已合成的旧底图，译文必须在它上面。
        if (layer != null) _drawing.Children.Insert(_baseLayers, layer);
        _mosaic = null;
    }

    private Rect _bounds;
    private readonly Pen _pen;
    private BitmapSource? _mosaic;
    private Drawing? _preview;
    private Geometry? _brushMask;
    private List<Point>? _brushPoints;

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
        SetTranslation(null);
        var oldArea = Area;
        var oldImage = Render();
        var crop = Pixels(selection, _sx, _sy, screen.PixelWidth, screen.PixelHeight);
        Area = new Rect(crop.X / _sx, crop.Y / _sy, crop.Width / _sx, crop.Height / _sy);
        _bounds = new Rect(0, 0, crop.Width, crop.Height);
        _drawing.Children.Clear();
        _drawing.ClipGeometry = new RectangleGeometry(_bounds);
        _drawing.Children.Add(new ImageDrawing(new CroppedBitmap(screen, crop), _bounds));

        var offset = new Vector((oldArea.X - Area.X) * _sx, (oldArea.Y - Area.Y) * _sy);
        _baseLayers = 2;
        _drawing.Children.Add(new ImageDrawing(oldImage,
            new Rect(offset.X, offset.Y, oldImage.PixelWidth, oldImage.PixelHeight)));
        _mosaic = null;
        _preview = null;
        _brushMask = null;
        _brushPoints = null;
    }

    public void Move(BitmapSource screen, Rect selection)
    {
        SetTranslation(null);
        _baseLayers = 1;
        var crop = Pixels(selection, _sx, _sy, screen.PixelWidth, screen.PixelHeight);
        Area = new Rect(crop.X / _sx, crop.Y / _sy, crop.Width / _sx, crop.Height / _sy);
        _bounds = new Rect(0, 0, crop.Width, crop.Height);
        _drawing.Children.Clear();
        _drawing.ClipGeometry = new RectangleGeometry(_bounds);
        _drawing.Children.Add(new ImageDrawing(new CroppedBitmap(screen, crop), _bounds));
        _mosaic = null;
        _preview = null;
        _brushMask = null;
        _brushPoints = null;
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
        RemovePreview();
        _brushPoints = null;
    }

    public void Preview(Tool tool, Point start, Point end)
    {
        ClearPreview();
        if (tool == Tool.Mosaic) return;
        var a = Local(start);
        var b = Local(end);
        var rect = new Rect(a, b);
        if (tool == Tool.Arrow ? (b - a).Length < 2 : rect.Width < 1 || rect.Height < 1) return;

        Geometry shape = tool switch
        {
            Tool.Rectangle => new RectangleGeometry(rect),
            Tool.Ellipse => new EllipseGeometry(rect),
            _ => Arrow(a, b)
        };
        _preview = new GeometryDrawing(null, _pen, shape);
        _drawing.Children.Add(_preview);
    }

    public void BeginMosaicBrush(Point point, int brushSize)
    {
        ClearPreview();
        _mosaic ??= Pixelate();
        _brushPoints = new List<Point> { Local(point) };
        UpdateMosaicBrush(brushSize);
    }

    public void ContinueMosaicBrush(Point point, int brushSize)
    {
        if (_brushPoints == null) return;
        var next = Local(point);
        if ((_brushPoints[^1] - next).LengthSquared > .25) _brushPoints.Add(next);
        UpdateMosaicBrush(brushSize);
    }

    private void UpdateMosaicBrush(int brushSize)
    {
        RemovePreview();
        if (_brushPoints == null || _mosaic == null) return;
        if (_brushPoints.Count == 1)
        {
            var point = _brushPoints[0];
            _brushMask = new EllipseGeometry(new Rect(point.X - brushSize / 2d, point.Y - brushSize / 2d,
                brushSize, brushSize));
        }
        else
        {
            var path = new StreamGeometry();
            using (var context = path.Open())
            {
                context.BeginFigure(_brushPoints[0], false, false);
                context.PolyLineTo(_brushPoints.GetRange(1, _brushPoints.Count - 1), true, false);
            }
            var pen = new Pen(Brushes.Black, brushSize)
            {
                StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round, LineJoin = PenLineJoin.Round
            };
            _brushMask = path.GetWidenedPathGeometry(pen);
        }
        var brush = new DrawingGroup { ClipGeometry = _brushMask };
        brush.Children.Add(new ImageDrawing(_mosaic, _bounds));
        _preview = brush;
        _drawing.Children.Add(brush);
    }

    private void RemovePreview()
    {
        if (_preview != null) _drawing.Children.Remove(_preview);
        _preview = null;
        _brushMask = null;
    }

    public void Commit()
    {
        // 只保留打码区域，避免每次打码都留下一张全尺寸位图。
        if (_preview is ImageDrawing tile) tile.ImageSource = new WriteableBitmap((BitmapSource)tile.ImageSource);
        else if (_preview is DrawingGroup brush && _brushMask != null)
        {
            var bounds = Rect.Intersect(_brushMask.Bounds, _bounds);
            var crop = Pixels(bounds, 1, 1, (int)_bounds.Width, (int)_bounds.Height);
            var visual = new DrawingVisual();
            using (var dc = visual.RenderOpen())
            {
                dc.PushTransform(new TranslateTransform(-crop.X, -crop.Y));
                dc.DrawDrawing(brush);
                dc.Pop();
            }
            var tileImage = new RenderTargetBitmap(crop.Width, crop.Height, 96, 96, PixelFormats.Pbgra32);
            tileImage.Render(visual);
            tileImage.Freeze();
            _drawing.Children.Remove(brush);
            _drawing.Children.Add(new ImageDrawing(tileImage,
                new Rect(crop.X, crop.Y, crop.Width, crop.Height)));
        }
        _preview = null;
        _brushMask = null;
        _brushPoints = null;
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

    internal BitmapSource ForRecognition(BitmapSource image)
    {
        var background = (ImageDrawing)_drawing.Children[0];
        return OcrEdges.Clean(image, (CroppedBitmap)background.ImageSource);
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
