using System.Windows;
using System.Windows.Controls;
using TerminalBeautifier.Models;

namespace TerminalBeautifier.Views;

/// <summary>
/// Panel kiri: daftar preset Starship + preview terminal Dimidium.
/// Dipindah verbatim dari MainWindow.xaml (baris 206-377).
/// </summary>
public partial class PresetPanelView : UserControl
{
    private readonly Dictionary<string, IReadOnlyList<IReadOnlyList<PreviewSegment>>> _livePreviewCache =
        new(StringComparer.OrdinalIgnoreCase);

    public PresetPanelView()
    {
        InitializeComponent();
    }

    /// <summary>
    /// Disuntik MainWindow sekali di konstruktor. Dipakai untuk render
    /// preview custom dan font preview.
    /// </summary>
    public MainWindowContext Context { get; set; } = null!;

    /// <summary>Diminta saat tombol "+ Import" diklik.</summary>
    public event EventHandler? ImportRequested;

    /// <summary>Diminta saat tombol "Edit" diklik (hanya preset custom).</summary>
    public event EventHandler<StarshipPreset>? EditRequested;

    /// <summary>Diminta saat tombol "Delete" diklik (hanya preset custom).</summary>
    public event EventHandler<StarshipPreset>? DeleteRequested;

    public StarshipPreset? SelectedPreset => PresetListBox.SelectedItem as StarshipPreset;

    public void SelectIndex(int index) => PresetListBox.SelectedIndex = index;

    public void ReloadPresets(string? selectId = null)
    {
        _livePreviewCache.Clear();
        var all = Context.Orchestrator.GetAllPresets();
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

    public void SetBusy(bool busy)
    {
        PresetListBox.IsEnabled = !busy;
        ImportPresetBtn.IsEnabled = !busy;
        EditPresetBtn.IsEnabled = !busy;
        DeletePresetBtn.IsEnabled = !busy;
    }

    private async void PresetListBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (PresetListBox.SelectedItem is not StarshipPreset preset)
        {
            EditPresetBtn.Visibility = Visibility.Collapsed;
            DeletePresetBtn.Visibility = Visibility.Collapsed;
            return;
        }

        EditPresetBtn.Visibility = preset.IsCustom ? Visibility.Visible : Visibility.Collapsed;
        DeletePresetBtn.Visibility = preset.IsCustom ? Visibility.Visible : Visibility.Collapsed;

        if (_livePreviewCache.TryGetValue(preset.Id, out var cachedLines))
        {
            RenderPresetPreview(preset, cachedLines);
            return;
        }

        RenderPresetPreview(preset, preset.PreviewLines);

        if (!Context.ScreenshotMode)
        {
            var liveLines = await Context.Orchestrator.RenderPresetPreviewAsync(preset);
            _livePreviewCache[preset.Id] = liveLines;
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
                    FontFamily = Context.PreviewFont,
                    FontSize = 11.5,
                    Foreground = UiHelpers.BrushFromHex(seg.ForegroundHex),
                    FontWeight = seg.IsBold ? FontWeights.Bold : FontWeights.Normal
                };

                if (!string.IsNullOrEmpty(seg.BackgroundHex))
                {
                    linePanel.Children.Add(new Border
                    {
                        Background = UiHelpers.BrushFromHex(seg.BackgroundHex),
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

    private void ImportPresetBtn_Click(object sender, RoutedEventArgs e) =>
        ImportRequested?.Invoke(this, EventArgs.Empty);

    private void EditPresetBtn_Click(object sender, RoutedEventArgs e)
    {
        if (PresetListBox.SelectedItem is not StarshipPreset preset || !preset.IsCustom)
        {
            return;
        }

        EditRequested?.Invoke(this, preset);
    }

    private void DeletePresetBtn_Click(object sender, RoutedEventArgs e)
    {
        if (PresetListBox.SelectedItem is not StarshipPreset preset || !preset.IsCustom)
        {
            return;
        }

        DeleteRequested?.Invoke(this, preset);
    }
}
