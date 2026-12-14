using System.ComponentModel;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using TerminalBeautifier.Models;
using TerminalBeautifier.Native;
using TerminalBeautifier.Services;
using TerminalBeautifier.Views;

namespace TerminalBeautifier;

/// <summary>
/// Shell utama: hanya mengorkestrasi. Tiap area visual tinggal di
/// UserControl sendiri di Views/.
/// Kontrak publik dipertahankan: konstruktor MainWindow() /
/// MainWindow(bool) dan CaptureScreenshotsAsync(string).
/// </summary>
public partial class MainWindow : Window
{
    private readonly MainWindowContext _context;
    private readonly PathResolver _paths;
    private readonly AppSettingsService _settingsService;
    private readonly BeautifierOrchestrator _orchestrator;
    private readonly UpdateService _updateService;
    private readonly DispatcherTimer _toastTimer;
    private int _toastSeq;
    private bool _lastToastIsError;

    private UpdateCheckResult? _latestUpdateResult;

    public MainWindow() : this(screenshotMode: false)
    {
    }

    public MainWindow(bool screenshotMode)
    {
        InitializeComponent();

        _toastTimer = new DispatcherTimer();
        _toastTimer.Tick += (_, _) => HideToast(animate: true);

        var system = new WindowsSystemFacade();
        _paths = screenshotMode
            ? new PathResolver(
                sandboxRoot: Path.Combine(Path.GetTempPath(), "tb_showcase_sandbox"),
                portableRootOverride: @"D:\Apps\TerminalBeautifier",
                machineNameOverride: "DEV-WORKSTATION")
            : new PathResolver();
        _settingsService = new AppSettingsService(_paths);
        _orchestrator = new BeautifierOrchestrator(system, _paths);
        _updateService = new UpdateService();

        var appFont = (FontFamily)FindResource("AppFont");
        var previewFont = ResolvePreviewFont(appFont, screenshotMode);

        _context = new MainWindowContext(
            _paths,
            _orchestrator,
            _settingsService,
            _updateService,
            appFont,
            screenshotMode,
            previewFont);

        // Suntik konteks + layanan shell ke view.
        StatusHeader.Context = _context;
        PresetPanel.Context = _context;
        ImportOverlay.Context = _context;
        EditOverlay.Context = _context;
        AboutOverlay.ShowToast = ShowToast;
        ConfirmOverlay.ShowToast = ShowToast;

        var ver = UpdateService.GetCurrentVersion();
        TitleBar.SetVersionText($"PORTABLE · v{ver}");
        AboutOverlay.SetVersion(ver);
        AboutOverlay.SetAppFolder(_paths.AppFolder);
        AboutOverlay.SetDataFolder(_paths.PortableDataRoot);

        string? initialFontId = null;
        if (!screenshotMode)
        {
            var savedSettings = _settingsService.Load();
            initialFontId = savedSettings.SelectedFontId;
            _context.IsDarkTheme = savedSettings.IsDarkTheme;
            if (!_context.IsDarkTheme)
            {
                ((App)Application.Current).ApplyTheme(false);
                TitleBar.SetThemeIcon(false);
            }
        }

        if (screenshotMode)
        {
            ComponentsPanel.LoadFonts(f => f.IsBundled, TerminalFontOption.DefaultId);
        }
        else
        {
            ComponentsPanel.LoadFonts(f => _orchestrator.IsFontInstalled(f), initialFontId);
        }

        // Wiring event view -> shell.
        TitleBar.ThemeToggleRequested += (_, _) => SetThemeVisualState(!_context.IsDarkTheme, persist: true);
        TitleBar.AboutRequested += (_, _) => { CloseAllOverlays(); AboutOverlay.Show(); };
        TitleBar.UpdatePillClicked += (_, _) => { CloseAllOverlays(); AboutOverlay.Show(); };
        TitleBar.RefreshRequested += (_, _) => { RefreshEnvironmentStatus(); AppendLog("Environment status rescanned."); };
        ComponentsPanel.SelectedFontChanged += (_, font) => OnSelectedFontChanged(font);
        PresetPanel.ImportRequested += (_, _) => ImportOverlay.Show();
        PresetPanel.EditRequested += (_, preset) => { CloseAllOverlays(); EditOverlay.Show(preset); };
        PresetPanel.DeleteRequested += (_, preset) => DeletePreset(preset);
        ImportOverlay.ImportSucceeded += (_, preset) => OnImportSucceeded(preset);
        ImportOverlay.CloseRequested += (_, _) => CloseAllOverlays();
        EditOverlay.EditSucceeded += (_, updated) => OnEditSucceeded(updated);
        EditOverlay.CloseRequested += (_, _) => CloseAllOverlays();
        AboutOverlay.CloseRequested += (_, _) => CloseAllOverlays();
        AboutOverlay.CheckUpdateRequested += async (_, _) => await RunUpdateCheckAsync(silent: false);
        AboutOverlay.UpdateRestartRequested += (_, _) => OnUpdateRestartRequested();
        ActionBar.BackupRequested += async (_, _) => await OnBackupRequestedAsync();
        ActionBar.RestoreRequested += (_, _) => OnRestoreRequested();
        ActionBar.PresetOnlyRequested += async (_, _) => await OnPresetOnlyRequestedAsync();
        ActionBar.ApplyRequested += async (_, _) => await OnApplyRequestedAsync();

        ReloadPresetList();

        StateChanged += MainWindow_StateChanged;
        Loaded += MainWindow_Loaded;
        Closing += MainWindow_Closing;

        if (screenshotMode)
        {
            ApplyShowcaseStatus();
        }
        else
        {
            RefreshEnvironmentStatus();
            AppendLog($"Application ready (Data folder: {_paths.PortableDataRoot}).");
        }
    }

