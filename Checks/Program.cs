using System;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Jietu;

static class Program
{
    [DllImport("user32.dll")]
    static extern IntPtr GetWindow(IntPtr handle, uint command);
    [DllImport("user32.dll")]
    static extern bool PostMessage(IntPtr handle, uint message, IntPtr wParam, IntPtr lParam);

    static void Check(bool ok, string name)
    {
        if (!ok) throw new Exception(name);
        Console.WriteLine("PASS " + name);
    }

    static int Pixel(BitmapSource image, int x, int y)
    {
        var data = new int[1];
        image.CopyPixels(new Int32Rect(x, y, 1, 1), data, 4, 0);
        return data[0] & 0xffffff;
    }

    [STAThread]
    static int Main()
    {
        var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        app.Startup += async (_, _) =>
        {
            try
            {
                var visual = new DrawingVisual();
                using (var dc = visual.RenderOpen())
                {
                    dc.DrawRectangle(Brushes.White, null, new Rect(0, 0, 600, 360));
                    for (int x = 0; x < 600; x += 2)
                        dc.DrawRectangle(Brushes.Black, null, new Rect(x, 180, 1, 180));
                    dc.DrawText(new FormattedText("截图工具  TEST CODE 123", CultureInfo.CurrentCulture,
                        FlowDirection.LeftToRight, new Typeface("Microsoft YaHei"), 36, Brushes.Black, 1), new Point(42, 72));
                }
                var source = new RenderTargetBitmap(600, 360, 96, 96, PixelFormats.Pbgra32);
                source.Render(visual);
                var selection = new SelectionImage(source, new Size(400, 240), new Rect(20, 20, 360, 200));
                var plain = selection.Render();
                Check(plain.PixelWidth == 540 && plain.PixelHeight == 300 && Pixel(plain, 2, 200) == 0 &&
                    Pixel(plain, 3, 200) == 0xffffff, "150% DPI crop and native pixels");
                var recognized = await TextWindow.Recognize(plain);
                Console.WriteLine("OCR [" + recognized + "]");
                var compact = recognized.Replace(" ", "");
                Check(recognized.Contains("截图工具") && compact.Contains("TESTCODE", StringComparison.OrdinalIgnoreCase)
                    && compact.Contains("123"), "local OCR");
                selection.Preview(Tool.Rectangle, new Point(120, 120), new Point(30, 30));
                Check(Pixel(selection.Render(), 15, 20) == 0xff0000, "reverse rectangle preview");
                selection.ClearPreview();
                Check(Pixel(selection.Render(), 15, 20) == 0xffffff, "cancel preview");
                void Draw(Tool tool, int x, int y, int endX, int endY)
                {
                    selection.Preview(tool, new Point(x, y), new Point(endX, endY));
                    selection.Commit();
                }
                Draw(Tool.Rectangle, 120, 120, 30, 30);
                Draw(Tool.Ellipse, 140, 30, 220, 110);
                Draw(Tool.Arrow, 350, 40, 250, 40);
                Draw(Tool.Arrow, 350, 98, 350, 38);
                Draw(Tool.Arrow, 240, 60, 450, 200);
                Draw(Tool.Mosaic, 80, 200, -10, 150);
                var result = selection.Render();
                Check(Pixel(result, 15, 20) == 0xff0000 && Pixel(result, 240, 15) == 0xff0000, "shapes");
                Check(Pixel(result, 357, 36) == 0xff0000 && Pixel(result, 501, 39) == 0xff0000 &&
                    Pixel(result, 390, 120) == 0xff0000, "left and up arrowheads and clipped diagonal");
                Check(Pixel(result, 0, 210) == Pixel(result, 1, 210) && Pixel(result, 92, 210) != Pixel(result, 93, 210),
                    "mosaic and unchanged exterior");
                foreach (var name in new[] { "test.png", "test.jpg", "test.JPEG" })
                {
                    using var stream = new MemoryStream();
                    CaptureWindow.Encode(result, name, stream);
                    stream.Position = 0;
                    var decoded = BitmapDecoder.Create(stream, BitmapCreateOptions.None, BitmapCacheOption.OnLoad);
                    var image = new FormatConvertedBitmap(decoded.Frames[0], PixelFormats.Bgra32, null, 0);
                    var corner = Pixel(image, 0, 0);
                    Check((name.EndsWith("png") ? decoded is PngBitmapDecoder : decoded is JpegBitmapDecoder)
                        && image.PixelWidth == 540 && image.PixelHeight == 300
                        && ((corner & 0xff) > 220 && ((corner >> 8) & 0xff) > 220 && ((corner >> 16) & 0xff) > 220)
                        && (Pixel(image, 15, 20) & 0xff) < 100 && Math.Abs((Pixel(image, 2, 210) & 255) - 128) < 45, name);
                }
                var input = "Hello + &#?\r\n100%";
                var url = TextWindow.TranslationUrl(input);
                Check(url.Contains("tl=zh-CN&text=" + Uri.EscapeDataString(input)) &&
                    TextWindow.TranslationUrl("中文").Contains("tl=en&") &&
                    TextWindow.TranslationUrl("日本語です").Contains("tl=zh-CN&"), "translation targets and escaping");
                var review = new TextWindow("中文", true);
                var panel = (DockPanel)review.Content;
                var editor = panel.Children.OfType<TextBox>().Single();
                var send = panel.Children.OfType<WrapPanel>().Single().Children.OfType<Button>().Last();
                Check(send.Content.ToString()!.EndsWith("英语"), "review Chinese");
                editor.Text = "Sample text";
                Check(send.Content.ToString()!.EndsWith("简中"), "edited target");
                editor.Clear();
                Check(!send.IsEnabled, "empty text cannot send");
                review.Close();
                var overlay = new CaptureWindow(source)
                {
                    WindowState = WindowState.Normal, Width = 600, Height = 360, Left = -30000,
                    Topmost = false, ShowActivated = false, ShowInTaskbar = false
                };
                overlay.Show();
                overlay.UpdateLayout();
                var grid = (Grid)overlay.Content;
                var toolbar = (Border)((Canvas)grid.Children[2]).Children[0];
                Check(toolbar.Visibility == Visibility.Collapsed, "toolbar initially hidden");
                var flags = System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance;
                var type = typeof(CaptureWindow);
                type.GetField("_start", flags)!.SetValue(overlay, new Point(grid.ActualWidth - 110, grid.ActualHeight - 80));
                type.GetMethod("Drag", flags)!.Invoke(overlay, new object[] { new Point(grid.ActualWidth, grid.ActualHeight), true });
                overlay.UpdateLayout();
                Check(Canvas.GetLeft(toolbar) + toolbar.ActualWidth <= grid.ActualWidth + 1 &&
                    Canvas.GetTop(toolbar) + toolbar.ActualHeight <= grid.ActualHeight - 80, "edge toolbar");
                void Click(string label) => ((WrapPanel)toolbar.Child).Children.OfType<Button>()
                    .Single(b => Equals(b.Content, label)).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                var handle = new WindowInteropHelper(overlay).Handle;
                var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(200) };
                var cancelled = false;
                timer.Tick += (_, _) =>
                {
                    var dialog = GetWindow(handle, 6); // GW_ENABLEDPOPUP
                    if (dialog == IntPtr.Zero || dialog == handle || GetWindow(dialog, 4) != handle) return;
                    cancelled = PostMessage(dialog, 0x0010, IntPtr.Zero, IntPtr.Zero); // WM_CLOSE
                    timer.Stop();
                };
                timer.Start();
                Click("保存到本地");
                timer.Stop();
                Click("箭头");
                type.GetField("_start", flags)!.SetValue(overlay, new Point(510, 290));
                type.GetMethod("Drag", flags)!.Invoke(overlay, new object[] { new Point(570, 290), true });
                var kept = (SelectionImage)type.GetField("_selection", flags)!.GetValue(overlay)!;
                Check(cancelled && overlay.IsVisible && Pixel(kept.Render(), 36, 10) == 0xff0000, "cancel Save As and draw again");
                Click("×");
                Check(!overlay.IsVisible, "discard via toolbar");
                app.Shutdown(0);
            }
            catch (Exception ex)
            {
                Console.Error.WriteLine(ex);
                app.Shutdown(1);
            }
        };
        return app.Run();
    }
}
