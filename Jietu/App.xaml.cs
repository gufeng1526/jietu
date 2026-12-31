using System.Configuration;
using System.Data;
using System.Windows;

namespace Jietu;

/// <summary>
/// Interaction logic for App.xaml
/// </summary>
public partial class App : System.Windows.Application
{
    protected override void OnStartup(StartupEventArgs e)
    {
        if (e.Args is ["--ocr"])
        {
            try
            {
                if (Console.IsInputRedirected && Console.IsOutputRedirected)
                    System.Threading.Tasks.Task.Run(PaddleText.RunWorker).GetAwaiter().GetResult();
                Shutdown();
            }
            catch (EndOfStreamException) { Shutdown(); }
            catch (Exception) { Shutdown(1); }
            return;
        }

        StartupUri = new Uri("MainWindow.xaml", UriKind.Relative);
        base.OnStartup(e);
    }
}