    private async void MainWindow_Loaded(object sender, RoutedEventArgs e)
    {
        if (_context.ScreenshotMode) return;
        try
        {
            await Task.Delay(750);
            await RunUpdateCheckAsync(silent: true);
        }
        catch
        {
            // Cek pembaruan latar belakang bersifat best-effort
        }
    }

    private void MainWindow_Closing(object? sender, CancelEventArgs e)
    {
        if (_context.IsBusy)
        {
            e.Cancel = true;
            ShowToast("An operation is still running. Please wait for it to finish before closing.", isError: true);
        }
    }

    private void ApplyShowcaseStatus()
    {
        StatusHeader.SetShowcasePills();
        ComponentsPanel.SetShowcaseWingetState();
        ActionBar.SetRestoreEnabled(true);

        ActivityLog.SetLogText(string.Join(Environment.NewLine,
        [
            "[16:40:12] Creating initial backup snapshot...",
            "[16:40:12] Backup created at D:\\Apps\\TerminalBeautifier\\data\\backup\\DEV-WORKSTATION\\initial",
            "[16:40:13] Installing IoskeleyMono Nerd Font (4 core styles) for current user...",
            "[16:40:13] Starship config written (Preset: My Setup (Default)).",
            "[16:40:14] Updated PowerShell 5 & PowerShell 7 profiles (Terminal-Icons + eza).",
            "[16:40:14] Installed portable Clink and enabled CMD AutoRun.",
            "[16:40:15] Updated Windows Terminal settings.json (Dimidium theme).",
            "[16:40:15] Done! Open a new terminal tab to see the updated setup."
        ]));
        ActivityLog.SetProgress(100);
    }

