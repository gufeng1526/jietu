using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Jietu;

internal static class OcrEdges
{
    // 只用选区外侧一像素验证笔画是否跨界；它不进入识别图。
    internal static BitmapSource Clean(BitmapSource image, CroppedBitmap crop)
    {
        var area = crop.SourceRect;
        var screen = crop.Source;
        int w = image.PixelWidth, h = image.PixelHeight;
        if (w < 8 || h < 8) return image;
        if (screen.Format != PixelFormats.Pbgra32 && screen.Format != PixelFormats.Bgra32 &&
            screen.Format != PixelFormats.Bgr32)
            screen = new FormatConvertedBitmap(screen, PixelFormats.Bgra32, null, 0);

        WriteableBitmap? output = null;
        if (area.Y > 0) Scan(true, false, new Int32Rect(area.X, area.Y - 1, w, 1));
        if (area.Y + h < screen.PixelHeight) Scan(true, true, new Int32Rect(area.X, area.Y + h, w, 1));
        if (area.X > 0) Scan(false, false, new Int32Rect(area.X - 1, area.Y, 1, h));
        if (area.X + w < screen.PixelWidth) Scan(false, true, new Int32Rect(area.X + w, area.Y, 1, h));
        if (output == null) return image;
        output.Freeze();
        return output;

        void Scan(bool horizontal, bool reverse, Int32Rect outside)
        {
            int length = horizontal ? w : h;
            // shortcut: 只检查边缘 64 像素；超大标题需改为按字号估算扫描深度。
            int depth = Math.Min(horizontal ? h : w, 64);
            var strip = horizontal ? new Int32Rect(0, reverse ? h - depth : 0, w, depth)
                                   : new Int32Rect(reverse ? w - depth : 0, 0, depth, h);
            var pixels = new int[length * depth];
            var neighbor = new int[length];
            image.CopyPixels(strip, pixels, strip.Width * 4, 0);
            screen.CopyPixels(outside, neighbor, outside.Width * 4, 0);

            // 保守处理：背景杂乱或没有明显字间空隙时，保留原图。
            var histogram = new int[256];
            foreach (int color in pixels) histogram[Gray(color)]++;
            int bg = Array.IndexOf(histogram, histogram.Max());
            if (histogram[bg] < pixels.Length / 3) return;
            int background = Array.Find(pixels, color => Gray(color) == bg);
            int Index(int pos, int step)
            {
                int offset = reverse ? depth - 1 - step : step;
                return horizontal ? offset * w + pos : pos * depth + offset;
            }
            bool Ink(int pos, int step) => Math.Abs(Gray(pixels[Index(pos, step)]) - bg) >= 36;
            bool Occupied(int pos)
            {
                for (int step = 0; step < depth; step++)
                    if (Ink(pos, step)) return true;
                return false;
            }

            for (int i = 0; i < length;)
            {
                if (!Occupied(i)) { i++; continue; }
                int start = i, crossings = 0, last = i;
                // 同一行的汉字部件可能被几个空白列隔开。
                while (i < length && i - last <= (horizontal ? 7 : 1))
                {
                    if (!Occupied(i)) { i++; continue; }
                    last = i;
                    int inner = Gray(pixels[Index(i, 0)]) - bg;
                    int outer = Gray(neighbor[i]) - bg;
                    if (Math.Abs(inner) >= 60 && Math.Abs(outer) >= 60 && Math.Sign(inner) == Math.Sign(outer))
                        crossings++;
                    i++;
                }
                i = last + 1;
                int span = i - start;
                if (crossings < 2 || span < 4 || (!horizontal && span > 80)) continue;
                int end = 0;
                for (; end < depth; end++)
                {
                    int j = start;
                    // 小字号的字间空列常带有上一笔留下的浅色抗锯齿像素。
                    while (j < i && Math.Abs(Gray(pixels[Index(j, end)]) - bg) < (horizontal ? 36 : 80)) j++;
                    if (j == i) break;
                }
                if (end == 0 || end == depth || end > (horizontal ? Math.Min(48, span) : span * .82)) continue;
                output ??= new WriteableBitmap(image);
                var mask = horizontal ? new Int32Rect(start, reverse ? h - end : 0, span, end)
                                      : new Int32Rect(reverse ? w - end : 0, start, end, span);
                var fill = new int[span * end];
                Array.Fill(fill, background);
                output.WritePixels(mask, fill, mask.Width * 4, 0);
            }
        }
    }

    private static int Gray(int color) => ((color & 255) + 2 * ((color >> 8) & 255) + ((color >> 16) & 255)) / 4;
}
