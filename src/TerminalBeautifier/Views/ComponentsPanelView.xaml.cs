using System.Windows.Controls;
using TerminalBeautifier.Models;

namespace TerminalBeautifier.Views;

/// <summary>
/// Panel kanan atas: checkbox komponen + instalasi opsional via winget.
/// Dipindah verbatim dari MainWindow.xaml (baris 387-429).
/// Kontrol ini tidak punya logika sendiri — checkbox hanya dibaca
/// MainWindow saat Apply, dan diperbarui saat refresh status.
/// </summary>
public partial class ComponentsPanelView : UserControl
{
    public ComponentsPanelView()
    {
        InitializeComponent();
    }

    public bool InstallFont => ChkInstallFont.IsChecked == true;
    public bool ConfigurePs5 => ChkPs5.IsChecked == true;
    public bool ConfigurePs7 => ChkPs7.IsChecked == true;
    public bool ConfigureCmd => ChkCmd.IsChecked == true;
    public bool ConfigureWindowsTerminal => ChkWt.IsChecked == true;

    /// <summary>True hanya kalau checkbox winget aktif DAN tercentang.</summary>
    public bool InstallPs7ViaWinget => ChkInstallPs7Winget.IsEnabled && ChkInstallPs7Winget.IsChecked == true;

    /// <summary>True hanya kalau checkbox winget aktif DAN tercentang.</summary>
    public bool InstallWindowsTerminalViaWinget => ChkInstallWtWinget.IsEnabled && ChkInstallWtWinget.IsChecked == true;

    public void ApplyEnvironmentStatus(EnvironmentStatus status, bool isBusy)
    {
        if (status.HasPowerShell7)
        {
            ChkInstallPs7Winget.Content = "Install PowerShell 7 via winget (Installed)";
            ChkInstallPs7Winget.IsChecked = false;
            ChkInstallPs7Winget.IsEnabled = false;
        }
        else
        {
            ChkInstallPs7Winget.Content = status.HasWinget
                ? "Install PowerShell 7 via winget"
                : "Install PowerShell 7 via winget (winget unavailable)";
            ChkInstallPs7Winget.IsEnabled = status.HasWinget && !isBusy;
        }

        if (status.HasWindowsTerminal)
        {
            ChkInstallWtWinget.Content = "Install Windows Terminal via winget (Installed)";
            ChkInstallWtWinget.IsChecked = false;
            ChkInstallWtWinget.IsEnabled = false;
        }
        else
        {
            ChkInstallWtWinget.Content = status.HasWinget
                ? "Install Windows Terminal via winget"
                : "Install Windows Terminal via winget (winget unavailable)";
            ChkInstallWtWinget.IsEnabled = status.HasWinget && !isBusy;
        }
    }

    public void SetBusy(bool busy)
    {
        ChkInstallFont.IsEnabled = !busy;
        ChkPs5.IsEnabled = !busy;
        ChkPs7.IsEnabled = !busy;
        ChkCmd.IsEnabled = !busy;
        ChkWt.IsEnabled = !busy;
    }

    /// <summary>State statis untuk mode screenshot (--capture-screenshots).</summary>
    public void SetShowcaseWingetState()
    {
        ChkInstallPs7Winget.Content = "Install PowerShell 7 via winget (Installed)";
        ChkInstallPs7Winget.IsChecked = false;
        ChkInstallPs7Winget.IsEnabled = false;
        ChkInstallWtWinget.Content = "Install Windows Terminal via winget (Installed)";
        ChkInstallWtWinget.IsChecked = false;
        ChkInstallWtWinget.IsEnabled = false;
    }
}