    public async Task CaptureScreenshotsAsync(string outputDir)
    {
        Directory.CreateDirectory(outputDir);
        await Task.Delay(350);

        async Task RenderShotAsync(string fileName)
        {
            UpdateLayout();
            await Dispatcher.InvokeAsync(() => { }, DispatcherPriority.Render);
            await Task.Delay(180);

            var width = Math.Max(1, (int)Math.Round(RootFrameBorder.ActualWidth));
            var height = Math.Max(1, (int)Math.Round(RootFrameBorder.ActualHeight));
            var rtb = new System.Windows.Media.Imaging.RenderTargetBitmap(
                width, height, 96, 96, PixelFormats.Pbgra32);
            rtb.Render(RootFrameBorder);

            var encoder = new System.Windows.Media.Imaging.PngBitmapEncoder();
            encoder.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(rtb));
            await using var fs = File.Create(Path.Combine(outputDir, fileName));
            encoder.Save(fs);
        }

        // 1. Main view - One Dark
        CloseAllOverlays();
        HideToast(animate: false);
        PresetPanel.SelectIndex(0);
        await RenderShotAsync("main-one-dark.png");

        // 2. Main view - One Light (Catppuccin Powerline preview)
        SetThemeVisualState(isDark: false, persist: false);
        PresetPanel.SelectIndex(2);
        await RenderShotAsync("main-one-light.png");

        // 3. Import Custom Preset overlay - One Dark
        SetThemeVisualState(isDark: true, persist: false);
        PresetPanel.SelectIndex(0);
        CloseAllOverlays();
        ImportOverlay.Show();
        ImportOverlay.SetName("Tokyo Night Custom");
        ImportOverlay.SetUrl("https://github.com/starship/starship/blob/master/docs/public/presets/toml/tokyo-night.toml");
        await RenderShotAsync("import-preset.png");

