using System.IO;
using System.Windows;

namespace TerminalBeautifier;

public partial class App : Application
{
    public void ApplyTheme(bool isDark)
    {
        var source = isDark
            ? new Uri("Themes/OneDark.xaml", UriKind.Relative)
            : new Uri("Themes/OneLight.xaml", UriKind.Relative);

        var dict = new ResourceDictionary { Source = source };
        Resources.MergedDictionaries.Clear();
        Resources.MergedDictionaries.Add(dict);
    }

    protected override async void OnStartup(StartupEventArgs e)
    {
        if (e.Args.Any(a => string.Equals(a, "--self-test", StringComparison.OrdinalIgnoreCase)))
        {
            var code = SelfTestRunner.Run();
            Shutdown(code);
            return;
        }

        var captureIdx = Array.FindIndex(e.Args, a => string.Equals(a, "--capture-screenshots", StringComparison.OrdinalIgnoreCase));
        if (captureIdx >= 0)
        {
            base.OnStartup(e);
            ShutdownMode = ShutdownMode.OnExplicitShutdown;
            var outDir = captureIdx + 1 < e.Args.Length
                ? e.Args[captureIdx + 1]
                : Path.Combine(AppContext.BaseDirectory, "screenshots");

            var window = new MainWindow(screenshotMode: true);
            MainWindow = window;
            window.Show();
            await window.CaptureScreenshotsAsync(outDir);
            window.Close();
            Shutdown(0);
            return;
        }

        base.OnStartup(e);
        ShutdownMode = ShutdownMode.OnMainWindowClose;
        var main = new MainWindow();
        MainWindow = main;
        main.Show();
    }
}
