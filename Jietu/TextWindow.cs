using System.Diagnostics;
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
        Title = translate ? "翻译 · 请核对原文" : "提取文字";
        Width = 490;
        Height = 310;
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
        if (translate)
        {
            var notice = new TextBlock
            {
                Text = "确认后将框内文字交给 Google 翻译，网址可能保留在浏览器历史中。不会上传图片。",
                TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 8)
            };
            DockPanel.SetDock(notice, Dock.Top);
            panel.Children.Add(notice);
            send = Add("", () =>
            {
                var url = TranslationUrl(editor.Text);
                if (url.Length > 30000) throw new ArgumentException("文字过长，请分段翻译。");
                var capture = Owner;
                Close();
                capture.WindowState = WindowState.Minimized;
                try { Process.Start(new ProcessStartInfo(url) { UseShellExecute = true }); }
                catch (Exception ex)
                {
                    capture.WindowState = WindowState.Maximized;
                    MessageBox.Show(capture, ex.Message, "打开翻译网页失败");
                }
            });
        }

        void Update()
        {
            copy.IsEnabled = !string.IsNullOrWhiteSpace(editor.Text);
            if (send == null) return;
            send.IsEnabled = copy.IsEnabled;
            send.Content = EnglishTarget(editor.Text) ? "确认并打开网页译成英语" : "确认并打开网页译成简中";
        }
        editor.TextChanged += (_, _) => Update();
        Update();
        panel.Children.Add(editor);
        Content = panel;
        Loaded += (_, _) => editor.Focus();
    }

    private static bool EnglishTarget(string text) =>
        text.Any(c => c is >= '\u3400' and <= '\u9fff') &&
        !text.Any(c => c is >= '\u3040' and <= '\u30ff' or >= '\uac00' and <= '\ud7af');

    internal static string TranslationUrl(string text) =>
        $"https://translate.google.com/?sl=auto&tl={(EnglishTarget(text) ? "en" : "zh-CN")}&text={Uri.EscapeDataString(text)}&op=translate";

    internal static async Task<string> Recognize(BitmapSource image)
    {
        var engine = OcrEngine.TryCreateFromUserProfileLanguages()
            ?? OcrEngine.AvailableRecognizerLanguages.Select(lang => OcrEngine.TryCreateFromLanguage(lang)).FirstOrDefault()
            ?? throw new InvalidOperationException("请在 Windows 设置的“时间和语言”中安装所需语言的光学字符识别 (OCR) 组件。");
        double scale = (double)OcrEngine.MaxImageDimension / Math.Max(image.PixelWidth, image.PixelHeight);
        if (scale < 1) image = new TransformedBitmap(image, new ScaleTransform(scale, scale));
        var pixels = new byte[image.PixelWidth * image.PixelHeight * 4];
        image.CopyPixels(pixels, image.PixelWidth * 4, 0);
        using var bitmap = SoftwareBitmap.CreateCopyFromBuffer(pixels.AsBuffer(), BitmapPixelFormat.Bgra8,
            image.PixelWidth, image.PixelHeight, BitmapAlphaMode.Premultiplied);
        var result = await engine.RecognizeAsync(bitmap);
        return string.Join(Environment.NewLine, result.Lines.Select(line =>
            System.Text.RegularExpressions.Regex.Replace(line.Text, @"(?<=[\u3400-\u9fff]) +(?=[\u3400-\u9fff])", "")));
    }
}
