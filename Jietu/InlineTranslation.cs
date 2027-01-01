using System.Globalization;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Jietu;

internal static class InlineTranslation
{
    internal static List<PositionedLine> Paragraphs(IEnumerable<PositionedLine> lines, Size size)
    {
        var blocks = new List<PositionedLine>();
        var last = Rect.Empty;
        foreach (var line in lines.OrderBy(l => l.Bounds.Top).ThenBy(l => l.Bounds.Left))
        {
            var box = Rect.Intersect(line.Bounds, new Rect(size));
            var text = line.Text.Trim();
            if (box.Width < 1 || box.Height < 1 || !text.Any(char.IsLetter)) continue;
            // 合并左边对齐、行距紧凑的连续正文，不跨越标题间隙或左右栏。
            if (!last.IsEmpty && Math.Abs(box.Left - last.Left) < last.Height * .8 &&
                box.Top - last.Top >= last.Height * .6 && box.Top - last.Bottom <= last.Height * .52 &&
                box.Height >= last.Height * .65 && box.Height <= last.Height * 1.45 &&
                last.Width >= last.Height * 5 && last.Width >= box.Width * .72 &&
                !"。！？.!?:：".Contains(blocks[^1].Text[^1]))
            {
                var prior = blocks[^1];
                blocks[^1] = new(TextWindow.CleanLine(prior.Text + " " + text), Rect.Union(prior.Bounds, box));
            }
            else blocks.Add(new(text, box));
            last = box;
        }
        return blocks;
    }

    internal static async Task<DrawingGroup> Create(BitmapSource image, List<PositionedLine> lines,
        CancellationToken token, Action<int, int> progress,
        Func<string, CancellationToken, Task<string>>? fetch = null)
    {
        var blocks = Paragraphs(lines, new Size(image.PixelWidth, image.PixelHeight));
        if (blocks.Count == 0) throw new InvalidOperationException("没有识别到可翻译的文字，请调整选区。");
        var pair = TextWindow.LanguagePair(string.Join("\n", blocks.Select(b => b.Text)));
        var layer = new DrawingGroup();
        for (int i = 0; i < blocks.Count; i++)
        {
            token.ThrowIfCancellationRequested();
            progress(i + 1, blocks.Count);
            var (text, box) = blocks[i];
            var translated = await TextWindow.Translate(text, token, pair, fetch);
            token.ThrowIfCancellationRequested();
            var heights = lines.Where(l => box.Contains(l.Bounds.Left + l.Bounds.Width / 2,
                l.Bounds.Top + l.Bounds.Height / 2)).Select(l => l.Bounds.Height).Order().ToArray();
            double row = heights.Length == 0 ? box.Height : heights[heights.Length / 2];
            bool heading = i == 0 && blocks.Count > 1 && box.Height <= row * 1.2 &&
                blocks[1].Bounds.Height > row * 1.8 && blocks[1].Bounds.Top > box.Bottom;
            Draw(layer, image, box, translated, row, heading);
        }
        layer.Freeze();
        return layer;
    }

    private static void Draw(DrawingGroup layer, BitmapSource image, Rect box, string text, double row, bool heading)
    {
        var rect = new Int32Rect((int)box.Left, (int)box.Top, (int)Math.Ceiling(box.Right) - (int)box.Left,
            (int)Math.Ceiling(box.Bottom) - (int)box.Top);
        // shortcut: 用原区域的主色覆盖文字，复杂照片背景不做纹理修复。
        var pixels = new int[rect.Width * rect.Height];
        image.CopyPixels(rect, pixels, rect.Width * 4, 0);
        int rgb = pixels.Where((_, i) => i % Math.Max(1, pixels.Length / 2000) == 0)
            .GroupBy(p => p).MaxBy(g => g.Count())!.Key;
        var bg = Color.FromRgb((byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb);
        var ink = bg.R * 3 + bg.G * 6 + bg.B > 1450 ? Brushes.Black : Brushes.White;
        var face = new Typeface(new FontFamily("Microsoft YaHei UI"), FontStyles.Normal,
            heading ? FontWeights.Bold : FontWeights.Normal, FontStretches.Normal);
        double font = Math.Clamp(row * .78, 9, 120);
        var layout = new FormattedText(text, CultureInfo.CurrentCulture, FlowDirection.LeftToRight,
            face, font, ink, 1) { MaxTextWidth = box.Width, Trimming = TextTrimming.None };
        while (true)
        {
            layout.LineHeight = font * 1.28;
            if (layout.Height <= box.Height && layout.Width <= box.Width) break;
            font -= .5;
            if (font < 7) throw new InvalidOperationException("译文过长，无法在原位置完整显示。请缩小选区，分段翻译。");
            layout.SetFontSize(font);
        }
        using var dc = layer.Append();
        dc.DrawRectangle(new SolidColorBrush(bg), null, new Rect(rect.X, rect.Y, rect.Width, rect.Height));
        dc.PushClip(new RectangleGeometry(box));
        dc.DrawText(layout, new Point(box.Left, box.Top + (box.Height - layout.Height) / 2));
        dc.Pop();
    }
}
