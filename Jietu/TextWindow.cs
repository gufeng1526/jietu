using System.Net.Http;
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

internal sealed class TextWindow : Window
{
    public TextWindow(string text, bool translate)
    {
        Title = translate ? "在线翻译" : "提取文字";
        Width = 490;
        Height = translate ? 460 : 340;
        MaxWidth = SystemParameters.WorkArea.Width;
        MaxHeight = SystemParameters.WorkArea.Height;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        var editor = new TextBox
        {
            Text = text, AcceptsReturn = true, TextWrapping = TextWrapping.Wrap,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Padding = new Thickness(8), FontSize = 16
        };
        var panel = new DockPanel { Margin = new Thickness(12) };
        var row = new WrapPanel { HorizontalAlignment = HorizontalAlignment.Right };
        DockPanel.SetDock(row, Dock.Bottom);
        panel.Children.Add(row);
        Button Add(string label, Action action)
        {
            var button = new Button { Content = label, Padding = new Thickness(10, 5, 10, 5), Margin = new Thickness(4, 8, 0, 0) };
            button.Click += (_, _) =>
            {
                try { action(); }
                catch (Exception ex) { MessageBox.Show(this, ex.Message, "操作失败"); }
            };
            row.Children.Add(button);
            return button;
        }

        Add("返回截图", Close).IsCancel = true;
        var copy = Add("复制文字", () => Clipboard.SetText(editor.Text));
        Button? send = null;
        var result = new TextBox
        {
            IsReadOnly = true, TextWrapping = TextWrapping.Wrap, VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            Padding = new Thickness(8), FontSize = 16, Height = 145, Margin = new Thickness(0, 8, 0, 0)
        };
        var languages = string.Join("、", OcrEngine.AvailableRecognizerLanguages.Select(l => l.DisplayName));
        var info = new TextBlock
        {
            Text = (string.IsNullOrWhiteSpace(text) ? "未识别到文字。可手动输入。\n" : "") +
                $"本机 OCR 已安装 {languages}。缺少所需语言时，请在 Windows 设置 → 时间和语言中安装对应 OCR 组件。",
            TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 8)
        };
        DockPanel.SetDock(info, Dock.Top);
        panel.Children.Add(info);
        if (translate)
        {
            var notice = new TextBlock
            {
                Text = "点击“在线翻译”后只发送下方 OCR 文字到 MyMemory，不上传截图。原文可修改，修改后点击“重新翻译”。",
                TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 8)
            };
            DockPanel.SetDock(notice, Dock.Top);
            panel.Children.Add(notice);
            DockPanel.SetDock(result, Dock.Bottom);
            panel.Children.Add(result);
            var caption = new TextBlock { Text = "译文", Margin = new Thickness(0, 8, 0, 0) };
            DockPanel.SetDock(caption, Dock.Bottom);
            panel.Children.Add(caption);
            var cancel = new CancellationTokenSource();
            Closed += (_, _) => { cancel.Cancel(); cancel.Dispose(); };
            async void TranslateNow()
            {
                var requestText = editor.Text.Trim();
                if (string.IsNullOrWhiteSpace(requestText))
                {
                    result.Text = "没有可翻译的文字。";
                    Update();
                    return;
                }
                editor.IsReadOnly = true;
                send!.IsEnabled = false;
                result.Text = "正在翻译…";
                try
                {
                    var translated = await Translate(requestText, cancel.Token);
                    if (editor.Text.Trim() == requestText) result.Text = translated;
                }
                catch (OperationCanceledException) { result.Text = "翻译超时，请检查网络后重试。"; }
                catch (Exception ex) { result.Text = "翻译失败，请检查网络或稍后重试。\n" + ex.Message; }
                finally { editor.IsReadOnly = false; Update(); }
            }
            send = Add("重新翻译", TranslateNow);
            Loaded += (_, _) => TranslateNow();
        }

        void Update()
        {
            copy.IsEnabled = !string.IsNullOrWhiteSpace(editor.Text);
            if (send == null) return;
            send.IsEnabled = copy.IsEnabled;
            send.Content = "重新翻译";
        }
        editor.TextChanged += (_, _) => { result.Clear(); Update(); };
        Update();
        panel.Children.Add(editor);
        Content = panel;
        Loaded += (_, _) => editor.Focus();
    }

    private static bool EnglishTarget(string text) =>
        text.Any(c => c is >= '\u3400' and <= '\u9fff') &&
        !text.Any(c => c is >= '\u3040' and <= '\u30ff' or >= '\uac00' and <= '\ud7af');

    internal static bool ShouldAutoTranslate(bool translate, string text) =>
        translate && !string.IsNullOrWhiteSpace(text);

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

    internal static string CleanLine(string line) =>
        System.Text.RegularExpressions.Regex.Replace(line, @"(?<=[\u3400-\u9fff])[ \t\u3000]+(?=[\u3400-\u9fff])", "");

    internal static async Task<string> Recognize(BitmapSource image)
    {
        var engine = OcrEngine.TryCreateFromUserProfileLanguages()
            ?? OcrEngine.AvailableRecognizerLanguages.Select(lang => OcrEngine.TryCreateFromLanguage(lang)).FirstOrDefault()
            ?? throw new InvalidOperationException("请在 Windows 设置的“时间和语言”中安装所需语言的光学字符识别 (OCR) 组件。");
        double scale = (double)OcrEngine.MaxImageDimension / Math.Max(image.PixelWidth, image.PixelHeight);
        scale = Math.Min(scale, Math.Max(image.PixelWidth, image.PixelHeight) <= 1400 ? 2 : 1);
        if (scale != 1) image = new TransformedBitmap(image, new ScaleTransform(scale, scale));
        if (image.Format != PixelFormats.Bgra32) image = new FormatConvertedBitmap(image, PixelFormats.Bgra32, null, 0);
        var pixels = new byte[image.PixelWidth * image.PixelHeight * 4];
        image.CopyPixels(pixels, image.PixelWidth * 4, 0);
        using var bitmap = SoftwareBitmap.CreateCopyFromBuffer(pixels.AsBuffer(), BitmapPixelFormat.Bgra8,
            image.PixelWidth, image.PixelHeight, BitmapAlphaMode.Ignore);
        var result = await engine.RecognizeAsync(bitmap);
        return string.Join(Environment.NewLine, result.Lines.Select(line => CleanLine(line.Text)));
    }
}
