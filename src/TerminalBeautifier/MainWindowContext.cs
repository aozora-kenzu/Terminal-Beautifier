using System.Windows.Media;
using TerminalBeautifier.Services;

namespace TerminalBeautifier;

/// <summary>
/// Service dan state bersama yang dipakai MainWindow beserta semua view-nya.
/// Dibuat sekali oleh MainWindow, lalu disuntikkan ke tiap view.
/// </summary>
public sealed class MainWindowContext
{
    public MainWindowContext(
        PathResolver paths,
        BeautifierOrchestrator orchestrator,
        AppSettingsService settingsService,
        UpdateService updateService,
        FontFamily appFont,
        bool screenshotMode,
        FontFamily? previewFont = null)
    {
        Paths = paths;
        Orchestrator = orchestrator;
        SettingsService = settingsService;
        UpdateService = updateService;
        AppFont = appFont;
        PreviewFont = previewFont ?? appFont;
        ScreenshotMode = screenshotMode;
    }

    public PathResolver Paths { get; }
    public BeautifierOrchestrator Orchestrator { get; }
    public AppSettingsService SettingsService { get; }
    public UpdateService UpdateService { get; }
    public FontFamily AppFont { get; }
    public FontFamily PreviewFont { get; }
    public bool ScreenshotMode { get; }

    /// <summary>Tema yang sedang aktif. Diubah MainWindow saat ganti tema.</summary>
    public bool IsDarkTheme { get; set; } = true;

    /// <summary>True saat ada operasi panjang yang berjalan.</summary>
    public bool IsBusy { get; set; }
}
