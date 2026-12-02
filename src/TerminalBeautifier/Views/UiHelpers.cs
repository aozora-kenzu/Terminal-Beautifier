using System.Diagnostics;
using System.IO;
using System.Windows.Media;

namespace TerminalBeautifier.Views;

/// <summary>
/// Helper UI kecil yang dipakai lebih dari satu view.
/// Dipindah dari MainWindow (dulu metode privat di sana).
/// </summary>
internal static class UiHelpers
{
    public static SolidColorBrush BrushFromHex(string hex) =>
        (SolidColorBrush)new BrushConverter().ConvertFromString(hex)!;

    public static void OpenShellTarget(string target, Action<string> showErrorToast)
    {
        try
        {
            Process.Start(new ProcessStartInfo(target) { UseShellExecute = true });
        }
        catch (Exception ex)
        {
            showErrorToast($"Unable to open link: {ex.Message}");
        }
    }

    public static void OpenFolderInExplorer(string folderPath, Action<string> showErrorToast)
    {
        try
        {
            if (Directory.Exists(folderPath))
            {
                Process.Start(new ProcessStartInfo("explorer.exe", $"\"{folderPath}\"") { UseShellExecute = true });
            }
            else
            {
                showErrorToast($"Folder does not exist yet: {folderPath}");
            }
        }
        catch (Exception ex)
        {
            showErrorToast($"Unable to open folder: {ex.Message}");
        }
    }
}
