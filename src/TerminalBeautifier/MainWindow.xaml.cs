using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using Microsoft.Win32;
using TerminalBeautifier.Models;
using TerminalBeautifier.Native;
using TerminalBeautifier.Services;

namespace TerminalBeautifier;

public partial class MainWindow : Window
{
    private const string SunIconGeometry =
        "M8,3.2 V1.5 M8,14.5 V12.8 M3.2,8 H1.5 M14.5,8 H12.8 M4.6,4.6 L3.4,3.4 M12.6,12.6 L11.4,11.4 M11.4,4.6 L12.6,3.4 M3.4,12.6 L4.6,11.4 M10.6,8 A2.6,2.6 0 1 1 5.4,8 A2.6,2.6 0 1 1 10.6,8 Z";

    private const string MoonIconGeometry =
        "M12.8,9.8 A5.2,5.2 0 0 1 6.2,3.2 A5.2,5.2 0 1 0 12.8,9.8 Z";

    private readonly PathResolver _paths;
    private readonly AppSettingsService _settingsService;
    private readonly BeautifierOrchestrator _orchestrator;
    private readonly UpdateService _updateService;
    private readonly FontFamily _appFont;

    private bool _isBusy;
    private bool _isDarkTheme = true;
    private bool _screenshotMode;
    private string? _selectedLocalTomlPath;
    private UpdateCheckResult? _latestUpdateResult;
    private Func<Task>? _pendingConfirmAction;

    public MainWindow() : this(screenshotMode: false)
    {
    }

    public MainWindow(bool screenshotMode)
    {
        InitializeComponent();

        _screenshotMode = screenshotMode;
        _appFont = (FontFamily)FindResource("AppFont");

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

        var ver = UpdateService.GetCurrentVersion();
        TitleVersionBadgeText.Text = $"PORTABLE · v{ver}";
        AboutVersionPillText.Text = $"v{ver}";
        AboutMetaVersionText.Text = $"v{ver}";
        AboutUpdateStatusText.Text = $"Current version v{ver} · Check GitHub Releases for updates";
        AboutAppFolderRun.Text = _paths.AppFolder;
        AboutDataFolderRun.Text = _paths.PortableDataRoot;

        if (!screenshotMode)
        {
            var savedSettings = _settingsService.Load();
            _isDarkTheme = savedSettings.IsDarkTheme;
            if (!_isDarkTheme)
            {
                ((App)Application.Current).ApplyTheme(false);
                ThemeIconPath.Data = Geometry.Parse(MoonIconGeometry);
                ThemeToggleBtn.ToolTip = "Switch to One Dark";
            }
        }

        ReloadPresetList();

        StateChanged += MainWindow_StateChanged;
        Loaded += MainWindow_Loaded;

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
        if (_screenshotMode) return;
        await Task.Delay(750);
        await RunUpdateCheckAsync(silent: true);
    }

