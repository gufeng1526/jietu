using System.Diagnostics;
using System.Windows;
using System.Text;
using System.Threading.Tasks;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Sdcb.SimdPaddleOCR;
using Sdcb.SimdPaddleOCR.Models.ChineseV6Medium;

namespace Jietu;

internal record struct PositionedLine(string Text, Rect Bounds);

internal static class PaddleText
{
    private static readonly object Gate = new();
    private static Process? _worker;
    private static int _request;

    internal static string Read(BitmapSource image, List<PositionedLine>? lines = null)
    {
        // 小选区放大，减少中英文间空格丢失；大图不额外放大。
        double zoom = Math.Max(image.PixelWidth, image.PixelHeight) <= 900 ? 2 : 1;
        if (zoom == 2)
            image = new TransformedBitmap(image, new ScaleTransform(2, 2));
        var input = new FormatConvertedBitmap(image, PixelFormats.Bgr24, null, 0);
        int stride = checked(input.PixelWidth * 3);
        var pixels = new byte[checked(stride * input.PixelHeight)];
        input.CopyPixels(pixels, stride, 0);

        lock (Gate)
        {
            int request = ++_request;
            try
            {
                _worker ??= Process.Start(new ProcessStartInfo(System.IO.Path.Combine(AppContext.BaseDirectory, "Jietu.exe"), "--ocr")
                {
                    UseShellExecute = false, CreateNoWindow = true,
                    RedirectStandardInput = true, RedirectStandardOutput = true,
                    StandardInputEncoding = new UTF8Encoding(false)
                }) ?? throw new InvalidOperationException("无法启动本地识别。");

                using var writer = new BinaryWriter(_worker.StandardInput.BaseStream, Encoding.UTF8, leaveOpen: true);
                using var reader = new BinaryReader(_worker.StandardOutput.BaseStream, Encoding.UTF8, leaveOpen: true);
                writer.Write(input.PixelWidth);
                writer.Write(input.PixelHeight);
                writer.Write(lines != null);
                writer.Write(pixels);
                writer.Flush();
                var text = reader.ReadString();
                if (lines != null)
                {
                    int count = reader.ReadInt32();
                    for (int i = 0; i < count; i++)
                    {
                        var value = reader.ReadString();
                        var bounds = new Rect(reader.ReadDouble() / zoom, reader.ReadDouble() / zoom,
                            reader.ReadDouble() / zoom, reader.ReadDouble() / zoom);
                        lines.Add(new(value, bounds));
                    }
                }
                _ = ReleaseAfterIdle(request);
                return text;
            }
            catch
            {
                StopWorker();
                throw;
            }
        }
    }

    private static async Task ReleaseAfterIdle(int request)
    {
        await Task.Delay(TimeSpan.FromSeconds(10)).ConfigureAwait(false);
        lock (Gate)
        {
            if (request == _request) StopWorker();
        }
    }

    private static void StopWorker()
    {
        using var worker = _worker;
        _worker = null;
        // 关闭输入管道让识别进程自行退出，释放模型和运行时缓存。
        worker?.StandardInput.BaseStream.Close();
    }

    internal static async Task RunWorker()
    {
        using var reader = new BinaryReader(Console.OpenStandardInput());
        using var writer = new BinaryWriter(Console.OpenStandardOutput());
        using var engine = await PaddleOcrAll.LoadAsync(ChineseV6MediumModels.Default).ConfigureAwait(false);
        while (true)
        {
            int width = reader.ReadInt32();
            int height = reader.ReadInt32();
            if (width <= 0 || height <= 0 || (long)width * height > 64 * 1024 * 1024)
                throw new InvalidDataException();
            bool locate = reader.ReadBoolean();
            var pixels = new byte[width * height * 3];
            reader.BaseStream.ReadExactly(pixels);
            var result = engine.Run(pixels, width, height, width * 3);
            writer.Write(result.Text);
            if (locate)
            {
                writer.Write(result.Lines.Length);
                foreach (var line in result.Lines)
                {
                    var box = Rect.Empty;
                    for (int i = 0; i < 4; i++)
                        box.Union(new Point(line.Box[i].X, line.Box[i].Y));
                    writer.Write(line.Text);
                    writer.Write(box.X);
                    writer.Write(box.Y);
                    writer.Write(box.Width);
                    writer.Write(box.Height);
                }
            }
            writer.Flush();
        }
    }
}
