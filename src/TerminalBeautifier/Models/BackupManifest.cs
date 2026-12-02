namespace TerminalBeautifier.Models;

public sealed class FileBackupEntry
{
    public string TargetPath { get; set; } = string.Empty;
    public bool ExistedOriginally { get; set; }
    public string? BackupFileName { get; set; }
}

public sealed class InstalledFontEntry
{
    public string RegistryValueName { get; set; } = string.Empty;
    public string FilePath { get; set; } = string.Empty;
}

public sealed class BackupManifest
{
    public string CreatedAtIso { get; set; } = string.Empty;

    public List<FileBackupEntry> Files { get; set; } = [];

    public bool HadAutoRunValue { get; set; }
    public string? OriginalAutoRunValue { get; set; }

    public bool AddedBinToUserPath { get; set; }

    public bool HadPs5ExecutionPolicy { get; set; }
    public string? OriginalPs5ExecutionPolicy { get; set; }
    public bool ModifiedPs5ExecutionPolicy { get; set; }

    public List<InstalledFontEntry> InstalledFonts { get; set; } = [];
    public List<string> CreatedDirectories { get; set; } = [];
}
