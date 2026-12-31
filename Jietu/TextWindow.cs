using System.Net.Http;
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
    public TextWindow(BitmapSource image, string text, bool autoTranslate)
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
        var originalLabel = Label("识别文字（可编辑）");
        Grid.SetRow(originalLabel, 0);
        right.Children.Add(originalLabel);

        var editor = new TextBox
        {
            Text = text, AcceptsReturn = true, TextWrapping = TextWrapping.Wrap,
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

        var languages = string.Join("、", OcrEngine.AvailableRecognizerLanguages.Select(l => l.DisplayName));
        ToolTipService.SetToolTip(originalLabel, $"本机 OCR 语言：{languages}");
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
        copy.IsEnabled = !string.IsNullOrWhiteSpace(editor.Text);
        translate.IsEnabled = copy.IsEnabled;
        Loaded += (_, _) =>
        {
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

    private static bool EnglishTarget(string text) =>
        text.Any(c => c is >= '\u3400' and <= '\u9fff') &&
        !text.Any(c => c is >= '\u3040' and <= '\u30ff' or >= '\uac00' and <= '\ud7af');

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