        // 4. About & Portable Auto-Updater overlay - One Dark
        CloseAllOverlays();
        AboutOverlay.Show();
        await RenderShotAsync("about.png");
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        var hwnd = new WindowInteropHelper(this).Handle;
        if (hwnd != IntPtr.Zero)
        {
            HwndSource.FromHwnd(hwnd)?.AddHook(WndProc);

            var cornerPref = Win32Interop.DWMWCP_ROUND;
            _ = Win32Interop.DwmSetWindowAttribute(
                hwnd,
                Win32Interop.DWMWA_WINDOW_CORNER_PREFERENCE,
                ref cornerPref,
                Marshal.SizeOf<int>());

            ApplyDwmDarkMode(hwnd, _context.IsDarkTheme);
        }
    }

    private static IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (msg == Win32Interop.WM_GETMINMAXINFO && lParam != IntPtr.Zero)
        {
            var mmi = Marshal.PtrToStructure<Win32Interop.MINMAXINFO>(lParam);
            var monitor = Win32Interop.MonitorFromWindow(hwnd, Win32Interop.MONITOR_DEFAULTTONEAREST);
            if (monitor != IntPtr.Zero)
            {
                var monitorInfo = new Win32Interop.MONITORINFO
                {
                    cbSize = Marshal.SizeOf<Win32Interop.MONITORINFO>()
                };
                if (Win32Interop.GetMonitorInfoW(monitor, ref monitorInfo))
                {
                    var rcWork = monitorInfo.rcWork;
                    var rcMonitor = monitorInfo.rcMonitor;
                    mmi.ptMaxPosition.X = Math.Abs(rcWork.Left - rcMonitor.Left);
                    mmi.ptMaxPosition.Y = Math.Abs(rcWork.Top - rcMonitor.Top);
                    mmi.ptMaxSize.X = Math.Abs(rcWork.Right - rcWork.Left);
                    mmi.ptMaxSize.Y = Math.Abs(rcWork.Bottom - rcWork.Top);
                }
            }
            Marshal.StructureToPtr(mmi, lParam, true);
            handled = true;
        }
        return IntPtr.Zero;
    }

    private static void ApplyDwmDarkMode(IntPtr hwnd, bool isDark)
    {
        if (hwnd == IntPtr.Zero) return;
        var val = isDark ? 1 : 0;
        _ = Win32Interop.DwmSetWindowAttribute(
            hwnd,
            Win32Interop.DWMWA_USE_IMMERSIVE_DARK_MODE,
            ref val,
            Marshal.SizeOf<int>());
    }

    private void MainWindow_StateChanged(object? sender, EventArgs e)
    {
        if (WindowState == WindowState.Maximized)
        {
            RootFrameBorder.Margin = new Thickness(0);
            RootFrameBorder.BorderThickness = new Thickness(0);
            TitleBar.SetMaximized(true);
        }
        else
        {
            RootFrameBorder.Margin = new Thickness(0);
            RootFrameBorder.BorderThickness = new Thickness(1);
            TitleBar.SetMaximized(false);
        }
    }

    private void Window_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Escape) return;

        if (ConfirmOverlay.Visibility == Visibility.Visible)
        {
            ConfirmOverlay.Hide();
            e.Handled = true;
        }
        else if (ImportOverlay.Visibility == Visibility.Visible ||
                 EditOverlay.Visibility == Visibility.Visible ||
                 AboutOverlay.Visibility == Visibility.Visible)
        {
            CloseAllOverlays();
            e.Handled = true;
        }
    }

    private void ReloadPresetList(string? selectId = null) =>
        PresetPanel.ReloadPresets(selectId);

    private void SetThemeVisualState(bool isDark, bool persist)
    {
        _context.IsDarkTheme = isDark;
        ((App)Application.Current).ApplyTheme(_context.IsDarkTheme);
        if (persist)
        {
            _settingsService.Save(new AppSettings
            {
                IsDarkTheme = _context.IsDarkTheme,
                SelectedFontId = ComponentsPanel.SelectedFontId
            });
        }

        TitleBar.SetThemeIcon(_context.IsDarkTheme);

        var hwnd = new WindowInteropHelper(this).Handle;
        ApplyDwmDarkMode(hwnd, _context.IsDarkTheme);

        if (_context.ScreenshotMode)
        {
            ApplyShowcaseStatus();
        }
        else
        {
            RefreshEnvironmentStatus();
        }
    }

    private FontFamily ResolvePreviewFont(FontFamily fallbackFont, bool screenshotMode)
    {
        if (screenshotMode) return fallbackFont;
        try
        {
            var dir = _orchestrator.EnsurePreviewFontDirectory();
            if (string.IsNullOrEmpty(dir)) return fallbackFont;
            var dirUri = new Uri(dir.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar) + Path.DirectorySeparatorChar);
            return new FontFamily(dirUri, "./#IoskeleyMono Nerd Font");
        }
        catch
        {
            return fallbackFont;
        }
    }

    private void OnSelectedFontChanged(TerminalFontOption font)
    {
        if (!_context.ScreenshotMode)
        {
            _settingsService.Save(new AppSettings
            {
                IsDarkTheme = _context.IsDarkTheme,
                SelectedFontId = font.Id
            });
            RefreshEnvironmentStatus();
        }
    }

    private void RefreshEnvironmentStatus()
    {
        var selectedFont = TerminalFontOption.GetById(ComponentsPanel.SelectedFontId);
        ComponentsPanel.LoadFonts(f => _orchestrator.IsFontInstalled(f), selectedFont.Id);
        var status = _orchestrator.DetectStatus(selectedFont.Id);
        StatusHeader.RefreshStatus(status, _paths.BackupDir, selectedFont.DisplayName);
        ComponentsPanel.ApplyEnvironmentStatus(status, _context.IsBusy);
        ActionBar.SetRestoreEnabled(status.HasBackup && !_context.IsBusy);
    }

    // =====================================================================
    // LAYANAN SHELL (toast, confirm, overlay) — delegasi ke view
    // =====================================================================

    private void ShowToast(string message, bool isError = false)
    {
        _toastSeq++;
        _lastToastIsError = isError;
        _toastTimer.Stop();
        ToastBanner.BeginAnimation(OpacityProperty, null);

        ToastMessageText.Text = message;
        if (isError)
        {
            ToastBanner.SetResourceReference(Border.BackgroundProperty, "ToastErrorBgBrush");
            ToastBanner.SetResourceReference(Border.BorderBrushProperty, "ToastErrorBorderBrush");
            ToastMessageText.SetResourceReference(TextBlock.ForegroundProperty, "RestoreFgBrush");
            ToastDot.Fill = UiHelpers.BrushFromHex("#F87171");
        }
        else
        {
            ToastBanner.SetResourceReference(Border.BackgroundProperty, "ToastSuccessBgBrush");
            ToastBanner.SetResourceReference(Border.BorderBrushProperty, "ToastSuccessBorderBrush");
            ToastMessageText.SetResourceReference(TextBlock.ForegroundProperty, "VersionPillFgBrush");
            ToastDot.Fill = UiHelpers.BrushFromHex("#4ADE80");
        }

        ToastBanner.Visibility = Visibility.Visible;
        var fadeIn = new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(160))
        {
            EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }
        };
        ToastBanner.BeginAnimation(OpacityProperty, fadeIn);

        _toastTimer.Interval = TimeSpan.FromSeconds(isError ? 6 : 4);
        _toastTimer.Start();
    }

    private void HideToast(bool animate = true)
    {
        _toastTimer.Stop();
        if (!animate || ToastBanner.Visibility != Visibility.Visible)
        {
            _toastSeq++;
            ToastBanner.BeginAnimation(OpacityProperty, null);
            ToastBanner.Opacity = 0;
            ToastBanner.Visibility = Visibility.Collapsed;
            return;
        }

        var seq = ++_toastSeq;
        var fadeOut = new DoubleAnimation(ToastBanner.Opacity, 0, TimeSpan.FromMilliseconds(220))
        {
            EasingFunction = new CubicEase { EasingMode = EasingMode.EaseIn }
        };
        fadeOut.Completed += (_, _) =>
        {
            if (_toastSeq == seq)
            {
                ToastBanner.Visibility = Visibility.Collapsed;
            }
        };
        ToastBanner.BeginAnimation(OpacityProperty, fadeOut);
    }

    private void DismissToastBtn_Click(object sender, RoutedEventArgs e) =>
        HideToast(animate: true);

    private void ToastBanner_MouseEnter(object sender, MouseEventArgs e) =>
        _toastTimer.Stop();

    private void ToastBanner_MouseLeave(object sender, MouseEventArgs e)
    {
        if (ToastBanner.Visibility == Visibility.Visible)
        {
            _toastTimer.Interval = TimeSpan.FromSeconds(_lastToastIsError ? 6 : 4);
            _toastTimer.Start();
        }
    }

    private void ShowConfirm(string title, string message, string confirmLabel, bool isDanger, Func<Task> onConfirm) =>
        ConfirmOverlay.Show(title, message, confirmLabel, isDanger, onConfirm);

    private void CloseAllOverlays()
    {
        AboutOverlay.Hide();
        ImportOverlay.Hide();
        EditOverlay.Hide();
        ConfirmOverlay.Hide();
    }

    // =====================================================================
    // IMPORT, EDIT & DELETE PRESET
    // =====================================================================

    private void OnImportSucceeded(StarshipPreset imported)
    {
        CloseAllOverlays();
        ReloadPresetList(imported.Id);
        AppendLog($"Imported and validated custom preset '{imported.DisplayName}'.");
        ShowToast($"Custom preset '{imported.DisplayName}' imported successfully.");
    }

    private void OnEditSucceeded(StarshipPreset updated)
    {
        CloseAllOverlays();
        ReloadPresetList(updated.Id);
        AppendLog($"Updated and validated custom preset '{updated.DisplayName}'.");
        ShowToast($"Custom preset '{updated.DisplayName}' saved and validated.");
    }

    private void DeletePreset(StarshipPreset preset)
    {
        ShowConfirm(
            "Delete Custom Preset",
            $"Remove custom preset '{preset.DisplayName}' from your portable presets folder?",
            "Delete",
            isDanger: true,
            onConfirm: () =>
            {
                _orchestrator.DeleteCustomPreset(preset.Id);
                ReloadPresetList();
                AppendLog($"Deleted custom preset '{preset.DisplayName}'.");
                ShowToast($"Deleted custom preset '{preset.DisplayName}'.");
                return Task.CompletedTask;
            });
    }

    // =====================================================================
    // ABOUT OVERLAY & PORTABLE AUTO-UPDATE + RESTART
    // =====================================================================

    private async Task RunUpdateCheckAsync(bool silent)
    {
        AboutOverlay.SetChecking(true);
        if (!silent)
        {
            AboutOverlay.SetUpdateStatus("Checking GitHub Releases for updates...");
        }

        var result = await _updateService.CheckForUpdateAsync();
        _latestUpdateResult = result;

        AboutOverlay.SetChecking(false);

        if (result.IsUpdateAvailable)
        {
            AboutOverlay.SetUpdateAvailable(result);
            TitleBar.ShowUpdateAvailable(result.LatestVersion);
        }
        else
        {
            AboutOverlay.SetUpdateNotAvailable();
            TitleBar.HideUpdateAvailable();

            if (!silent || !result.IsError)
            {
                AboutOverlay.SetUpdateStatus(result.StatusMessage);
            }
        }
    }

    private void OnUpdateRestartRequested()
    {
        if (_latestUpdateResult?.DownloadUrl is null) return;
        var target = _latestUpdateResult;

        ShowConfirm(
            "Update & Restart",
            $"Download TerminalBeautifier v{target.LatestVersion} ({target.AssetName}), replace the current portable executable, and restart automatically?",
            "Update & Restart",
            isDanger: false,
            onConfirm: () => PerformUpdateAndRestartAsync(target));
    }

    private async Task PerformUpdateAndRestartAsync(UpdateCheckResult target)
    {
        var currentExe = Environment.ProcessPath;
        if (string.IsNullOrWhiteSpace(currentExe) ||
            !currentExe.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(Path.GetFileName(currentExe), "dotnet.exe", StringComparison.OrdinalIgnoreCase))
        {
            ShowToast("Update & Restart is only available when running the packaged TerminalBeautifier.exe.", isError: true);
            return;
        }

        AboutOverlay.SetDownloadButtonsEnabled(false);
        AboutOverlay.SetDownloadProgress(0, visible: true);
        AboutOverlay.SetUpdateStatus($"Downloading v{target.LatestVersion}...");

        try
        {
            var progress = new Progress<int>(pct =>
            {
                AboutOverlay.SetDownloadProgress(pct, visible: true);
                AboutOverlay.SetUpdateStatus($"Downloading v{target.LatestVersion}... {pct}%");
            });

            var stagedPath = await _updateService.DownloadUpdateAsync(
                target.DownloadUrl!,
                currentExe,
                progress,
                expectedSha256: target.ExpectedSha256);
            AboutOverlay.SetUpdateStatus("Applying update and restarting...");
            _updateService.LaunchUpdaterAndRestart(currentExe, stagedPath);
            Application.Current.Shutdown(0);
        }
        catch (Exception ex)
        {
            AboutOverlay.SetUpdateStatus($"Update failed: {ex.Message}");
            ShowToast($"Update failed: {ex.Message}", isError: true);
        }
        finally
        {
            AboutOverlay.SetDownloadButtonsEnabled(true);
            AboutOverlay.SetDownloadProgress(0, visible: false);
        }
    }

    // =====================================================================
    // MAIN ACTIONS (BACKUP, RESTORE, SWITCH PRESET, APPLY 1-CLICK)
    // =====================================================================

    private async Task OnBackupRequestedAsync()
    {
        var status = _orchestrator.DetectStatus();
        if (status.HasBackup)
        {
            ShowConfirm(
                "Overwrite Existing Backup?",
                $"A backup snapshot already exists (created: {status.BackupTimestamp}).\n\nDo you want to overwrite it with your current terminal configuration?",
                "Overwrite Backup",
                isDanger: false,
                onConfirm: () => RunBusyOperationAsync(p => _orchestrator.CreateManualBackupAsync(overwriteExisting: true, p), "Backup snapshot refreshed."));
            return;
        }

        await RunBusyOperationAsync(
            p => _orchestrator.CreateManualBackupAsync(overwriteExisting: false, p),
            "Backup snapshot created.");
    }

    private async Task OnApplyRequestedAsync()
    {
        var preset = PresetPanel.SelectedPreset ?? _orchestrator.ResolvePresetById(null);
        var options = new InstallOptions
        {
            SelectedPresetId = preset.Id,
            SelectedFontId = ComponentsPanel.SelectedFontId,
            InstallFont = ComponentsPanel.InstallFont,
            ConfigurePs5 = ComponentsPanel.ConfigurePs5,
            ConfigurePs7 = ComponentsPanel.ConfigurePs7,
            ConfigureCmd = ComponentsPanel.ConfigureCmd,
            ConfigureWindowsTerminal = ComponentsPanel.ConfigureWindowsTerminal,
            InstallPs7ViaWinget = ComponentsPanel.InstallPs7ViaWinget,
            InstallWindowsTerminalViaWinget = ComponentsPanel.InstallWindowsTerminalViaWinget
        };

        await RunBusyOperationAsync(
            p => _orchestrator.ApplyAsync(options, p),
            $"Applied '{preset.DisplayName}'! Restart Windows Terminal (close all tabs and reopen) to see the changes.");
    }

    private async Task OnPresetOnlyRequestedAsync()
    {
        var preset = PresetPanel.SelectedPreset ?? _orchestrator.ResolvePresetById(null);
        await RunBusyOperationAsync(
            p => _orchestrator.ApplyPresetOnlyAsync(preset.Id, p),
            $"Switched Starship preset to '{preset.DisplayName}'.");
    }

    private void OnRestoreRequested()
    {
        ShowConfirm(
            "Confirm Restore",
            "Windows Terminal settings, PowerShell 5 & 7 profiles, CMD/Clink AutoRun, starship.toml, and fonts installed by this app will be reverted to the initial backup snapshot.\n\nProceed with Restore?",
            "Restore",
            isDanger: true,
            onConfirm: () => RunBusyOperationAsync(
                p => _orchestrator.RestoreAsync(p),
                "Terminal configuration restored to its original state."));
    }

    private async Task RunBusyOperationAsync(Func<IProgress<ProgressReport>, Task> action, string successToast)
    {
        SetBusy(true);
        HideToast(animate: false);
        ActivityLog.SetProgress(0);

        var progress = new Progress<ProgressReport>(report =>
        {
            ActivityLog.SetProgress(report.Percent);
            ActivityLog.AppendLog(report.Message);
        });

        try
        {
            await action(progress);
            ShowToast(successToast, isError: false);
        }
        catch (Exception ex)
        {
            ActivityLog.AppendLog($"ERROR: {ex.Message}");
            ActivityLog.SetProgressLabel("Failed");
            ShowToast(ex.Message, isError: true);
        }
        finally
        {
            SetBusy(false);
            RefreshEnvironmentStatus();
        }
    }

    private void SetBusy(bool busy)
    {
        _context.IsBusy = busy;
        TitleBar.SetBusy(busy);
        PresetPanel.SetBusy(busy);
        ComponentsPanel.SetBusy(busy);
        ActionBar.SetBusy(busy);
    }

    private void AppendLog(string message) => ActivityLog.AppendLog(message);
}
