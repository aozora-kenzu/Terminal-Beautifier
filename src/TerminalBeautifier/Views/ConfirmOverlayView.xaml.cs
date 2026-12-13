using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace TerminalBeautifier.Views;

/// <summary>
/// Overlay konfirmasi generik (pengganti MessageBox).
/// Sepenuhnya mandiri; MainWindow.ShowConfirm(...) mendelegasikan ke sini.
/// </summary>
public partial class ConfirmOverlayView : UserControl
{
    private Func<Task>? _pendingConfirmAction;

    public ConfirmOverlayView()
    {
        InitializeComponent();
    }

    /// <summary>Disuntik MainWindow untuk menampilkan error aksi konfirmasi di toast inline.</summary>
    public Action<string, bool> ShowToast { get; set; } = (_, _) => { };

    public void Show(string title, string message, string confirmLabel, bool isDanger, Func<Task> onConfirm)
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

        Visibility = Visibility.Visible;
    }

    public void Hide()
    {
        _pendingConfirmAction = null;
        Visibility = Visibility.Collapsed;
    }

    private void ConfirmCancelBtn_Click(object sender, RoutedEventArgs e) =>
        Hide();

    private async void ConfirmProceedBtn_Click(object sender, RoutedEventArgs e)
    {
        var action = _pendingConfirmAction;
        _pendingConfirmAction = null;
        Visibility = Visibility.Collapsed;
        if (action is not null)
        {
            try
            {
                await action();
            }
            catch (Exception ex)
            {
                ShowToast($"Action failed: {ex.Message}", true);
            }
        }
    }
}
