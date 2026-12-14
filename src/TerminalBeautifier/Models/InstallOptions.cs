namespace TerminalBeautifier.Models;

public sealed class InstallOptions
{
    public string SelectedPresetId { get; set; } = "custom-default";
    public string SelectedFontId { get; set; } = TerminalFontOption.DefaultId;
    public bool InstallFont { get; set; } = true;
    public bool ConfigurePs5 { get; set; } = true;
    public bool ConfigurePs7 { get; set; } = true;
    public bool ConfigureCmd { get; set; } = true;
    public bool ConfigureWindowsTerminal { get; set; } = true;
    public bool InstallPs7ViaWinget { get; set; }
    public bool InstallWindowsTerminalViaWinget { get; set; }
}
