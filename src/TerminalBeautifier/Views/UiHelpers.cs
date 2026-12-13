using System.Collections.Concurrent;
using System.Diagnostics;
using System.IO;
using System.Windows.Media;

namespace TerminalBeautifier.Views;

/// <summary>
/// Helper UI kecil yang dipakai lebih dari satu view.
/// Brush di-cache dalam keadaan frozen untuk mengurangi alokasi saat render ulang.
/// </summary>
internal static class UiHelpers
{
    private static readonly ConcurrentDictionary<string, SolidColorBrush> BrushCache =
        new(StringComparer.OrdinalIgnoreCase);

    public static SolidColorBrush BrushFromHex(string hex) =>
        BrushCache.GetOrAdd(hex, static key =>
        {
            var color = (Color)ColorConverter.ConvertFromString(key)!;
            var brush = new SolidColorBrush(color);
            brush.Freeze();
            return brush;
        });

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
