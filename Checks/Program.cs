using System;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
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
    static int Main(string[] args)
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
                var adjustable = new SelectionImage(source, new Size(400, 240), new Rect(20, 20, 360, 200));
                adjustable.Resize(source, new Rect(20, 20, 240, 180));
                Check(adjustable.Render().PixelWidth == 360 && adjustable.Render().PixelHeight == 270,
                    "resize selection after capture");
                adjustable.Move(source, new Rect(100, 50, 240, 180));
                Check(Math.Abs(adjustable.Area.X - 100) < .01 && Math.Abs(adjustable.Area.Y - 50) < .01,
                    "move selection after capture");
                var recognized = await TextWindow.Recognize(plain);
                var workerField = typeof(PaddleText).GetField("_worker",
                    System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static)!;
                var firstWorker = (System.Diagnostics.Process)workerField.GetValue(null)!;
                Console.WriteLine("OCR [" + recognized + "]");
                var compact = recognized.Replace(" ", "");
                Check(recognized.Contains("截图工具") && compact.Contains("TESTCODE", StringComparison.OrdinalIgnoreCase)
                    && compact.Contains("123"), "local OCR");
                foreach (int fontSize in new[] { 16, 32 })
                foreach (bool dark in new[] { false, true })
                {
                    var lines = new DrawingVisual();
                    using (var dc = lines.RenderOpen())
                    {
                        dc.DrawRectangle(dark ? Brushes.Black : Brushes.White, null, new Rect(0, 0, 440, 170));
                        foreach (var (edgeY, line) in new[] { (0, "第一行内容"), (52, "截图提取文字测试"), (104, "最后一行内容") })
                            dc.DrawText(new FormattedText(line, CultureInfo.GetCultureInfo("zh-CN"), FlowDirection.LeftToRight,
                                new Typeface("Microsoft YaHei"), fontSize, dark ? Brushes.White : Brushes.Black, 1), new Point(20, edgeY));
                    }
                    var screen = new RenderTargetBitmap(440, 170, 96, 96, PixelFormats.Pbgra32);
                    screen.Render(lines);
                    var crop = new SelectionImage(screen, new Size(440, 170), new Rect(20 + fontSize / 2, 50, 7 * fontSize, 52));
                    var original = crop.Render();
                    var before = new int[original.PixelWidth * original.PixelHeight];
                    original.CopyPixels(before, original.PixelWidth * 4, 0);
                    Check((await TextWindow.Recognize(crop.ForRecognition(original))).Trim() == "图提取文字测",
                        "drop clipped left and right characters, dark=" + dark);
                    var after = new int[before.Length];
                    original.CopyPixels(after, original.PixelWidth * 4, 0);
                    Check(before.SequenceEqual(after), "edge filtering leaves screenshot pixels intact");
                    crop.Resize(screen, new Rect(10, fontSize * .65, 290, 104));
                    Check((await TextWindow.Recognize(crop.ForRecognition(crop.Render()))).Trim() == "截图提取文字测试",
                        "drop partial top and bottom lines after resize, dark=" + dark);
                    crop.Move(screen, new Rect(20, 52, 8 * fontSize, 48));
                    var full = crop.Render();
                    Check(ReferenceEquals(full, crop.ForRecognition(full)), "retain complete edge characters after move");
                }
                const string pathSample = @"F:\My Tools\App_07\Run-2.exe";
                var pathVisual = new DrawingVisual();
                using (var dc = pathVisual.RenderOpen())
                {
                    dc.DrawRectangle(Brushes.White, null, new Rect(0, 0, 320, 45));
                    dc.DrawText(new FormattedText(pathSample, CultureInfo.InvariantCulture, FlowDirection.LeftToRight,
                        new Typeface("Consolas"), 15, Brushes.Gray, 1), new Point(10, 10));
                }
                var pathImage = new RenderTargetBitmap(320, 45, 96, 96, PixelFormats.Pbgra32);
                pathImage.Render(pathVisual);
                pathImage.Freeze();
                Check(await System.Threading.Tasks.Task.Run(() => PaddleText.Read(pathImage)) == pathSample && await TextWindow.Recognize(pathImage) == pathSample,
                    "embedded OCR and capture entry preserve mixed-case path and spaces");
                foreach (var ink in new[] { Brushes.Black, Brushes.White, Brushes.DarkGray })
                {
                    var sample = new DrawingVisual();
                    using (var dc = sample.RenderOpen())
                    {
                        dc.DrawRectangle(ink == Brushes.White ? Brushes.Black : Brushes.White, null, new Rect(0, 0, 340, 80));
                        dc.DrawText(new FormattedText("文件已保存，点击打开文件夹。\nOpen the file and click OK.",
                            CultureInfo.GetCultureInfo("zh-CN"), FlowDirection.LeftToRight,
                            new Typeface("Microsoft YaHei"), 12, ink, 1), new Point(10, 5));
                    }
                    var small = new RenderTargetBitmap(340, 80, 96, 96, PixelFormats.Pbgra32);
                    small.Render(sample);
                    var words = await TextWindow.Recognize(small);
                    Console.WriteLine(words);
                    if (ink == Brushes.DarkGray)
                        Check(words.Contains("已保存") && words.Contains("Open"), "low contrast text remains visible");
                    else
                        Check(words.Contains("文件已保存，点击打开文件夹。") && words.Contains("Open the file and click OK."),
                            "small text, punctuation and English spaces, ink=" + ink);
                }
                Check(firstWorker != null && ReferenceEquals(firstWorker, workerField.GetValue(null)),
                    "consecutive extractions reuse the same local OCR worker");
                if (args.Contains("--ocr-idle"))
                {
                    using var observed = System.Diagnostics.Process.GetProcessById(firstWorker!.Id);
                    await observed.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(16));
                    Check(workerField.GetValue(null) == null, "idle OCR worker exits");
                    Check(await System.Threading.Tasks.Task.Run(() => PaddleText.Read(pathImage)) == pathSample,
                        "OCR reloads after idle without losing accuracy");
                }
                Check(TextWindow.TranslationUrl("Please open 文件 and try again").Contains("%7Czh-CN&") &&
                    TextWindow.TranslationUrl("点击 Windows 设置").Contains("%7Cen&"), "mixed translation direction");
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
                var result = selection.Render();
                Check(Pixel(result, 15, 20) == 0xff0000 && Pixel(result, 240, 15) == 0xff0000, "shapes");
                Check(Pixel(result, 357, 36) == 0xff0000 && Pixel(result, 501, 39) == 0xff0000 &&
                    Pixel(result, 390, 120) == 0xff0000, "left and up arrowheads and clipped diagonal");
                var brushed = new SelectionImage(source, new Size(400, 240), new Rect(20, 20, 360, 200));
                brushed.BeginMosaicBrush(new Point(20, 120), 30);
                brushed.ContinueMosaicBrush(new Point(120, 120), 30);
                brushed.Commit();
                var mosaicBrush = brushed.Render();
                Check(Pixel(mosaicBrush, 90, 150) == Pixel(mosaicBrush, 91, 150) &&
                    Pixel(mosaicBrush, 250, 150) != Pixel(mosaicBrush, 251, 150) &&
                    Pixel(mosaicBrush, 90, 205) != Pixel(mosaicBrush, 91, 205),
                    "pixel mosaic brush follows stroke and leaves outside untouched");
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
                        && (Pixel(image, 15, 20) & 0xff) < 100, name);
                }
                var input = "Hello + &#?\r\n100%";
                var url = TextWindow.TranslationUrl(input);
                Check(url.Contains("autodetect%7Czh-CN&q=" + Uri.EscapeDataString(input)) &&
                    TextWindow.TranslationUrl("中文").Contains("%7Cen&") &&
                    TextWindow.TranslationUrl("日本語です").Contains("%7Czh-CN&"), "translation targets and escaping");
                Check(TextWindow.CleanLine("中 文　字 TEST CODE\n下 一 行") == "中文字 TEST CODE\n下一行", "OCR spacing");
                Check(TextWindow.CleanLine(@"位置： d ： \My Files\Demo.exe ，按 AIt+F4") ==
                    @"位置：D:\My Files\Demo.exe，按 Alt+F4", "drive letter, spaces in path and shortcut");
                Check(TextWindow.CleanLine("AIt text, a : b") == "AIt text, a : b", "ordinary Latin text is unchanged");
                Check(TextWindow.CrossCheck(@"位置：D:\My Files\ 〕 ava.txt", @"位置：D:\My Files\Java.txt") ==
                    @"位置：D:\My Files\Java.txt", "repair path only with a second reading");
                Check(TextWindow.CrossCheck(@"D:\ 〕 ava.txt", @"D:\Lava.txt") == @"D:\ 〕 ava.txt" &&
                    TextWindow.CrossCheck("没有运行", "没有运行。") == "没有运行。" &&
                    TextWindow.CrossCheck("没有运行", "正在运行。") == "没有运行", "no unsupported OCR corrections");
                Check(TextWindow.CrossCheck(@"E:\Tools\Samp1e\App.exe", @"E:\Tools\Sample\App .exe") ==
                    @"E:\Tools\Sample\App.exe", "standalone path with corroborating letters");
                Check(TextWindow.CrossCheck(@"D:\Logs\v1\A.exe", @"D:\Logs\vl\A.exe") == @"D:\Logs\v1\A.exe" &&
                    TextWindow.CrossCheck(@"D:\My Files\Test1ng.exe", @"D:\MyFiles\Testlng.exe") == @"D:\My Files\Test1ng.exe",
                    "do not rewrite versions or different paths");
                var paths = new[] { @"D:\ab1e", @"D:\able" };
                TextWindow.CheckPaths(paths, new[] { "0", @"D:\ab1e", @"D:\able" });
                Check(paths[0] == @"D:\ab1e", "similar paths cannot correct each other");
                var broken = new[] { @"E:\Apps\Samp1e-Build\ 〕 · exe" };
                TextWindow.RecoverPaths(broken, new[] { @"E:\Apps\Sample-Build\Agent ． exe" },
                    new[] { @"E:\Apps\Samp1e-Build\Agent · exe" });
                Check(broken[0] == @"E:\Apps\Sample-Build\Agent.exe", "recover missing filename from two full readings");
                var uncertain = new[] { @"E:\Apps\ 〕 · exe" };
                TextWindow.RecoverPaths(uncertain, new[] { @"E:\Apps\One.exe" }, new[] { @"E:\Apps\Two.exe" });
                Check(uncertain[0] == @"E:\Apps\ 〕 · exe", "conflicting filenames are not guessed");
                Check(TextWindow.ParseTranslation("""{"responseStatus":200,"responseData":{"translatedText":"a\n\u4e2d"}}""") == "a\n中", "JSON translation");
                Check(CaptureWindow.IsClick(new Point(), new Point(2, 1), 100) &&
                    !CaptureWindow.IsClick(new Point(), new Point(4, 0), 20) &&
                    !CaptureWindow.IsClick(new Point(), new Point(), 600), "click vs drag and hold");
                var windows = new[] { new Rect(500, 0, 100, 200), new Rect(-15, 30, 165, 150), new Rect(0, 0, 600, 360) };
                Check(WindowPicker.Hit(windows, new Point(50, 45), new Size(400, 240), new Size(600, 360)) ==
                    new Rect(0, 20, 100, 100), "z order, containment, clipping and DPI");
                Check(TextWindow.TranslationUrl(@"请打开 D:\Apps\Photo\bin\Demo.exe").Contains("zh-CN%7Cen&") &&
                    TextWindow.TranslationUrl("Please click “保存文件” to continue.").Contains("en%7Czh-CN&"),
                    "ignore paths and quoted button labels for direction");
                foreach (var sample in new[] { new string('x', 500), new string('字', 167),
                    new string('x', 499) + "🚀e\u0301", new string('字', 166) + "\r\n\r\nHello world." })
                {
                    var chunks = TextWindow.TranslationParts(sample).ToArray();
                    Check(string.Concat(chunks) == sample && chunks.All(part => System.Text.Encoding.UTF8.GetByteCount(part) <= 500
                        && !char.IsHighSurrogate(part[^1]) && !char.IsLowSurrogate(part[0])) &&
                        (sample.Length != 500 || chunks.Length == 1), "lossless UTF-8 boundaries");
                }
                var requests = new System.Collections.Generic.List<string>();
                System.Threading.Tasks.Task<string> Echo(string url, System.Threading.CancellationToken token)
                {
                    requests.Add(url);
                    var value = Uri.UnescapeDataString(url.Split("&q=")[1]);
                    return System.Threading.Tasks.Task.FromResult(System.Text.Json.JsonSerializer.Serialize(
                        new { responseStatus = 200, responseData = new { translatedText = value } }));
                }
                var message = new string('字', 160) + "。\r\n\r\n" + new string('x', 498) + "🚀";
                Check(await TextWindow.Translate(message, default, fetch: Echo) == message && requests.Count == 3 &&
                    requests.All(url => url.Contains("zh-CN%7Cen&")), "keep order, paragraph breaks and one direction");
                Check(TextWindow.TranslationParts(new string('a', 490) + ". A short sentence.").First().EndsWith("."),
                    "prefer sentence breaks over splitting words");
                requests.Clear();
                try
                {
                    await TextWindow.Translate(message, default, fetch: (url, token) =>
                        requests.Count == 1 ? throw new IOException("offline") : Echo(url, token));
                    throw new Exception("failed chunk returned a partial translation");
                }
                catch (IOException) { Check(requests.Count == 1, "failure stops further chunks"); }
                using var stop = new System.Threading.CancellationTokenSource();
                requests.Clear();
                try
                {
                    await TextWindow.Translate(message, stop.Token, fetch: (url, token) => { stop.Cancel(); return Echo(url, token); });
                    throw new Exception("canceled translation kept running");
                }
                catch (OperationCanceledException) { Check(requests.Count == 1, "cancel stops further requests"); }
                foreach (var direct in new[] { false, true })
                {
                    var pending = new System.Threading.Tasks.TaskCompletionSource<string>();
                    requests.Clear();
                    bool live = false;
                    var review = new TextWindow(source, pending.Task, direct, (url, token) =>
                        live ? TextWindow.FetchTranslation(url, token) : Echo(url, token));
                    var editor = review.editor;
                    var translation = review.result;
                    var send = review.translate;
                    var windowContent = (FrameworkElement)review.Content;
                    void ArrangeReview(double width, double height)
                    {
                        windowContent.Measure(new Size(width, height));
                        windowContent.Arrange(new Rect(0, 0, width, height));
                        windowContent.UpdateLayout();
                    }
                    ArrangeReview(review.Width, review.Height);
                    review.direction.ApplyTemplate();
                    Check(review.Icon != null && review.closeWindow.ActualWidth > 0 &&
                        review.direction.Template.FindName("PART_Popup", review.direction) is System.Windows.Controls.Primitives.Popup,
                        "custom title, application icon and direction popup");
                    Check(review.panes.Columns == 2 && review.snapshot.Source == source && !review.copyResult.IsEnabled,
                        "wide review compares text below the original");
                    ArrangeReview(review.MinWidth, review.MinHeight);
                    Check(review.panes.Columns == 2 && review.editor.ActualHeight >= 75 && review.result.ActualHeight >= 75,
                        "compact review keeps multiple lines visible");
                    review.togglePreview.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                    ArrangeReview(review.MinWidth, 640);
                    Check(review.preview.Visibility == Visibility.Collapsed && review.panes.Columns == 1,
                        "narrow review stacks text and can hide preview");
                    review.RaiseEvent(new RoutedEventArgs(FrameworkElement.LoadedEvent));
                    Check(editor.IsReadOnly && !send.IsEnabled && editor.Text == "" &&
                        review.back.IsEnabled,
                        "preview ready while OCR pending");
                    pending.SetResult(new string('文', 167));
                    await Dispatcher.Yield(DispatcherPriority.Background);
                    Check(!editor.IsReadOnly && editor.Text.Length == 167, "OCR fills editable text");
                    Check(direct ? translation.Text == editor.Text && requests.Count == 2 : translation.Text == "" && requests.Count == 0,
                        "only direct translation runs on open: " + send.Content);
                    requests.Clear();
                    editor.Text = new string('a', 501);
                    var direction = review.direction;
                    direction.SelectedIndex = 2;
                    Check(!review.copyResult.IsEnabled && requests.Count == 0 && translation.Text == "", "editing and switching direction stay offline");
                    send.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                    Check(review.copy.IsEnabled && review.copyResult.IsEnabled && translation.Text == editor.Text && requests.Count == 2 && !editor.IsReadOnly && send.IsEnabled &&
                        requests.All(url => url.Contains("zh-CN%7Cen&")), "manual English target across chunks");
                    direction.SelectedIndex = 1;
                    requests.Clear();
                    send.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                    Check(requests.Count == 2 && requests.All(url => url.Contains("en%7Czh-CN&")), "manual Chinese target");
                    direction.SelectedIndex = 0;
                    if (args.Contains("--online"))
                    {
                        live = true;
                        editor.Text = direct ? "早上好" : "Good morning";
                        send.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                        var deadline = Environment.TickCount64 + 15_000;
                        while (editor.IsReadOnly && Environment.TickCount64 < deadline)
                            await System.Threading.Tasks.Task.Delay(50);
                        Check(!editor.IsReadOnly, "translation finished: " + send.Content);
                        Console.WriteLine(editor.Text + " => " + translation.Text);
                        Check(direct ? translation.Text.Contains("morning", StringComparison.OrdinalIgnoreCase) :
                            translation.Text.Contains("早上好") || translation.Text.Trim() == "早安", "live " + send.Content);
                    }
                    editor.Clear();
                    Check(!send.IsEnabled && translation.Text == "", "empty text clears result and disables translation");
                    review.Close();
                }
                var late = new System.Threading.Tasks.TaskCompletionSource<string>();
                var closed = new TextWindow(source, late.Task, true);
                closed.RaiseEvent(new RoutedEventArgs(FrameworkElement.LoadedEvent));
                closed.Close();
                late.SetResult(new string('文', 167));
                await Dispatcher.Yield(DispatcherPriority.Background);
                Check(closed.editor.Text == "" && closed.result.Text == "", "closed preview ignores late OCR");
                var overlay = new CaptureWindow(source)
                {
                    WindowState = WindowState.Normal, Width = 600, Height = 360, Left = -30000,
                    Topmost = false, ShowActivated = false, ShowInTaskbar = false
                };
                overlay.Show();
                overlay.UpdateLayout();
                var grid = (Grid)overlay.Content;
                var toolbarCanvas = grid.Children.OfType<Canvas>()
                    .Single(c => c.Children.OfType<Border>().Any());
                var toolbar = toolbarCanvas.Children.OfType<Border>().Single(b => b.Child is WrapPanel);
                var brushPanel = toolbarCanvas.Children.OfType<Border>().Single(b => b.Child is StackPanel);
                Check(toolbar.Visibility == Visibility.Collapsed, "toolbar initially hidden");
                var flags = System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance;
                var type = typeof(CaptureWindow);
                type.GetField("_start", flags)!.SetValue(overlay, new Point(grid.ActualWidth - 110, grid.ActualHeight - 80));
                type.GetMethod("Drag", flags)!.Invoke(overlay, new object[] { new Point(grid.ActualWidth, grid.ActualHeight), true });
                overlay.UpdateLayout();
                var shades = (Rectangle[])type.GetField("_shadeParts", flags)!.GetValue(overlay)!;
                Check(shades.Any(s => s.Visibility == Visibility.Visible), "outside selection dimmed");
                var previewImage = (Image)type.GetField("_image", flags)!.GetValue(overlay)!;
                type.GetMethod("UpdateSelectionVisuals", flags)!.Invoke(overlay,
                    new object[] { new Rect(100, 40, 220, 140) });
                Check(previewImage.Visibility == Visibility.Collapsed &&
                    Canvas.GetLeft((Rectangle)type.GetField("_frame", flags)!.GetValue(overlay)!) == 100,
                    "resize preview reveals current screen instead of stretching old crop");
                type.GetMethod("UpdateSelectionVisuals", flags)!.Invoke(overlay, new object?[] { null });
                Check(previewImage.Visibility == Visibility.Visible, "final crop returns after preview");
                var slider = (Slider)type.GetField("_brushSizeSlider", flags)!.GetValue(overlay)!;
                Check(slider.Minimum == 4 && slider.Maximum == 100 && !slider.IsSnapToTickEnabled &&
                    brushPanel.Visibility == Visibility.Collapsed, "continuous mosaic brush size range");
                var brushArea = ((SelectionImage)type.GetField("_selection", flags)!.GetValue(overlay)!).Area;
                var brushPoint = new Point(brushArea.Left + brushArea.Width / 2, brushArea.Top + brushArea.Height / 2);
                var brushCursor = (Ellipse)type.GetField("_brushCursor", flags)!.GetValue(overlay)!;
                type.GetField("_tool", flags)!.SetValue(overlay, Tool.Mosaic);
                var updateBrushCursor = type.GetMethod("UpdateBrushCursor", flags)!;
                var pixelsPerDip = source.PixelWidth / grid.ActualWidth;
                slider.Value = 4;
                updateBrushCursor.Invoke(overlay, new object[] { brushPoint });
                Check(brushCursor.Visibility == Visibility.Visible &&
                    Math.Abs((brushCursor.Width + brushCursor.StrokeThickness) * pixelsPerDip - 4) < .1,
                    "four-pixel brush cursor matches brush size");
                slider.Value = 40;
                updateBrushCursor.Invoke(overlay, new object[] { brushPoint });
                Check(Math.Abs((brushCursor.Width + brushCursor.StrokeThickness) * pixelsPerDip - 40) < .1,
                    "forty-pixel brush cursor matches brush size");
                var canvas = (Canvas)brushCursor.Parent;
                Check(canvas.Cursor == System.Windows.Input.Cursors.None, "brush replaces pointer over selection");
                updateBrushCursor.Invoke(overlay, new object[] { new Point(1, 1) });
                Check(brushCursor.Visibility == Visibility.Collapsed && canvas.Cursor == System.Windows.Input.Cursors.Arrow,
                    "pointer remains visible outside brush area");
                Check(Canvas.GetLeft(toolbar) + toolbar.ActualWidth <= grid.ActualWidth + 1 &&
                    Canvas.GetTop(toolbar) + toolbar.ActualHeight <= grid.ActualHeight - 80, "edge toolbar");
                Button FindButton(string name) => ((WrapPanel)toolbar.Child).Children.OfType<Button>()
                    .Single(b => AutomationProperties.GetName(b) == name);
                void Click(string name) => FindButton(name).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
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
                Click("放弃截图 (右键或 Esc)");
                Check(!overlay.IsVisible, "discard via toolbar");
                var test = new CaptureWindow(source, windows)
                {
                    WindowState = WindowState.Normal, Width = 600, Height = 360, Left = -30000,
                    Topmost = false, ShowActivated = false, ShowInTaskbar = false
                };
                test.Show();
                test.UpdateLayout();
                var hover = new CaptureWindow(source, new[] { new Rect(20, 20, 100, 100) })
                {
                    WindowState = WindowState.Normal, Width = 600, Height = 360, Left = -30000,
                    Topmost = false, ShowActivated = false, ShowInTaskbar = false
                };
                hover.Show();
                hover.UpdateLayout();
                var highlight = type.GetMethod("Highlight", flags)!;
                highlight.Invoke(hover, new object[] { new Point(50, 50) });
                var hoverFrame = (Rectangle)type.GetField("_frame", flags)!.GetValue(hover)!;
                var hoverShade = (Rectangle[])type.GetField("_shadeParts", flags)!.GetValue(hover)!;
                Check(((SolidColorBrush)hoverFrame.Stroke).Color == Color.FromRgb(0, 191, 255) &&
                    hoverShade.All(s => s.Visibility == Visibility.Visible) &&
                    hoverShade.All(s => !(Canvas.GetLeft(s) < 120 && Canvas.GetLeft(s) + s.Width > 20 &&
                        Canvas.GetTop(s) < 120 && Canvas.GetTop(s) + s.Height > 20)),
                    "hover window stays bright with sky-blue outline and dimmed exterior");
                highlight.Invoke(hover, new object[] { new Point(300, 300) });
                Check(hoverShade.All(s => s.Visibility == Visibility.Collapsed), "no window hover leaves screen bright");
                hover.Close();
                var clickWindow = new CaptureWindow(source, new[] { new Rect(20, 20, 100, 100) })
                {
                    WindowState = WindowState.Normal, Width = 600, Height = 360, Left = -30000,
                    Topmost = false, ShowActivated = false, ShowInTaskbar = false
                };
                clickWindow.Show();
                clickWindow.UpdateLayout();
                type.GetMethod("BeginDrag", flags)!.Invoke(clickWindow, new object[] { new Point(50, 50) });
                var clickShades = (Rectangle[])type.GetField("_shadeParts", flags)!.GetValue(clickWindow)!;
                Check(clickShades.All(s => s.Visibility == Visibility.Collapsed) &&
                    (Rect)type.GetField("_highlight", flags)!.GetValue(clickWindow)! == new Rect(20, 20, 100, 100),
                    "left press clears hover shade but keeps click target");
                type.GetField("_start", flags)!.SetValue(clickWindow, new Point(50, 50));
                type.GetField("_pressed", flags)!.SetValue(clickWindow, Environment.TickCount64);
                type.GetField("_manual", flags)!.SetValue(clickWindow, false);
                type.GetMethod("Drag", flags)!.Invoke(clickWindow, new object[] { new Point(50, 50), true });
                var clickedWindow = (SelectionImage)type.GetField("_selection", flags)!.GetValue(clickWindow)!;
                Check(clickedWindow.Area == new Rect(20, 20, 100, 100) &&
                    clickShades.Any(s => s.Visibility == Visibility.Visible), "click still selects hovered window");
                clickWindow.Close();
                var freeDrag = new CaptureWindow(source, new[] { new Rect(20, 20, 100, 100) })
                {
                    WindowState = WindowState.Normal, Width = 600, Height = 360, Left = -30000,
                    Topmost = false, ShowActivated = false, ShowInTaskbar = false
                };
                freeDrag.Show();
                freeDrag.UpdateLayout();
                type.GetMethod("BeginDrag", flags)!.Invoke(freeDrag, new object[] { new Point(50, 50) });
                type.GetField("_start", flags)!.SetValue(freeDrag, new Point(50, 50));
                type.GetField("_pressed", flags)!.SetValue(freeDrag, Environment.TickCount64);
                type.GetField("_manual", flags)!.SetValue(freeDrag, false);
                type.GetMethod("Drag", flags)!.Invoke(freeDrag, new object[] { new Point(250, 180), false });
                var dragShades = (Rectangle[])type.GetField("_shadeParts", flags)!.GetValue(freeDrag)!;
                Check(dragShades.All(s => s.Visibility == Visibility.Collapsed),
                    "manual drag stays full brightness across previous window bounds");
                type.GetMethod("Drag", flags)!.Invoke(freeDrag, new object[] { new Point(250, 180), true });
                var manuallySelected = (SelectionImage)type.GetField("_selection", flags)!.GetValue(freeDrag)!;
                Check(manuallySelected.Area.Width > 100 && dragShades.Any(s => s.Visibility == Visibility.Visible),
                    "manual drag replaces hover target and shades outside new selection");
                freeDrag.Close();
                var tiny = new CaptureWindow(source)
                {
                    WindowState = WindowState.Normal, Width = 600, Height = 360, Left = -30000,
                    Topmost = false, ShowActivated = false, ShowInTaskbar = false
                };
                tiny.Show();
                tiny.UpdateLayout();
                var drag = type.GetMethod("Drag", flags)!;
                type.GetField("_start", flags)!.SetValue(tiny, new Point(0, 0));
                drag.Invoke(tiny, new object[] { new Point(6, 6), true });
                var tinySelection = (SelectionImage)type.GetField("_selection", flags)!.GetValue(tiny)!;
                var tinyCanvas = (Canvas)((Rectangle)type.GetField("_frame", flags)!.GetValue(tiny)!).Parent;
                Check(tinyCanvas.Children.OfType<Rectangle>().Count(r => r.Fill == Brushes.White) == 8,
                    "only edge and corner handles are visible");
                void Adjust(Point from, Point to)
                {
                    type.GetMethod("BeginDrag", flags)!.Invoke(tiny, new object[] { from });
                    drag.Invoke(tiny, new object[] { to, true });
                }
                Adjust(new Point(0, 0), new Point(-3, -3));
                Check(tinySelection.Area == new Rect(0, 0, 6, 6), "tiny corner resize stays on screen");
                Adjust(new Point(6, 6), new Point(10, 10));
                Check(tinySelection.Area == new Rect(0, 0, 10, 10), "nearest corner expands tiny crop");
                Adjust(new Point(5, 5), new Point(595, 355));
                Check(tinySelection.Area == new Rect(590, 350, 10, 10), "move a tiny selection by its center");
                Adjust(new Point(600, 360), new Point(605, 365));
                Check(tinySelection.Area == new Rect(590, 350, 10, 10), "tiny resize at bottom right");
                tiny.Close();
                var shadeAreas = CaptureWindow.ShadeAreas(new Rect(100, 50, 200, 100), new Size(600, 360));
                Check(shadeAreas.SequenceEqual(new[] { new Rect(0, 0, 600, 50), new Rect(0, 150, 600, 210),
                    new Rect(0, 50, 100, 100), new Rect(300, 50, 300, 100) }), "shade follows preview bounds");
                var point = new Point(55, 50);
                type.GetField("_highlight", flags)!.SetValue(test, new Rect(0, 30, 150, 150));
                type.GetField("_start", flags)!.SetValue(test, point);
                type.GetField("_pressed", flags)!.SetValue(test, Environment.TickCount64);
                type.GetMethod("Drag", flags)!.Invoke(test, new object[] { point, true });
                var clicked = (SelectionImage)type.GetField("_selection", flags)!.GetValue(test)!;
                Check(clicked.Area.Width == 150 && Pixel(clicked.Render(), 0, 0) == 0xffffff, "click window, no frame");
                var bar = (Border)type.GetField("_toolbar", flags)!.GetValue(test)!;
                clicked.Preview(Tool.Arrow, new Point(10, 45), new Point(110, 45));
                clicked.Commit();
                var export = clicked.Render();
                Check(bar.IsVisible && export.PixelWidth == 150 && export.PixelHeight == 150 &&
                    Pixel(export, 40, 15) == 0xff0000 && Pixel(export, 0, 0) == 0xffffff,
                    "annotated export excludes visible toolbar and frame");
                var right = new System.Windows.Input.MouseButtonEventArgs(System.Windows.Input.Mouse.PrimaryDevice,
                    0, System.Windows.Input.MouseButton.Right) { RoutedEvent = System.Windows.Input.Mouse.PreviewMouseDownEvent };
                bar.RaiseEvent(right);
                var rightUp = new System.Windows.Input.MouseButtonEventArgs(System.Windows.Input.Mouse.PrimaryDevice,
                    0, System.Windows.Input.MouseButton.Right) { RoutedEvent = System.Windows.Input.Mouse.PreviewMouseUpEvent };
                bar.RaiseEvent(rightUp);
                app.Dispatcher.Invoke(() => { }, DispatcherPriority.Background);
                Check(right.Handled && rightUp.Handled && !test.IsVisible && !test.Completed, "right click cancels on toolbar");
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
