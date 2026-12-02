namespace TerminalBeautifier.Models;

public sealed class EnvironmentStatus
{
    public bool HasWindowsTerminal { get; set; }
    public string? WindowsTerminalSettingsPath { get; set; }

    public bool HasPowerShell5 { get; set; }
    public bool HasPowerShell7 { get; set; }
    public string? PwshPath { get; set; }

    public bool HasClinkConfigured { get; set; }
    public bool HasStarshipInstalled { get; set; }
    public bool HasEzaInstalled { get; set; }
    public bool HasFontInstalled { get; set; }
    public bool HasWinget { get; set; }

    public bool HasBackup { get; set; }
    public string? BackupTimestamp { get; set; }
}

public sealed record ProgressReport(int Percent, string Message, bool IsError = false);
