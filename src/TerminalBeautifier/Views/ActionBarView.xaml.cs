using System.Windows;
using System.Windows.Controls;

namespace TerminalBeautifier.Views;

/// <summary>
/// Action bar bawah: Backup / Restore / Switch Preset Only / Apply.
/// Dipindah verbatim dari MainWindow.xaml (baris 484-538).
/// Kontrol ini hanya menaikkan event; logika aksinya tetap di MainWindow.
/// </summary>
public partial class ActionBarView : UserControl
{
    public ActionBarView()
    {
        InitializeComponent();
    }

    public event EventHandler? BackupRequested;
    public event EventHandler? RestoreRequested;
    public event EventHandler? PresetOnlyRequested;
    public event EventHandler? ApplyRequested;

    public void SetBusy(bool busy)
    {
        ApplyBtn.IsEnabled = !busy;
        PresetOnlyBtn.IsEnabled = !busy;
        BackupBtn.IsEnabled = !busy;
        if (busy)
        {
            RestoreBtn.IsEnabled = false;
        }
    }

    /// <summary>
    /// Dipanggil MainWindow saat refresh status. Sengaja tidak disentuh
    /// SetBusy(false) — sama seperti sebelumnya, state Restore hanya
    /// dipulihkan lewat refresh status.
    /// </summary>
    public void SetRestoreEnabled(bool enabled) => RestoreBtn.IsEnabled = enabled;

    private void BackupBtn_Click(object sender, RoutedEventArgs e) =>
        BackupRequested?.Invoke(this, EventArgs.Empty);

    private void RestoreBtn_Click(object sender, RoutedEventArgs e) =>
        RestoreRequested?.Invoke(this, EventArgs.Empty);

    private void PresetOnlyBtn_Click(object sender, RoutedEventArgs e) =>
        PresetOnlyRequested?.Invoke(this, EventArgs.Empty);

    private void ApplyBtn_Click(object sender, RoutedEventArgs e) =>
        ApplyRequested?.Invoke(this, EventArgs.Empty);
}
