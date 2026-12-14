using System.IO;
using System.Windows;
using System.Windows.Controls;
using Microsoft.Win32;
using TerminalBeautifier.Models;

namespace TerminalBeautifier.Views;

/// <summary>
/// Overlay Import Custom Starship Preset.
/// Dipindah verbatim dari MainWindow.xaml (baris 821-951).
/// Hampir seluruh alur import tinggal di sini; MainWindow hanya
/// menanggapi ImportSucceeded (reload list + log + toast).
/// </summary>
public partial class ImportPresetOverlayView : UserControl
{
    private string? _selectedLocalTomlPath;

    public ImportPresetOverlayView()
    {
        InitializeComponent();
    }

    /// <summary>Disuntik MainWindow sekali di konstruktor.</summary>
    public MainWindowContext Context { get; set; } = null!;

    /// <summary>Dimunculkan saat preset berhasil diimpor + divalidasi.</summary>
    public event EventHandler<StarshipPreset>? ImportSucceeded;

    public event EventHandler? CloseRequested;

    /// <summary>Reset form, fokus ke URL, lalu tampil.</summary>
    public void Show()
    {
        ImportNameTextBox.Text = string.Empty;
        ImportUrlTextBox.Text = string.Empty;
        ImportTomlTextBox.Text = string.Empty;
        _selectedLocalTomlPath = null;
        ImportLocalFileText.Text = "No local file selected";
        ImportErrorText.Visibility = Visibility.Collapsed;
        Visibility = Visibility.Visible;
        ImportUrlTextBox.Focus();
    }

    public void Hide() => Visibility = Visibility.Collapsed;

    /// <summary>Untuk mode screenshot: isi form tanpa reset.</summary>
    public void SetName(string name) => ImportNameTextBox.Text = name;

    /// <summary>Untuk mode screenshot: isi form tanpa reset.</summary>
    public void SetUrl(string url) => ImportUrlTextBox.Text = url;

    private void ImportUrlTextBox_TextChanged(object sender, TextChangedEventArgs e)
    {
        if (!string.IsNullOrWhiteSpace(ImportUrlTextBox.Text))
        {
            _selectedLocalTomlPath = null;
            if (!string.IsNullOrEmpty(ImportTomlTextBox.Text))
            {
                ImportTomlTextBox.Text = string.Empty;
            }
            ImportLocalFileText.Text = "Using URL / path above";
        }
    }

    private void ImportTomlTextBox_TextChanged(object sender, TextChangedEventArgs e)
    {
        if (!string.IsNullOrWhiteSpace(ImportTomlTextBox.Text))
        {
            _selectedLocalTomlPath = null;
            if (!string.IsNullOrEmpty(ImportUrlTextBox.Text))
            {
                ImportUrlTextBox.Text = string.Empty;
            }
            ImportLocalFileText.Text = "Using pasted .toml content";
        }
    }

    private void ImportPasteClipboardBtn_Click(object sender, RoutedEventArgs e)
    {
        if (!Clipboard.ContainsText())
        {
            ImportErrorText.Text = "Clipboard does not contain text.";
            ImportErrorText.Visibility = Visibility.Visible;
            return;
        }

        ImportTomlTextBox.Text = Clipboard.GetText();
        ImportErrorText.Visibility = Visibility.Collapsed;
    }

    private void ImportBrowseBtn_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFileDialog
        {
            Title = "Select Starship Preset File (.toml)",
            Filter = "TOML Config (*.toml)|*.toml|All Files (*.*)|*.*",
            CheckFileExists = true
        };

        if (dialog.ShowDialog(Window.GetWindow(this)) == true)
        {
            _selectedLocalTomlPath = dialog.FileName;
            ImportUrlTextBox.Text = string.Empty;
            ImportTomlTextBox.Text = string.Empty;
            ImportLocalFileText.Text = Path.GetFileName(dialog.FileName);
            ImportErrorText.Visibility = Visibility.Collapsed;
        }
    }

    private async void ImportSubmitBtn_Click(object sender, RoutedEventArgs e)
    {
        var urlOrPath = ImportUrlTextBox.Text.Trim();
        var pastedToml = ImportTomlTextBox.Text;
        var name = ImportNameTextBox.Text.Trim();

        if (string.IsNullOrWhiteSpace(urlOrPath) &&
            string.IsNullOrWhiteSpace(_selectedLocalTomlPath) &&
            string.IsNullOrWhiteSpace(pastedToml))
        {
            ImportErrorText.Text = "Enter a GitHub / Raw URL, browse a .toml file, or paste raw .toml content first.";
            ImportErrorText.Visibility = Visibility.Visible;
            return;
        }

        SetImportBusy(true);
        ImportErrorText.Visibility = Visibility.Collapsed;

        try
        {
            StarshipPreset imported;
            if (!string.IsNullOrWhiteSpace(_selectedLocalTomlPath))
            {
                imported = await Context.Orchestrator.ImportCustomPresetFromFileAsync(name, _selectedLocalTomlPath);
            }
            else if (!string.IsNullOrWhiteSpace(pastedToml))
            {
                var effectiveName = string.IsNullOrWhiteSpace(name) ? "Pasted Custom Preset" : name;
                imported = await Context.Orchestrator.ImportCustomPresetContentAsync(effectiveName, pastedToml, "Pasted TOML");
            }
            else if (File.Exists(urlOrPath))
            {
                imported = await Context.Orchestrator.ImportCustomPresetFromFileAsync(name, urlOrPath);
            }
            else
            {
                imported = await Context.Orchestrator.ImportCustomPresetFromUrlAsync(name, urlOrPath);
            }

            ImportSucceeded?.Invoke(this, imported);
        }
        catch (Exception ex)
        {
            ImportErrorText.Text = ex.Message;
            ImportErrorText.Visibility = Visibility.Visible;
        }
        finally
        {
            SetImportBusy(false);
        }
    }

    private void SetImportBusy(bool busy)
    {
        ImportSubmitBtn.IsEnabled = !busy;
        ImportCancelBtn.IsEnabled = !busy;
        ImportBrowseBtn.IsEnabled = !busy;
        ImportPasteClipboardBtn.IsEnabled = !busy;
        ImportNameTextBox.IsEnabled = !busy;
        ImportUrlTextBox.IsEnabled = !busy;
        ImportTomlTextBox.IsEnabled = !busy;
        ImportSubmitBtn.Content = busy ? "Validating..." : "Import & Validate";
    }

    private void CloseOverlayBtn_Click(object sender, RoutedEventArgs e) =>
        CloseRequested?.Invoke(this, EventArgs.Empty);
}
