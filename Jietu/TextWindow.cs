using System.Net.Http;
using System.Text.RegularExpressions;
using System.Text.Json;
using System.Threading;
using System.Runtime.InteropServices.WindowsRuntime;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Windows.Graphics.Imaging;
using Windows.Media.Ocr;

namespace Jietu;

internal sealed class TextWindow : Window
{
    public TextWindow(BitmapSource image, Task<string> recognition, bool autoTranslate)
    {
        Title = autoTranslate ? "截图翻译" : "截图文字识别";
        Width = 920;
        Height = 600;
        MinWidth = 720;
        MinHeight = 440;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        Background = new SolidColorBrush(Color.FromRgb(248, 250, 252));

        var root = new Grid { Margin = new Thickness(18) };
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

        var heading = new StackPanel { Margin = new Thickness(0, 0, 0, 14) };
        heading.Children.Add(new TextBlock
        {
            Text = autoTranslate ? "截图翻译" : "提取截图中的文字",
            FontSize = 22, FontWeight = FontWeights.SemiBold,
            Foreground = new SolidColorBrush(Color.FromRgb(17, 24, 39))
        });
        heading.Children.Add(new TextBlock
        {
            Text = "左侧是截图预览，右侧文字可以直接修改、复制或翻译。",
            Margin = new Thickness(0, 4, 0, 0), Foreground = new SolidColorBrush(Color.FromRgb(107, 114, 128))
        });
        Grid.SetRow(heading, 0);
        root.Children.Add(heading);

        var content = new Grid();
        content.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        content.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1.1, GridUnitType.Star) });
        content.ColumnDefinitions[0].Width = new GridLength(1, GridUnitType.Star);
        content.ColumnDefinitions[1].Width = new GridLength(1.1, GridUnitType.Star);

        var preview = new Border
        {
            Background = Brushes.White, BorderBrush = new SolidColorBrush(Color.FromRgb(226, 232, 240)),
            BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(12), Padding = new Thickness(10),
            Child = new Image { Source = image, Stretch = Stretch.Uniform }
        };
        Grid.SetColumn(preview, 0);
        content.Children.Add(preview);

        var right = new Grid { Margin = new Thickness(16, 0, 0, 0) };
        right.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        right.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        right.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        right.RowDefinitions.Add(new RowDefinition { Height = new GridLength(.7, GridUnitType.Star) });
        right.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

        TextBlock Label(string value) => new()
        {
            Text = value, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 0, 0, 6),
            Foreground = new SolidColorBrush(Color.FromRgb(55, 65, 81))
        };
        var originalLabel = Label("正在本机识别…");
        Grid.SetRow(originalLabel, 0);
        right.Children.Add(originalLabel);

        var editor = new TextBox
        {
            IsReadOnly = true, AcceptsReturn = true, TextWrapping = TextWrapping.Wrap,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Padding = new Thickness(12), FontSize = 16,
            BorderBrush = new SolidColorBrush(Color.FromRgb(203, 213, 225)), BorderThickness = new Thickness(1),
            Background = Brushes.White
        };
        var result = new TextBox
        {
            IsReadOnly = true, TextWrapping = TextWrapping.Wrap, VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            Padding = new Thickness(12), FontSize = 16, BorderBrush = new SolidColorBrush(Color.FromRgb(203, 213, 225)),
            BorderThickness = new Thickness(1), Background = new SolidColorBrush(Color.FromRgb(248, 250, 252))
        };
        Grid.SetRow(editor, 1);
        right.Children.Add(editor);
        var resultLabel = Label("翻译结果");
        resultLabel.Margin = new Thickness(0, 14, 0, 6);
        Grid.SetRow(resultLabel, 2);
        right.Children.Add(resultLabel);
        Grid.SetRow(result, 3);
        right.Children.Add(result);

        var actions = new WrapPanel { HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 12, 0, 0) };
        var copy = MakeButton("复制全文", Brushes.White, new SolidColorBrush(Color.FromRgb(37, 99, 235)));
        var translate = MakeButton(autoTranslate ? "重新翻译" : "翻译原文", new SolidColorBrush(Color.FromRgb(37, 99, 235)), Brushes.White);
        var back = MakeButton("返回截图", Brushes.White, new SolidColorBrush(Color.FromRgb(75, 85, 99)));
        actions.Children.Add(copy);
        actions.Children.Add(translate);
        actions.Children.Add(back);
        Grid.SetRow(actions, 4);
        right.Children.Add(actions);
        Grid.SetColumn(right, 1);
        content.Children.Add(right);
        Grid.SetRow(content, 1);
        root.Children.Add(content);

        var footer = new TextBlock
        {
            Text = "OCR 在本机完成。只有点击翻译时才会发送文字，不会上传截图。",
            Foreground = new SolidColorBrush(Color.FromRgb(107, 114, 128)), FontSize = 12, Margin = new Thickness(0, 12, 0, 0)
        };
        Grid.SetRow(footer, 2);
        root.Children.Add(footer);
        Content = root;

        ToolTipService.SetToolTip(originalLabel, "本地 PP-OCRv6 Medium；模型不可用时使用 Windows OCR。");
        copy.Click += (_, _) => Clipboard.SetText(editor.Text);
        back.Click += (_, _) => Close();
        var cancel = new CancellationTokenSource();
        Closed += (_, _) => cancel.Cancel();
        async void TranslateNow()
        {
            var requestText = editor.Text.Trim();
            if (string.IsNullOrWhiteSpace(requestText))
            {
                result.Text = "没有可翻译的文字。";
                translate.IsEnabled = false;
                return;
            }
            editor.IsReadOnly = true;
            translate.IsEnabled = false;
            result.Text = "正在翻译…";
            try
            {
                var translated = await Translate(requestText, cancel.Token);
                if (editor.Text.Trim() == requestText) result.Text = translated;
            }
            catch (ArgumentException ex) { result.Text = ex.Message; }
            catch (OperationCanceledException) { result.Text = "翻译超时，请检查网络后重试。"; }
            catch (Exception ex) { result.Text = "翻译失败，请检查网络或稍后重试。\n" + ex.Message; }
            finally { editor.IsReadOnly = false; translate.IsEnabled = !string.IsNullOrWhiteSpace(editor.Text); }
        }
        translate.Click += (_, _) => TranslateNow();
        editor.TextChanged += (_, _) =>
        {
            result.Clear();
            copy.IsEnabled = !string.IsNullOrWhiteSpace(editor.Text);
            translate.IsEnabled = !string.IsNullOrWhiteSpace(editor.Text);
        };
        copy.IsEnabled = translate.IsEnabled = false;
        Loaded += async (_, _) =>
        {
            string text;
            try { text = await recognition; }
            catch (Exception ex)
            {
                if (!cancel.IsCancellationRequested)
                {
                    originalLabel.Text = "识别失败";
                    result.Text = ex.Message;
                    editor.IsReadOnly = false;
                }
                return;
            }
            if (cancel.IsCancellationRequested) return;
            originalLabel.Text = string.IsNullOrWhiteSpace(text) ? "未识别到文字（可手动输入）" : "识别文字（可编辑）";
            editor.Text = text;
            editor.IsReadOnly = false;
            editor.Focus();
            if (autoTranslate && translate.IsEnabled) TranslateNow();
        };
    }

    private static Button MakeButton(string label, Brush background, Brush foreground)
    {
        var button = new Button
        {
            Content = label, Background = background, Foreground = foreground, BorderBrush = foreground,
            BorderThickness = new Thickness(1), Padding = new Thickness(14, 8, 14, 8),
            Margin = new Thickness(6, 0, 0, 0), Cursor = Cursors.Hand, FontSize = 13
        };
        return button;
    }

    private static bool EnglishTarget(string text)
    {
        if (text.Any(c => c is >= '\u3040' and <= '\u30ff' or >= '\uac00' and <= '\ud7af')) return false;
        var han = text.Count(c => c is >= '\u3400' and <= '\u9fff');
        // 中英混排时用英文单词数和汉字数比较，避免单个误识别的汉字改变整段方向。
        return han > 0 && han >= Regex.Count(text, @"[a-zA-Z]+");
    }

    private static readonly HttpClient Client = new(new HttpClientHandler { AllowAutoRedirect = false, UseCookies = false })
        { Timeout = TimeSpan.FromSeconds(10), MaxResponseContentBufferSize = 1024 * 1024 };

    internal static string TranslationUrl(string text)
    {
        if (System.Text.Encoding.UTF8.GetByteCount(text) > 500) throw new ArgumentException("单次最多 500 字节，请分段翻译。");
        var source = EnglishTarget(text) ? "zh-CN%7Cen" : "autodetect%7Czh-CN";
        return $"https://api.mymemory.translated.net/get?langpair={source}&q={Uri.EscapeDataString(text)}";
    }

    internal static string ParseTranslation(string body)
    {
        using var json = JsonDocument.Parse(body);
        var root = json.RootElement;
        if (root.GetProperty("responseStatus").ToString() != "200")
            throw new InvalidOperationException("服务拒绝了请求，请检查语言或免费额度。");
        var result = System.Net.WebUtility.HtmlDecode(root.GetProperty("responseData").GetProperty("translatedText").GetString());
        return !string.IsNullOrWhiteSpace(result) ? result : throw new InvalidOperationException("翻译服务没有返回译文。");
    }

    internal static async Task<string> Translate(string text, CancellationToken token) =>
        ParseTranslation(await Client.GetStringAsync(TranslationUrl(text), token));

    internal static string CleanLine(string line)
    {
        line = Regex.Replace(line, @"(?<=[\u3400-\u9fff，。！？；：、])[ \t\u3000]+(?=[\u3400-\u9fff，。！？；：、])", "");
        line = Regex.Replace(line, @"(?<=[，：；、])[ \t]+(?=[a-zA-Z0-9])", "");
        line = Regex.Replace(line, @"(?<=[a-zA-Z0-9])[ \t]+(?=[，。！？；：、])", "");
        line = Regex.Replace(line, @"(?<![a-zA-Z0-9])([a-zA-Z]) *[：:] *(?=\\)", m => m.Groups[1].Value.ToUpperInvariant() + ":");
        return Regex.Replace(line, @"(?<![a-zA-Z0-9])A[Il]t *\+ *(?=[a-zA-Z0-9])", "Alt+");
    }

    internal static string CrossCheck(string line, string alternate)
    {
        if (NeedsPathCheck(line))
        {
            // 只有整条路径吻合，才采纳另一遍读出的字母；保留文件名中的空格和版本号。
            string candidate = Regex.Replace(line, @"(?<=[a-zA-Z])1(?=[a-zA-Z])", "l");
            if (candidate == Regex.Replace(alternate, @" +(?=\.[a-zA-Z0-9]+$)", "")) return candidate;
        }
        // 仅采纳另一遍 OCR 也能定位的字符，不能凭文件夹名猜文件名。
        if (line.Contains(@":\"))
            line = Regex.Replace(line, @"\\ *[〕］] *([a-zA-Z0-9_.-]+)", m =>
            {
                string candidate = @"\J" + m.Groups[1].Value;
                return alternate.Contains(candidate, StringComparison.Ordinal) ? candidate : m.Value;
            });
        if (line.Length >= 3 && Regex.IsMatch(line, @"[\u3400-\u9fff]{3}$")
            && alternate.EndsWith(line[^3..] + "。", StringComparison.Ordinal))
            line += "。";
        return line;
    }

    internal static void CheckPaths(string[] lines, string[] alternate)
    {
        static bool IsPath(string text) => Regex.IsMatch(text, @"^[A-Z]:\\");
        var paths = alternate.Where(IsPath).ToArray();
        if (lines.Count(IsPath) != paths.Length) return;
        int next = 0;
        for (int i = 0; i < lines.Length; i++)
            if (IsPath(lines[i])) lines[i] = CrossCheck(lines[i], paths[next++]);
    }

    private static bool BrokenPath(string text) =>
        Regex.IsMatch(text, @"^[A-Z]:\\.*(?:[〕］×]| [．·] | \. [a-zA-Z]{2,}$)");

    internal static void RecoverPaths(string[] lines, string[] first, string[] second)
    {
        static bool IsPath(string s) => Regex.IsMatch(s, @"^[A-Z]:\\");
        static string Normalize(string s) => Regex.Replace(s, @" +[.．·] *(?=[a-zA-Z0-9]{1,8}$)", ".");
        var a = first.Where(IsPath).ToArray();
        var b = second.Where(IsPath).ToArray();
        if (a.Length != b.Length || lines.Count(IsPath) != a.Length) return;

        int next = 0;
        for (int i = 0; i < lines.Length; i++)
        {
            if (!IsPath(lines[i])) continue;
            int index = next++;
            if (!BrokenPath(lines[i])) continue;
            // 缺字时只采用两次独立识别都读到的整条路径，不拼接目录和文件名。
            var left = Normalize(a[index]);
            var right = Normalize(b[index]);
            if (left[0] != lines[i][0] || BrokenPath(left) || BrokenPath(right)) continue;
            if (left == right || CrossCheck(right, left) == left) lines[i] = left;
            else if (CrossCheck(left, right) == right) lines[i] = right;
        }
    }

    private static bool NeedsPathCheck(string line) =>
        Regex.IsMatch(line, @"^[A-Z]:\\.*[a-zA-Z]1[a-zA-Z]");

    private static string ReadLine(OcrLine line)
    {
        var words = line.Words;
        if (words.Count < 2 || !line.Text.Any(char.IsAsciiLetterOrDigit)
            || line.Text != string.Join(" ", words.Select(word => word.Text)))
            return CleanLine(line.Text);

        var text = new System.Text.StringBuilder(words[0].Text);
        for (int i = 1; i < words.Count; i++)
        {
            var left = words[i - 1].BoundingRect;
            var right = words[i].BoundingRect;
            // Windows OCR 有时把一个英文单词切成好几块，只合并间距明显小于空格的片段。
            bool joined = char.IsAsciiLetterOrDigit(words[i - 1].Text[^1]) && char.IsAsciiLetterOrDigit(words[i].Text[0])
                && right.X >= left.X && right.X - left.Right < Math.Max(left.Height, right.Height) * .2;
            if (!joined) text.Append(' ');
            text.Append(words[i].Text);
        }
        return CleanLine(text.ToString());
    }

    // 只增强黑白反差大的局部区域，避免把浅灰色文字和背景一起压成白色。
    private static void EnhanceText(byte[] pixels, int width, int height)
    {
        const int block = 32;
        for (int top = 0; top < height; top += block)
        for (int left = 0; left < width; left += block)
        {
            int bottom = Math.Min(top + block, height), right = Math.Min(left + block, width);
            int min = 255, max = 0;
            for (int y = top; y < bottom; y++)
            for (int i = (y * width + left) * 4; i < (y * width + right) * 4; i += 4)
            {
                int gray = (pixels[i] + 2 * pixels[i + 1] + pixels[i + 2]) / 4;
                min = Math.Min(min, gray);
                max = Math.Max(max, gray);
            }
            if (min > 48 || max < 207) continue;
            for (int y = top; y < bottom; y++)
            for (int i = (y * width + left) * 4; i < (y * width + right) * 4; i += 4)
            {
                for (int channel = i; channel < i + 3; channel++)
                    pixels[channel] = (byte)Math.Clamp(2 * pixels[channel] - 127, 0, 255);
            }
        }
    }

    internal static async Task<string> Recognize(BitmapSource image)
    {
        var source = image.IsFrozen ? image : (BitmapSource)image.GetAsFrozen();
        try
        {
            return await Task.Run(() => PaddleText.Read(source));
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            System.Diagnostics.Debug.WriteLine($"PP-OCRv6 failed: {ex.GetType().Name}");
            return await RecognizeWindows(image);
        }
    }

    private static async Task<string> RecognizeWindows(BitmapSource image)
    {
        var engine = OcrEngine.TryCreateFromUserProfileLanguages()
            ?? OcrEngine.AvailableRecognizerLanguages.Select(lang => OcrEngine.TryCreateFromLanguage(lang)).FirstOrDefault()
            ?? throw new InvalidOperationException("请在 Windows 设置的“时间和语言”中安装所需语言的光学字符识别 (OCR) 组件。");
        double scale = (double)OcrEngine.MaxImageDimension / Math.Max(image.PixelWidth, image.PixelHeight);
        scale = Math.Min(scale, Math.Max(image.PixelWidth, image.PixelHeight) <= 1400 ? 2 : 1);
        var (lines, outOfOrder) = await ReadAt(scale, scale > 1);
        // 增强后同一行可能被拆到段落末尾。仅在原对比度下顺序恢复、字数接近时切换。
        if (outOfOrder && scale > 1)
        {
            var (plain, stillUnordered) = await ReadAt(scale, false);
            if (!stillUnordered && plain.Sum(s => s.Length) >= lines.Sum(s => s.Length) * .9)
                lines = plain;
        }
        if (scale == 2 && lines.Any(BrokenPath))
        {
            var (first, _) = await ReadAt(1.30, false, smooth: true);
            var (second, _) = await ReadAt(1.43, false);
            RecoverPaths(lines, first, second);
        }
        if (scale == 2 && lines.Any(NeedsPathCheck))
        {
            var (paths, _) = await ReadAt(1.44, false, smooth: true);
            CheckPaths(lines, paths);
        }
        if (scale == 2 && lines.Any(line => Regex.IsMatch(line, @"\\ *[〕］]|[\u3400-\u9fff]{3}$")))
        {
            // 第二次不增强对比度，换一个采样比例复核小标点和路径。
            var (alternate, _) = await ReadAt(1.43, false);
            if (alternate.Length == lines.Length)
                for (int i = 0; i < lines.Length; i++)
                    lines[i] = CrossCheck(lines[i], alternate[i]);
        }
        return string.Join(Environment.NewLine, lines);

        async Task<(string[], bool)> ReadAt(double zoom, bool enhance, bool smooth = false)
        {
            BitmapSource input = zoom == 1 ? image : new TransformedBitmap(image, new ScaleTransform(zoom, zoom));
            if (smooth)
            {
                var visual = new DrawingVisual();
                RenderOptions.SetBitmapScalingMode(visual, BitmapScalingMode.HighQuality);
                using (var dc = visual.RenderOpen())
                    dc.DrawImage(image, new Rect(0, 0, image.PixelWidth * zoom, image.PixelHeight * zoom));
                var resized = new RenderTargetBitmap(input.PixelWidth, input.PixelHeight, 96, 96, PixelFormats.Pbgra32);
                resized.Render(visual);
                input = resized;
            }
            if (input.Format != PixelFormats.Bgra32) input = new FormatConvertedBitmap(input, PixelFormats.Bgra32, null, 0);
            var pixels = new byte[input.PixelWidth * input.PixelHeight * 4];
            input.CopyPixels(pixels, input.PixelWidth * 4, 0);
            if (enhance) EnhanceText(pixels, input.PixelWidth, input.PixelHeight);
            using var bitmap = SoftwareBitmap.CreateCopyFromBuffer(pixels.AsBuffer(), BitmapPixelFormat.Bgra8,
                input.PixelWidth, input.PixelHeight, BitmapAlphaMode.Ignore);
            int width = input.PixelWidth;
            var result = await engine.RecognizeAsync(bitmap);
            var starts = result.Lines.Where(l => l.Words.Count > 0).Select(l => l.Words[0].BoundingRect).ToArray();
            bool reversed = starts.Zip(starts.Skip(1), (a, b) => b.Bottom < a.Top).Any(back => back);
            var text = result.Lines.Select(ReadLine).ToArray();
            // 代码块右上角的复制图标有时被排到路径后，误读成单独一行的 0。
            if (reversed && text.Length >= 3 && text.Length == starts.Length && text[^1] == "0" && text[^2].Contains(@":\")
                && starts[^1].Left > width * .85 && starts[^1].Width >= starts[^1].Height * .9
                && starts.Take(starts.Length - 2).Any(w => w.Top < starts[^1].Bottom && w.Bottom > starts[^1].Top))
                text = text[..^1];
            return (text, reversed);
        }
    }
}
