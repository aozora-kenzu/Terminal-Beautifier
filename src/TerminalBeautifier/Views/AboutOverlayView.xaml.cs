using System.IO;
using System.Windows;
using System.Windows.Controls;
using TerminalBeautifier.Services;

namespace TerminalBeautifier.Views;

/// <summary>
/// Overlay About + application update.
/// Orkestrasi update (cek/download/restart) tetap di MainWindow karena
/// menyentuh pill update di title bar + confirm shell + toast.
/// </summary>
public partial class AboutOverlayView : UserControl
{
    private string _appFolder = string.Empty;
    private string _dataFolder = string.Empty;

    public AboutOverlayView()
    {
        InitializeComponent();
    }

    /// <summary>
    /// Disuntik MainWindow: toast adalah layanan shell.
    /// Default no-op supaya kontrol aman dipakai sebelum disuntik.
    /// </summary>
    public Action<string, bool> ShowToast { get; set; } = (_, _) => { };

    public event EventHandler? CloseRequested;
    public event EventHandler? CheckUpdateRequested;
    public event EventHandler? UpdateRestartRequested;

    public void Show() => Visibility = Visibility.Visible;

    public void Hide() => Visibility = Visibility.Collapsed;

    public void SetVersion(string version)
    {
        AboutVersionPillText.Text = $"v{version}";
        AboutMetaVersionText.Text = $"v{version}";
        AboutUpdateStatusText.Text = $"Current version v{version} · Check GitHub Releases for updates";
    }

    public void SetAppFolder(string path)
    {
        _appFolder = path;
        AboutAppFolderRun.Text = path;
    }

    public void SetDataFolder(string path)
    {
        _dataFolder = path;
        AboutDataFolderRun.Text = path;
    }

    public void SetChecking(bool checking) => CheckUpdateBtn.IsEnabled = !checking;

    public void SetUpdateStatus(string text) => AboutUpdateStatusText.Text = text;

    public void SetUpdateAvailable(UpdateCheckResult result)
    {
        AboutUpdateStatusText.Text = result.StatusMessage;
        UpdateRestartBtn.Visibility = Visibility.Visible;
    }

    public void SetUpdateNotAvailable() => UpdateRestartBtn.Visibility = Visibility.Collapsed;

    public void SetDownloadButtonsEnabled(bool enabled)
    {
        CheckUpdateBtn.IsEnabled = enabled;
        UpdateRestartBtn.IsEnabled = enabled;
    }

    public void SetDownloadProgress(int percent, bool visible)
    {
        UpdateDownloadProgressBar.Visibility = visible ? Visibility.Visible : Visibility.Collapsed;
        UpdateDownloadProgressBar.Value = percent;
    }

    private void CloseOverlayBtn_Click(object sender, RoutedEventArgs e) =>
        CloseRequested?.Invoke(this, EventArgs.Empty);

    private void CheckUpdateBtn_Click(object sender, RoutedEventArgs e) =>
        CheckUpdateRequested?.Invoke(this, EventArgs.Empty);

    private void UpdateRestartBtn_Click(object sender, RoutedEventArgs e) =>
        UpdateRestartRequested?.Invoke(this, EventArgs.Empty);

    private void OpenEmailLink_Click(object sender, System.Windows.Input.MouseButtonEventArgs e) =>
        UiHelpers.OpenShellTarget($"mailto:{UpdateService.EmailAddress}", msg => ShowToast(msg, true));

    private void OpenWebsiteLink_Click(object sender, System.Windows.Input.MouseButtonEventArgs e) =>
        UiHelpers.OpenShellTarget(UpdateService.WebsiteUrl, msg => ShowToast(msg, true));

    private void OpenTelegramLink_Click(object sender, System.Windows.Input.MouseButtonEventArgs e) =>
        UiHelpers.OpenShellTarget(UpdateService.TelegramUrl, msg => ShowToast(msg, true));

    private void OpenGitHubLink_Click(object sender, System.Windows.Input.MouseButtonEventArgs e) =>
        UiHelpers.OpenShellTarget(UpdateService.GitHubRepoUrl, msg => ShowToast(msg, true));

    private void OpenGitHubBtn_Click(object sender, RoutedEventArgs e) =>
        UiHelpers.OpenShellTarget(UpdateService.GitHubRepoUrl, msg => ShowToast(msg, true));

    private void OpenTelegramBtn_Click(object sender, RoutedEventArgs e) =>
        UiHelpers.OpenShellTarget(UpdateService.TelegramUrl, msg => ShowToast(msg, true));

    private void OpenAppFolder_Click(object sender, System.Windows.Input.MouseButtonEventArgs e) =>
        UiHelpers.OpenFolderInExplorer(_appFolder, msg => ShowToast(msg, true));

    private void OpenDataFolder_Click(object sender, System.Windows.Input.MouseButtonEventArgs e)
    {
        try
        {
            if (!Directory.Exists(_dataFolder))
            {
                Directory.CreateDirectory(_dataFolder);
            }
            UiHelpers.OpenFolderInExplorer(_dataFolder, msg => ShowToast(msg, true));
        }
        catch (Exception ex)
        {
            ShowToast($"Unable to open data folder: {ex.Message}", true);
        }
    }
}
