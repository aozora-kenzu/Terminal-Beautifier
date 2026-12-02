using System.Windows;
using System.Windows.Controls;
using TerminalBeautifier.Models;

namespace TerminalBeautifier.Views;

/// <summary>
/// Header strip editorial + status pills + toast banner inline.
/// Dipindah verbatim dari MainWindow.xaml (header baris 142-165,
/// toast baris 168-195); Grid.Row asli 1/2 menjadi 0/1 di dalam kontrol.
/// </summary>
public partial class StatusHeaderView : UserControl
{
    public StatusHeaderView()
    {
        InitializeComponent();
    }

    /// <summary>
    /// Disuntik MainWindow sekali di konstruktor. Dipakai untuk warna pill
    /// (tema) dan font pill.
    /// </summary>
    public MainWindowContext Context { get; set; } = null!;

    public void RefreshStatus(EnvironmentStatus status, string backupDir)
    {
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
            toolTip: $"Backup location: {backupDir}");
    }

    /// <summary>Status statis untuk mode screenshot (--capture-screenshots).</summary>
    public void SetShowcasePills()
    {
        StatusPillsPanel.Children.Clear();
        AddStatusPill("Windows Terminal", true);
        AddStatusPill("PowerShell 5", true);
        AddStatusPill("PowerShell 7", true);
        AddStatusPill("CMD + Clink", true);
        AddStatusPill("IoskeleyMono Font", true);
        AddStatusPill("Backup Ready", true);
    }

    public void ShowToast(string message, bool isError = false)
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

    public void HideToast() => ToastBanner.Visibility = Visibility.Collapsed;

    private void DismissToastBtn_Click(object sender, RoutedEventArgs e) =>
        HideToast();

    private void AddStatusPill(string label, bool ok, bool neutralWhenFalse = false, string? toolTip = null)
    {
        string bg, border, dot, text;
        if (Context.IsDarkTheme)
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
            Background = UiHelpers.BrushFromHex(bg),
            BorderBrush = UiHelpers.BrushFromHex(border),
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
            Fill = UiHelpers.BrushFromHex(dot),
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(0, 0, 6, 0)
        });
        row.Children.Add(new TextBlock
        {
            Text = label,
            FontFamily = Context.AppFont,
            FontSize = 11,
            FontWeight = FontWeights.SemiBold,
            Foreground = UiHelpers.BrushFromHex(text),
            VerticalAlignment = VerticalAlignment.Center
        });

        pill.Child = row;
        StatusPillsPanel.Children.Add(pill);
    }
}
