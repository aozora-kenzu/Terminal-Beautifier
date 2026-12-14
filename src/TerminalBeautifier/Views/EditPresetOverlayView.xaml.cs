using System.IO;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using TerminalBeautifier.Models;

namespace TerminalBeautifier.Views;

/// <summary>
/// Overlay editor untuk mengubah nama dan isi .toml preset custom.
/// Preset bawaan aplikasi bersifat read-only dan tidak dapat dibuka di sini.
/// </summary>
public partial class EditPresetOverlayView : UserControl
{
    private string? _editingPresetId;

    public EditPresetOverlayView()
    {
        InitializeComponent();
    }

    public MainWindowContext Context { get; set; } = null!;

    public event EventHandler<StarshipPreset>? EditSucceeded;

    public event EventHandler? CloseRequested;

    public void Show(StarshipPreset preset)
    {
        if (!preset.IsCustom || string.IsNullOrEmpty(preset.CustomTomlPath) || !File.Exists(preset.CustomTomlPath))
        {
            return;
        }

        _editingPresetId = preset.Id;
        EditNameTextBox.Text = preset.DisplayName;
        EditFilePathText.Text = preset.CustomTomlPath;
        EditTomlTextBox.Text = File.ReadAllText(preset.CustomTomlPath, Encoding.UTF8);
        EditErrorText.Visibility = Visibility.Collapsed;
        Visibility = Visibility.Visible;
        EditTomlTextBox.Focus();
    }

    public void Hide()
    {
        _editingPresetId = null;
        Visibility = Visibility.Collapsed;
    }

    private async void EditSaveBtn_Click(object sender, RoutedEventArgs e)
    {
        if (string.IsNullOrWhiteSpace(_editingPresetId))
        {
            return;
        }

        var name = EditNameTextBox.Text.Trim();
        var toml = EditTomlTextBox.Text;

        if (string.IsNullOrWhiteSpace(toml))
        {
            EditErrorText.Text = "TOML configuration cannot be empty.";
            EditErrorText.Visibility = Visibility.Visible;
            return;
        }

        SetBusy(true);
        EditErrorText.Visibility = Visibility.Collapsed;

        try
        {
            var updated = await Context.Orchestrator.UpdateCustomPresetAsync(_editingPresetId, name, toml);
            EditSucceeded?.Invoke(this, updated);
        }
        catch (Exception ex)
        {
            EditErrorText.Text = ex.Message;
            EditErrorText.Visibility = Visibility.Visible;
        }
        finally
        {
            SetBusy(false);
        }
    }

    private void SetBusy(bool busy)
    {
        EditSaveBtn.IsEnabled = !busy;
        EditCancelBtn.IsEnabled = !busy;
        EditNameTextBox.IsEnabled = !busy;
        EditTomlTextBox.IsEnabled = !busy;
        EditSaveBtn.Content = busy ? "Saving..." : "Save & Validate";
    }

    private void CloseOverlayBtn_Click(object sender, RoutedEventArgs e) =>
        CloseRequested?.Invoke(this, EventArgs.Empty);
}
