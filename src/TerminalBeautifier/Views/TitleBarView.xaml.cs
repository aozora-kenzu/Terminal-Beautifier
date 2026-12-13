using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace TerminalBeautifier.Views;

/// <summary>
/// Title bar frameless: badge versi, pill update, tombol About/Rescan,
/// toggle tema, minimize/maximize/close.
/// </summary>
public partial class TitleBarView : UserControl
{
    private const string SunIconGeometry =
        "M8,3.2 V1.5 M8,14.5 V12.8 M3.2,8 H1.5 M14.5,8 H12.8 M4.6,4.6 L3.4,3.4 M12.6,12.6 L11.4,11.4 M11.4,4.6 L12.6,3.4 M3.4,12.6 L4.6,11.4 M10.6,8 A2.6,2.6 0 1 1 5.4,8 A2.6,2.6 0 1 1 10.6,8 Z";

    private const string MoonIconGeometry =
        "M12.8,9.8 A5.2,5.2 0 0 1 6.2,3.2 A5.2,5.2 0 1 0 12.8,9.8 Z";

    public TitleBarView()
    {
        InitializeComponent();
    }

    /// <summary>Diminta saat tombol toggle tema diklik.</summary>
    public event EventHandler? ThemeToggleRequested;

    /// <summary>Diminta saat tombol About diklik.</summary>
    public event EventHandler? AboutRequested;

    /// <summary>Diminta saat tombol Rescan diklik.</summary>
    public event EventHandler? RefreshRequested;

    /// <summary>Diminta saat pill "Update Available" diklik.</summary>
    public event EventHandler? UpdatePillClicked;

    public void SetVersionText(string text) => TitleVersionBadgeText.Text = text;

    public void SetThemeIcon(bool isDark)
    {
        ThemeIconPath.Data = Geometry.Parse(isDark ? SunIconGeometry : MoonIconGeometry);
        ThemeToggleBtn.ToolTip = isDark ? "Switch to One Light" : "Switch to One Dark";
    }

    /// <summary>Dipanggil MainWindow saat WindowState berubah.</summary>
    public void SetMaximized(bool maximized) => MaxBtn.Content = maximized ? "\u2750" : "\u25A1";

    public void ShowUpdateAvailable(string version)
    {
        TitleUpdateBtn.Content = $"Update v{version}";
        TitleUpdateBtn.Visibility = Visibility.Visible;
    }

    public void HideUpdateAvailable() => TitleUpdateBtn.Visibility = Visibility.Collapsed;

    public void SetBusy(bool busy)
    {
        AboutBtn.IsEnabled = !busy;
        RefreshBtn.IsEnabled = !busy;
        TitleUpdateBtn.IsEnabled = !busy;
        ThemeToggleBtn.IsEnabled = !busy;
    }

    private void ThemeToggleBtn_Click(object sender, RoutedEventArgs e) =>
        ThemeToggleRequested?.Invoke(this, EventArgs.Empty);

    private void AboutBtn_Click(object sender, RoutedEventArgs e) =>
        AboutRequested?.Invoke(this, EventArgs.Empty);

    private void RefreshBtn_Click(object sender, RoutedEventArgs e) =>
        RefreshRequested?.Invoke(this, EventArgs.Empty);

    private void TitleUpdateBtn_Click(object sender, RoutedEventArgs e) =>
        UpdatePillClicked?.Invoke(this, EventArgs.Empty);

    private void MinBtn_Click(object sender, RoutedEventArgs e)
    {
        if (Window.GetWindow(this) is Window window)
        {
            window.WindowState = WindowState.Minimized;
        }
    }

    private void MaxBtn_Click(object sender, RoutedEventArgs e)
    {
        if (Window.GetWindow(this) is Window window)
        {
            window.WindowState = window.WindowState == WindowState.Maximized
                ? WindowState.Normal
                : WindowState.Maximized;
        }
    }

    private void CloseBtn_Click(object sender, RoutedEventArgs e) =>
        Window.GetWindow(this)?.Close();
}
