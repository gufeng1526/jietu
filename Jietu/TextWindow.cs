using System.Net.Http;
using System.Text;
using System.Text.RegularExpressions;
using System.Text.Json;
using System.Threading;
using System.Runtime.InteropServices.WindowsRuntime;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Windows.Graphics.Imaging;
using Windows.Media.Ocr;

namespace Jietu;

internal sealed partial class TextWindow : Window
{
    public TextWindow(BitmapSource image, Task<string> recognition, bool autoTranslate,
        Func<string, CancellationToken, Task<string>>? fetch = null)
    {
        InitializeComponent();
        Title = autoTranslate ? "截图翻译" : "截图文字识别";
        // WPF 默认取 ICO 的第一帧，放大 16px 图标会发虚。
        appMark.Source = Icon is System.Windows.Media.Imaging.BitmapFrame { Decoder: { } decoder } ? decoder.Frames[^1] : Icon;
        minimize.Click += (_, _) => SystemCommands.MinimizeWindow(this);
        maximize.Click += (_, _) =>
        {
            if (WindowState == WindowState.Maximized) SystemCommands.RestoreWindow(this);
            else SystemCommands.MaximizeWindow(this);
        };
        StateChanged += (_, _) =>
        {
            bool full = WindowState == WindowState.Maximized;
            maximize.Content = full ? "\uE923" : "\uE922";
            maximize.ToolTip = full ? "还原" : "最大化";
        };
        closeWindow.Click += (_, _) => Close();
        snapshot.Source = image;
        dimensions.Text = $"{image.PixelWidth} × {image.PixelHeight} px";
        var action = autoTranslate ? "重新翻译" : "翻译原文";
        translate.Content = action;
        layout.SizeChanged += (_, _) =>
        {
            bool narrow = layout.ActualWidth < 650;
            panes.Columns = narrow && layout.ActualHeight >= 510 ? 1 : 2;
            preview.MaxHeight = layout.ActualHeight * (narrow ? .2 : .32);
            dimensions.Visibility = privacy.Visibility = narrow ? Visibility.Collapsed : Visibility.Visible;
            compactPrivacy.Visibility = narrow ? Visibility.Visible : Visibility.Collapsed;
        };
        togglePreview.Click += (_, _) =>
        {
            bool hide = preview.Visibility == Visibility.Visible;
            preview.Visibility = hide ? Visibility.Collapsed : Visibility.Visible;
            togglePreview.Content = hide ? "展开原图" : "收起原图";
            togglePreview.Tag = hide ? "\uE70D" : "\uE70E";
        };

        ToolTipService.SetToolTip(originalLabel, "本地 PP-OCRv6 Medium；模型不可用时使用 Windows OCR。");
        copy.Click += (_, _) => Clipboard.SetText(editor.Text);
        copyResult.Click += (_, _) => Clipboard.SetText(result.Text);
        result.TextChanged += (_, _) => hint.Visibility = result.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
        back.Click += (_, _) => Close();
        var cancel = new CancellationTokenSource();
        Closed += (_, _) => cancel.Cancel();
        string SelectedPair() => direction.SelectedIndex switch
        {
            1 => "en|zh-CN",
            2 => "zh-CN|en",
            _ => LanguagePair(editor.Text)
        };
        void UpdateTarget()
        {
            copyResult.IsEnabled = false;
            result.Clear();
            resultLabel.Text = string.IsNullOrWhiteSpace(editor.Text) ? "译文" :
                SelectedPair() == "zh-CN|en" ? "译文 · 英文" : "译文 · 简体中文";
        }
        direction.SelectionChanged += (_, _) => UpdateTarget();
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
            direction.IsEnabled = translate.IsEnabled = false;
            copyResult.IsEnabled = false;
            translate.Content = "翻译中…";
            result.Text = "正在翻译…";
            try
            {
                var translated = await Translate(requestText, cancel.Token, SelectedPair(), fetch,
                    (index, total) => result.Text = $"正在翻译第 {index}/{total} 段…");
                if (!cancel.IsCancellationRequested && editor.Text.Trim() == requestText)
                {
                    result.Text = translated;
                    copyResult.IsEnabled = !string.IsNullOrWhiteSpace(translated);
                }
            }
            catch (ArgumentException ex) { result.Text = ex.Message; }
            catch (OperationCanceledException) { result.Text = "翻译超时，请检查网络后重试。"; }
            catch (Exception ex) { result.Text = "翻译失败，请检查网络或稍后重试。\n" + ex.Message; }
            finally
            {
                translate.Content = action;
                editor.IsReadOnly = false;
                direction.IsEnabled = true;
                translate.IsEnabled = !string.IsNullOrWhiteSpace(editor.Text);
            }
        }
        translate.Click += (_, _) => TranslateNow();
        editor.TextChanged += (_, _) =>
        {
            UpdateTarget();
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
            originalLabel.Text = string.IsNullOrWhiteSpace(text) ? "可输入原文" : "原文 · 可编辑";
            editor.Text = text;
            editor.IsReadOnly = false;
            editor.Focus();
            if (autoTranslate && translate.IsEnabled) TranslateNow();
        };
    }

    private static string LanguagePair(string text)
    {
        // 只在判向时忽略链接、路径和引用的界面文字，不改动发送的原文。
        var prose = Regex.Replace(text, @"(?:https?://|[A-Za-z]:[\\/])[\x21-\x7e]+", " ");
        var outside = Regex.Replace(prose, @"“[^”\r\n]*”|「[^」\r\n]*」|""[^""\r\n]*""", " ");
        if (Regex.IsMatch(outside, @"\p{L}")) prose = outside;
        if (Regex.IsMatch(prose, @"[\u3040-\u30ff\uac00-\ud7af]")) return "autodetect|zh-CN";
        int han = Regex.Count(prose, @"[\u3400-\u9fff]");
        int words = Regex.Count(prose, @"[A-Za-z]+");
        if (han > words || (han == words && han > 0 && Regex.IsMatch(prose, @"^\s*[\u3400-\u9fff]")))
            return "zh-CN|en";
        return words > 0 && Regex.IsMatch(text, @"[\u3400-\u9fff]") ? "en|zh-CN" : "autodetect|zh-CN";
    }

    private static readonly HttpClient Client = new(new HttpClientHandler { AllowAutoRedirect = false, UseCookies = false })
        { Timeout = TimeSpan.FromSeconds(10), MaxResponseContentBufferSize = 1024 * 1024 };

    private const int MaxBytes = 500;

    internal static string TranslationUrl(string text, string? pair = null)
    {
        if (Encoding.UTF8.GetByteCount(text) > MaxBytes) throw new ArgumentOutOfRangeException(nameof(text));
        return $"https://api.mymemory.translated.net/get?langpair={Uri.EscapeDataString(pair ?? LanguagePair(text))}&q={Uri.EscapeDataString(text)}";
    }

    internal static IEnumerable<string> TranslationParts(string text)
    {
        for (int start = 0; start < text.Length;)
        {
            int end = start, bytes = 0, line = 0, sentence = 0, space = 0;
            while (end < text.Length)
            {
                int length = System.Globalization.StringInfo.GetNextTextElementLength(text, end);
                int count = Encoding.UTF8.GetByteCount(text, end, length);
                if (count > MaxBytes)
                {
                    var rune = Rune.GetRuneAt(text, end);
                    length = rune.Utf16SequenceLength;
                    count = rune.Utf8SequenceLength;
                }
                if (bytes + count > MaxBytes) break;
                bytes += count;
                end += length;
                char last = text[end - 1];
                if (last is '\n' or '\r') line = end;
                else if ("。！？!?；".Contains(last) || (last == '.' && end < text.Length && char.IsWhiteSpace(text[end])))
                    sentence = end;
                else if (char.IsWhiteSpace(last)) space = end;
            }
            if (end < text.Length)
                end = line > 0 ? line : sentence > 0 ? sentence : space > 0 ? space : end;
            yield return text[start..end];
            start = end;
        }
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

    internal static Task<string> FetchTranslation(string url, CancellationToken token) =>
        Client.GetStringAsync(url, token);

    internal static async Task<string> Translate(string text, CancellationToken token, string? pair = null,
        Func<string, CancellationToken, Task<string>>? fetch = null, Action<int, int>? progress = null)
    {
        token.ThrowIfCancellationRequested();
        pair ??= LanguagePair(text);
        fetch ??= FetchTranslation;
        var parts = TranslationParts(text).ToArray();
        var output = new StringBuilder();
        for (int i = 0; i < parts.Length; i++)
        {
            token.ThrowIfCancellationRequested();
            string part = parts[i];
            string body = part.Trim();
            if (body.Length == 0) { output.Append(part); continue; }
            if (parts.Length > 1) progress?.Invoke(i + 1, parts.Length);
            string json = await fetch(TranslationUrl(body, pair), token);
            token.ThrowIfCancellationRequested();
            string translated = ParseTranslation(json).Trim();
            int offset = part.Length - part.TrimStart().Length;
            output.Append(part, 0, offset);
            if (pair == "zh-CN|en" && output.Length > 0 && ".!?".Contains(output[^1]) && offset == 0)
                output.Append(' ');
            output.Append(translated);
            output.Append(part, offset + body.Length, part.Length - offset - body.Length);
        }
        return output.ToString();
    }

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