    private void ApplyShowcaseStatus()
    {
        StatusPillsPanel.Children.Clear();
        AddStatusPill("Windows Terminal", true);
        AddStatusPill("PowerShell 5", true);
        AddStatusPill("PowerShell 7", true);
        AddStatusPill("CMD + Clink", true);
        AddStatusPill("IoskeleyMono Font", true);
        AddStatusPill("Backup Ready", true);

        ChkInstallPs7Winget.Content = "Install PowerShell 7 via winget (Installed)";
        ChkInstallPs7Winget.IsChecked = false;
        ChkInstallPs7Winget.IsEnabled = false;
        ChkInstallWtWinget.Content = "Install Windows Terminal via winget (Installed)";
        ChkInstallWtWinget.IsChecked = false;
        ChkInstallWtWinget.IsEnabled = false;
        RestoreBtn.IsEnabled = true;

        LogTextBox.Text = string.Join(Environment.NewLine,
        [
            "[16:40:12] Creating initial backup snapshot...",
            "[16:40:12] Backup created at D:\\Apps\\TerminalBeautifier\\data\\backup\\DEV-WORKSTATION\\initial",
            "[16:40:13] Installing IoskeleyMono Nerd Font (4 core styles) for current user...",
            "[16:40:13] Starship config written (Preset: My Setup (Default)).",
            "[16:40:14] Updated PowerShell 5 & PowerShell 7 profiles (Terminal-Icons + eza).",
            "[16:40:14] Installed portable Clink and enabled CMD AutoRun.",
            "[16:40:15] Updated Windows Terminal settings.json (Dimidium theme).",
            "[16:40:15] Done! Open a new terminal tab to see the updated setup."
        ]);
        ActionProgressBar.Value = 100;
        ProgressPercentText.Text = "100%";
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
        ToastBanner.Visibility = Visibility.Collapsed;
        PresetListBox.SelectedIndex = 0;
        await RenderShotAsync("main-one-dark.png");

        // 2. Main view - One Light (Catppuccin Powerline preview)
        SetThemeVisualState(isDark: false, persist: false);
        PresetListBox.SelectedIndex = 2;
        await RenderShotAsync("main-one-light.png");

        // 3. Import Custom Preset overlay - One Dark
        SetThemeVisualState(isDark: true, persist: false);
        PresetListBox.SelectedIndex = 0;
        CloseAllOverlays();
        ImportNameTextBox.Text = "Tokyo Night Custom";
        ImportUrlTextBox.Text = "https://github.com/starship/starship/blob/master/docs/public/presets/toml/tokyo-night.toml";
        ImportOverlay.Visibility = Visibility.Visible;
        await RenderShotAsync("import-preset.png");

        // 4. About & Portable Auto-Updater overlay - One Dark
        CloseAllOverlays();
        AboutOverlay.Visibility = Visibility.Visible;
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

            ApplyDwmDarkMode(hwnd, _isDarkTheme);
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
            MaxBtn.Content = "\u2750";
        }
        else
        {
            RootFrameBorder.Margin = new Thickness(0);
            RootFrameBorder.BorderThickness = new Thickness(1);
            MaxBtn.Content = "\u25A1";
        }
    }

    private void Window_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Escape) return;

        if (ConfirmOverlay.Visibility == Visibility.Visible)
        {
            ConfirmCancelBtn_Click(sender, new RoutedEventArgs());
            e.Handled = true;
        }
        else if (ImportOverlay.Visibility == Visibility.Visible || AboutOverlay.Visibility == Visibility.Visible)
        {
            CloseAllOverlays();
            e.Handled = true;
        }
    }

    private void ReloadPresetList(string? selectId = null)
    {
        var all = _orchestrator.GetAllPresets();
        PresetListBox.ItemsSource = all;

        var target = !string.IsNullOrEmpty(selectId)
            ? all.FirstOrDefault(p => string.Equals(p.Id, selectId, StringComparison.OrdinalIgnoreCase))
            : all.FirstOrDefault();

        PresetListBox.SelectedItem = target;
        if (target is not null)
        {
            PresetListBox.ScrollIntoView(target);
        }
    }

    private void SetThemeVisualState(bool isDark, bool persist)
    {
        _isDarkTheme = isDark;
        ((App)Application.Current).ApplyTheme(_isDarkTheme);
        if (persist)
        {
            _settingsService.Save(new AppSettings { IsDarkTheme = _isDarkTheme });
        }

        ThemeIconPath.Data = Geometry.Parse(_isDarkTheme ? SunIconGeometry : MoonIconGeometry);
        ThemeToggleBtn.ToolTip = _isDarkTheme ? "Switch to One Light" : "Switch to One Dark";

        var hwnd = new WindowInteropHelper(this).Handle;
        ApplyDwmDarkMode(hwnd, _isDarkTheme);

        if (_screenshotMode)
        {
            ApplyShowcaseStatus();
        }
        else
        {
            RefreshEnvironmentStatus();
        }
    }

    private void ThemeToggleBtn_Click(object sender, RoutedEventArgs e) =>
        SetThemeVisualState(!_isDarkTheme, persist: true);

    private void MinBtn_Click(object sender, RoutedEventArgs e) =>
        WindowState = WindowState.Minimized;

    private void MaxBtn_Click(object sender, RoutedEventArgs e) =>
        WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;

    private void CloseBtn_Click(object sender, RoutedEventArgs e) =>
        Close();

    private void RefreshEnvironmentStatus()
    {
        var status = _orchestrator.DetectStatus();
        StatusPillsPanel.Children.Clear();

        AddStatusPill("Windows Terminal", status.HasWindowsTerminal);
        AddStatusPill("PowerShell 5", status.HasPowerShell5);
        AddStatusPill("PowerShell 7", status.HasPowerShell7);
        AddStatusPill("CMD + Clink", status.HasClinkConfigured);
        AddStatusPill("IoskeleyMono Font", status.HasFontInstalled);
        AddStatusPill(
            status.HasBackup ? "Backup Ready" : "No Backup",
            status.HasBackup,
            neutralWhenFalse: true,
            toolTip: $"Backup location: {_paths.BackupDir}");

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
            ChkInstallPs7Winget.IsEnabled = status.HasWinget && !_isBusy;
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
            ChkInstallWtWinget.IsEnabled = status.HasWinget && !_isBusy;
        }

        RestoreBtn.IsEnabled = status.HasBackup && !_isBusy;
    }

    private void AddStatusPill(string label, bool ok, bool neutralWhenFalse = false, string? toolTip = null)
    {
        string bg, border, dot, text;
        if (_isDarkTheme)
        {
            bg = ok ? "#1A2E25" : (neutralWhenFalse ? "#262B36" : "#33281A");
            border = ok ? "#2B5B44" : (neutralWhenFalse ? "#394152" : "#664B24");
            dot = ok ? "#4ADE80" : (neutralWhenFalse ? "#7D8594" : "#E5C07B");
            text = ok ? "#A7F3D0" : (neutralWhenFalse ? "#ABB2BF" : "#FDE68A");
        }
        else
        {
            bg = ok ? "#F0FDF4" : (neutralWhenFalse ? "#F8FAFC" : "#FFFBEB");
            border = ok ? "#BBF7D0" : (neutralWhenFalse ? "#D5DFEC" : "#FDE68A");
            dot = ok ? "#16A34A" : (neutralWhenFalse ? "#64748B" : "#D97706");
            text = ok ? "#166534" : (neutralWhenFalse ? "#475569" : "#92400E");
        }

        var pill = new Border
        {
            Background = BrushFromHex(bg),
            BorderBrush = BrushFromHex(border),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(3),
            Padding = new Thickness(8, 3, 8, 3),
            Margin = new Thickness(0, 0, 6, 4),
            ToolTip = toolTip
        };

        var row = new StackPanel { Orientation = Orientation.Horizontal };
        row.Children.Add(new System.Windows.Shapes.Ellipse
        {
            Width = 6,
            Height = 6,
            Fill = BrushFromHex(dot),
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(0, 0, 6, 0)
        });
        row.Children.Add(new TextBlock
        {
            Text = label,
            FontFamily = _appFont,
            FontSize = 11,
            FontWeight = FontWeights.SemiBold,
            Foreground = BrushFromHex(text),
            VerticalAlignment = VerticalAlignment.Center
        });

        pill.Child = row;
        StatusPillsPanel.Children.Add(pill);
    }

    private async void PresetListBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (PresetListBox.SelectedItem is not StarshipPreset preset)
        {
            DeletePresetBtn.Visibility = Visibility.Collapsed;
            return;
        }

        DeletePresetBtn.Visibility = preset.IsCustom ? Visibility.Visible : Visibility.Collapsed;
        RenderPresetPreview(preset, preset.PreviewLines);

        if (preset.IsCustom)
        {
            var liveLines = await _orchestrator.RenderCustomPreviewAsync(preset);
            if (PresetListBox.SelectedItem is StarshipPreset current &&
                string.Equals(current.Id, preset.Id, StringComparison.OrdinalIgnoreCase))
            {
                RenderPresetPreview(preset, liveLines);
            }
        }
    }

    private void RenderPresetPreview(StarshipPreset preset, IReadOnlyList<IReadOnlyList<PreviewSegment>> lines)
    {
        PreviewTitleText.Text = $"Preview: {preset.DisplayName} (Dimidium · Ioskeley Mono)";
        PresetDescriptionText.Text = preset.Description;
        PreviewLinesPanel.Children.Clear();

        foreach (var line in lines)
        {
            var linePanel = new WrapPanel { Margin = new Thickness(0, 1, 0, 1) };
            foreach (var seg in line)
            {
                var tb = new TextBlock
                {
                    Text = seg.Text,
                    FontFamily = _appFont,
                    FontSize = 11.5,
                    Foreground = BrushFromHex(seg.ForegroundHex),
                    FontWeight = seg.IsBold ? FontWeights.Bold : FontWeights.Normal
                };

                if (!string.IsNullOrEmpty(seg.BackgroundHex))
                {
                    linePanel.Children.Add(new Border
                    {
                        Background = BrushFromHex(seg.BackgroundHex),
                        Child = tb
                    });
                }
                else
                {
                    linePanel.Children.Add(tb);
                }
            }
            PreviewLinesPanel.Children.Add(linePanel);
        }
    }

    // =====================================================================
    // INLINE TOASTS & OVERLAYS (ZERO MESSAGEBOXES / ZERO POPUP WINDOWS)
    // =====================================================================

    private void ShowToast(string message, bool isError = false)
    {
        ToastMessageText.Text = message;
        if (isError)
        {
            ToastBanner.SetResourceReference(Border.BackgroundProperty, "ToastErrorBgBrush");
            ToastBanner.SetResourceReference(Border.BorderBrushProperty, "ToastErrorBorderBrush");
            ToastMessageText.SetResourceReference(TextBlock.ForegroundProperty, "RestoreFgBrush");
        }
        else
        {
            ToastBanner.SetResourceReference(Border.BackgroundProperty, "ToastSuccessBgBrush");
            ToastBanner.SetResourceReference(Border.BorderBrushProperty, "ToastSuccessBorderBrush");
            ToastMessageText.SetResourceReference(TextBlock.ForegroundProperty, "VersionPillFgBrush");
        }
        ToastBanner.Visibility = Visibility.Visible;
    }

    private void DismissToastBtn_Click(object sender, RoutedEventArgs e) =>
        ToastBanner.Visibility = Visibility.Collapsed;

    private void ShowConfirm(string title, string message, string confirmLabel, bool isDanger, Func<Task> onConfirm)
    {
        ConfirmTitleText.Text = title;
        ConfirmMessageText.Text = message;
        ConfirmProceedBtn.Content = confirmLabel;
        _pendingConfirmAction = onConfirm;

        if (isDanger)
        {
            ConfirmProceedBtn.SetResourceReference(Button.BackgroundProperty, "RestoreBgBrush");
            ConfirmProceedBtn.SetResourceReference(Button.BorderBrushProperty, "RestoreBorderBrush");
            ConfirmProceedBtn.SetResourceReference(Button.ForegroundProperty, "RestoreFgBrush");
        }
        else
        {
            ConfirmProceedBtn.SetResourceReference(Button.BackgroundProperty, "ZedBlueBrush");
            ConfirmProceedBtn.SetResourceReference(Button.BorderBrushProperty, "ZedBlueBrush");
            ConfirmProceedBtn.Foreground = Brushes.White;
        }

        ConfirmOverlay.Visibility = Visibility.Visible;
    }

    private void ConfirmCancelBtn_Click(object sender, RoutedEventArgs e)
    {
        _pendingConfirmAction = null;
        ConfirmOverlay.Visibility = Visibility.Collapsed;
    }

    private async void ConfirmProceedBtn_Click(object sender, RoutedEventArgs e)
    {
        var action = _pendingConfirmAction;
        _pendingConfirmAction = null;
        ConfirmOverlay.Visibility = Visibility.Collapsed;
        if (action is not null)
        {
            await action();
        }
    }

    private void CloseAllOverlays()
    {
        AboutOverlay.Visibility = Visibility.Collapsed;
        ImportOverlay.Visibility = Visibility.Collapsed;
        ConfirmOverlay.Visibility = Visibility.Collapsed;
    }

    private void CloseOverlayBtn_Click(object sender, RoutedEventArgs e) =>
        CloseAllOverlays();

    // =====================================================================
    // IMPORT CUSTOM PRESET OVERLAY
    // =====================================================================

    private void ImportPresetBtn_Click(object sender, RoutedEventArgs e)
    {
        CloseAllOverlays();
        ImportNameTextBox.Text = string.Empty;
        ImportUrlTextBox.Text = string.Empty;
        _selectedLocalTomlPath = null;
        ImportLocalFileText.Text = "No local file selected";
        ImportErrorText.Visibility = Visibility.Collapsed;
        ImportOverlay.Visibility = Visibility.Visible;
        ImportUrlTextBox.Focus();
    }

    private void ImportUrlTextBox_TextChanged(object sender, TextChangedEventArgs e)
    {
        if (!string.IsNullOrWhiteSpace(ImportUrlTextBox.Text))
        {
            _selectedLocalTomlPath = null;
            ImportLocalFileText.Text = "Using URL / path above";
        }
    }

    private void ImportBrowseBtn_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFileDialog
        {
            Title = "Select Starship Preset File (.toml)",
            Filter = "TOML Config (*.toml)|*.toml|All Files (*.*)|*.*",
            CheckFileExists = true
        };

        if (dialog.ShowDialog(this) == true)
        {
            _selectedLocalTomlPath = dialog.FileName;
            ImportUrlTextBox.Text = string.Empty;
            ImportLocalFileText.Text = Path.GetFileName(dialog.FileName);
            ImportErrorText.Visibility = Visibility.Collapsed;
        }
    }

    private async void ImportSubmitBtn_Click(object sender, RoutedEventArgs e)
    {
        var urlOrPath = ImportUrlTextBox.Text.Trim();
        var name = ImportNameTextBox.Text.Trim();

        if (string.IsNullOrWhiteSpace(urlOrPath) && string.IsNullOrWhiteSpace(_selectedLocalTomlPath))
        {
            ImportErrorText.Text = "Enter a GitHub / Raw URL (or local file path) or browse a .toml file first.";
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
                imported = await _orchestrator.ImportCustomPresetFromFileAsync(name, _selectedLocalTomlPath);
            }
            else if (File.Exists(urlOrPath))
            {
                imported = await _orchestrator.ImportCustomPresetFromFileAsync(name, urlOrPath);
            }
            else
            {
                imported = await _orchestrator.ImportCustomPresetFromUrlAsync(name, urlOrPath);
            }

            CloseAllOverlays();
            ReloadPresetList(imported.Id);
            AppendLog($"Imported and validated custom preset '{imported.DisplayName}'.");
            ShowToast($"Custom preset '{imported.DisplayName}' imported successfully.");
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
        ImportNameTextBox.IsEnabled = !busy;
        ImportUrlTextBox.IsEnabled = !busy;
        ImportSubmitBtn.Content = busy ? "Validating..." : "Import & Validate";
    }

    private void DeletePresetBtn_Click(object sender, RoutedEventArgs e)
    {
        if (PresetListBox.SelectedItem is not StarshipPreset preset || !preset.IsCustom) return;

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

    private void AboutBtn_Click(object sender, RoutedEventArgs e)
    {
        CloseAllOverlays();
        AboutOverlay.Visibility = Visibility.Visible;
    }

    private void TitleUpdateBtn_Click(object sender, RoutedEventArgs e)
    {
        CloseAllOverlays();
        AboutOverlay.Visibility = Visibility.Visible;
    }

    private async void CheckUpdateBtn_Click(object sender, RoutedEventArgs e) =>
        await RunUpdateCheckAsync(silent: false);

    private async Task RunUpdateCheckAsync(bool silent)
    {
        CheckUpdateBtn.IsEnabled = false;
        if (!silent)
        {
            AboutUpdateStatusText.Text = "Checking GitHub Releases for updates...";
        }

        var result = await _updateService.CheckForUpdateAsync();
        _latestUpdateResult = result;

        CheckUpdateBtn.IsEnabled = true;

        if (result.IsUpdateAvailable)
        {
            AboutUpdateStatusText.Text = result.StatusMessage;
            UpdateRestartBtn.Visibility = Visibility.Visible;
            TitleUpdateBtn.Content = $"Update v{result.LatestVersion}";
            TitleUpdateBtn.Visibility = Visibility.Visible;
        }
        else
        {
            UpdateRestartBtn.Visibility = Visibility.Collapsed;
            TitleUpdateBtn.Visibility = Visibility.Collapsed;

            if (!silent || !result.IsError)
            {
                AboutUpdateStatusText.Text = result.StatusMessage;
            }
        }
    }

    private void UpdateRestartBtn_Click(object sender, RoutedEventArgs e)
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

        CheckUpdateBtn.IsEnabled = false;
        UpdateRestartBtn.IsEnabled = false;
        UpdateDownloadProgressBar.Visibility = Visibility.Visible;
        UpdateDownloadProgressBar.Value = 0;
        AboutUpdateStatusText.Text = $"Downloading v{target.LatestVersion}...";

        try
        {
            var progress = new Progress<int>(pct =>
            {
                UpdateDownloadProgressBar.Value = pct;
                AboutUpdateStatusText.Text = $"Downloading v{target.LatestVersion}... {pct}%";
            });

            var stagedPath = await _updateService.DownloadUpdateAsync(target.DownloadUrl!, currentExe, progress);
            AboutUpdateStatusText.Text = "Applying update and restarting...";
            _updateService.LaunchUpdaterAndRestart(currentExe, stagedPath);
            Application.Current.Shutdown(0);
        }
        catch (Exception ex)
        {
            AboutUpdateStatusText.Text = $"Update failed: {ex.Message}";
            ShowToast($"Update failed: {ex.Message}", isError: true);
        }
        finally
        {
            CheckUpdateBtn.IsEnabled = true;
            UpdateRestartBtn.IsEnabled = true;
            UpdateDownloadProgressBar.Visibility = Visibility.Collapsed;
        }
    }

    // =====================================================================
    // CLICKABLE LINKS IN ABOUT
    // =====================================================================

    private void OpenEmailLink_Click(object sender, MouseButtonEventArgs e) =>
        OpenShellTarget($"mailto:{UpdateService.EmailAddress}");

    private void OpenWebsiteLink_Click(object sender, MouseButtonEventArgs e) =>
        OpenShellTarget(UpdateService.WebsiteUrl);

    private void OpenTelegramLink_Click(object sender, MouseButtonEventArgs e) =>
        OpenShellTarget(UpdateService.TelegramUrl);

    private void OpenGitHubLink_Click(object sender, MouseButtonEventArgs e) =>
        OpenShellTarget(UpdateService.GitHubRepoUrl);

    private void OpenGitHubBtn_Click(object sender, RoutedEventArgs e) =>
        OpenShellTarget(UpdateService.GitHubRepoUrl);

    private void OpenTelegramBtn_Click(object sender, RoutedEventArgs e) =>
        OpenShellTarget(UpdateService.TelegramUrl);

    private void OpenAppFolder_Click(object sender, MouseButtonEventArgs e) =>
        OpenFolderInExplorer(_paths.AppFolder);

    private void OpenDataFolder_Click(object sender, MouseButtonEventArgs e)
    {
        if (!Directory.Exists(_paths.PortableDataRoot))
        {
            Directory.CreateDirectory(_paths.PortableDataRoot);
        }
        OpenFolderInExplorer(_paths.PortableDataRoot);
    }

    private void OpenFolderInExplorer(string folderPath)
    {
        try
        {
            if (Directory.Exists(folderPath))
            {
                Process.Start(new ProcessStartInfo("explorer.exe", $"\"{folderPath}\"") { UseShellExecute = true });
            }
            else
            {
                ShowToast($"Folder does not exist yet: {folderPath}", isError: true);
            }
        }
        catch (Exception ex)
        {
            ShowToast($"Unable to open folder: {ex.Message}", isError: true);
        }
    }

    private void OpenShellTarget(string target)
    {
        try
        {
            Process.Start(new ProcessStartInfo(target) { UseShellExecute = true });
        }
        catch (Exception ex)
        {
            ShowToast($"Unable to open link: {ex.Message}", isError: true);
        }
    }

    // =====================================================================
    // MAIN ACTIONS (BACKUP, RESTORE, SWITCH PRESET, APPLY 1-CLICK)
    // =====================================================================

    private async void BackupBtn_Click(object sender, RoutedEventArgs e)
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

    private async void ApplyBtn_Click(object sender, RoutedEventArgs e)
    {
        var preset = PresetListBox.SelectedItem as StarshipPreset ?? StarshipPreset.Catalog[0];
        var options = new InstallOptions
        {
            SelectedPresetId = preset.Id,
            InstallFont = ChkInstallFont.IsChecked == true,
            ConfigurePs5 = ChkPs5.IsChecked == true,
            ConfigurePs7 = ChkPs7.IsChecked == true,
            ConfigureCmd = ChkCmd.IsChecked == true,
            ConfigureWindowsTerminal = ChkWt.IsChecked == true,
            InstallPs7ViaWinget = ChkInstallPs7Winget.IsEnabled && ChkInstallPs7Winget.IsChecked == true,
            InstallWindowsTerminalViaWinget = ChkInstallWtWinget.IsEnabled && ChkInstallWtWinget.IsChecked == true
        };

        await RunBusyOperationAsync(
            p => _orchestrator.ApplyAsync(options, p),
            $"Applied '{preset.DisplayName}'! Open a new terminal tab to see the changes.");
    }

    private async void PresetOnlyBtn_Click(object sender, RoutedEventArgs e)
    {
        var preset = PresetListBox.SelectedItem as StarshipPreset ?? StarshipPreset.Catalog[0];
        await RunBusyOperationAsync(
            p => _orchestrator.ApplyPresetOnlyAsync(preset.Id, p),
            $"Switched Starship preset to '{preset.DisplayName}'.");
    }

    private void RestoreBtn_Click(object sender, RoutedEventArgs e)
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

    private void RefreshBtn_Click(object sender, RoutedEventArgs e)
    {
        RefreshEnvironmentStatus();
        AppendLog("Environment status rescanned.");
    }

    private async Task RunBusyOperationAsync(Func<IProgress<ProgressReport>, Task> action, string successToast)
    {
        SetBusy(true);
        ToastBanner.Visibility = Visibility.Collapsed;
        ActionProgressBar.Value = 0;
        ProgressPercentText.Text = "0%";

        var progress = new Progress<ProgressReport>(report =>
        {
            ActionProgressBar.Value = Math.Clamp(report.Percent, 0, 100);
            ProgressPercentText.Text = $"{ActionProgressBar.Value:0}%";
            AppendLog(report.Message);
        });

        try
        {
            await action(progress);
            ShowToast(successToast, isError: false);
        }
        catch (Exception ex)
        {
            AppendLog($"ERROR: {ex.Message}");
            ProgressPercentText.Text = "Failed";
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
        _isBusy = busy;
        ApplyBtn.IsEnabled = !busy;
        PresetOnlyBtn.IsEnabled = !busy;
        BackupBtn.IsEnabled = !busy;
        ImportPresetBtn.IsEnabled = !busy;
        DeletePresetBtn.IsEnabled = !busy;
        RefreshBtn.IsEnabled = !busy;
        AboutBtn.IsEnabled = !busy;
        PresetListBox.IsEnabled = !busy;
        ChkInstallFont.IsEnabled = !busy;
        ChkPs5.IsEnabled = !busy;
        ChkPs7.IsEnabled = !busy;
        ChkCmd.IsEnabled = !busy;
        ChkWt.IsEnabled = !busy;
        if (busy) RestoreBtn.IsEnabled = false;
    }

    private void AppendLog(string message)
    {
        var line = $"[{DateTime.Now:HH:mm:ss}] {message}";
        if (string.IsNullOrEmpty(LogTextBox.Text))
        {
            LogTextBox.Text = line;
        }
        else
        {
            LogTextBox.AppendText(Environment.NewLine + line);
        }
        LogTextBox.ScrollToEnd();
    }

    private static SolidColorBrush BrushFromHex(string hex) =>
        (SolidColorBrush)new BrushConverter().ConvertFromString(hex)!;
}
