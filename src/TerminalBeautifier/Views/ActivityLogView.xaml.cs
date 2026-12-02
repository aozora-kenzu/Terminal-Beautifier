using System.Windows.Controls;

namespace TerminalBeautifier.Views;

/// <summary>
/// Panel kanan bawah: activity log + progress bar.
/// Dipindah verbatim dari MainWindow.xaml (baris 431-479).
/// </summary>
public partial class ActivityLogView : UserControl
{
    public ActivityLogView()
    {
        InitializeComponent();
    }

    public void AppendLog(string message)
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

    public void SetLogText(string text) => LogTextBox.Text = text;

    /// <summary>Set progress 0-100 (dibatasi) + label persen.</summary>
    public void SetProgress(int percent)
    {
        ActionProgressBar.Value = Math.Clamp(percent, 0, 100);
        ProgressPercentText.Text = $"{ActionProgressBar.Value:0}%";
    }

    public void SetProgressLabel(string text) => ProgressPercentText.Text = text;

    public void Clear()
    {
        LogTextBox.Clear();
        ActionProgressBar.Value = 0;
        ProgressPercentText.Text = "0%";
    }
}
