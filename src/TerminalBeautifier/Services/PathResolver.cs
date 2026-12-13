using System.IO;

namespace TerminalBeautifier.Services;

public sealed class PathResolver
{
    public const string DefaultTerminalIconsVersion = "0.11.0";

    public string UserProfile { get; }
    public string LocalAppData { get; }
    public string MyDocuments { get; }

    /// <summary>Local Windows runtime root (%LOCALAPPDATA%\TerminalBeautifier) for starship/eza/clink binaries.</summary>
    public string AppRoot { get; }
    public string BinDir { get; }
    public string ClinkBinDir { get; }
    public string CacheDir { get; }

    /// <summary>Directory containing TerminalBeautifier.exe.</summary>
    public string AppFolder { get; }

    /// <summary>Portable data root (&lt;AppFolder&gt;\data, or AppRoot fallback if AppFolder is read-only).</summary>
    public string PortableDataRoot { get; }
    public string MachineName { get; }
    public string BackupRootDir { get; }
    public string BackupDir { get; }
    public string BackupManifestPath { get; }
    public string CustomPresetsDir { get; }
    public string CustomPresetsIndexPath { get; }
    public string AppSettingsPath { get; }

    public string StarshipConfigPath { get; }
    public string ClinkProfileDir { get; }
    public string ClinkStarshipLuaPath { get; }
    public string ClinkEzaLuaPath { get; }

    public string Ps5Dir { get; }
    public string Ps5ProfilePath { get; }
    public string Ps5TerminalIconsDir { get; }

    public string Ps7Dir { get; }
    public string Ps7ProfilePath { get; }
    public string Ps7TerminalIconsDir { get; }

    public string UserFontsDir { get; }

    public PathResolver(
        string? sandboxRoot = null,
        string? customDocumentsDir = null,
        string? portableRootOverride = null,
        string? machineNameOverride = null)
    {
        if (!string.IsNullOrWhiteSpace(sandboxRoot))
        {
            UserProfile = Path.Combine(sandboxRoot, "UserProfile");
            LocalAppData = Path.Combine(sandboxRoot, "LocalAppData");
            MyDocuments = customDocumentsDir ?? Path.Combine(UserProfile, "Documents");
        }
        else
        {
            UserProfile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            LocalAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            MyDocuments = customDocumentsDir ?? Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
        }

        AppRoot = Path.Combine(LocalAppData, "TerminalBeautifier");
        BinDir = Path.Combine(AppRoot, "bin");
        ClinkBinDir = Path.Combine(AppRoot, "clink-bin");
        CacheDir = Path.Combine(AppRoot, "cache");

        if (!string.IsNullOrWhiteSpace(portableRootOverride))
        {
            AppFolder = portableRootOverride;
            PortableDataRoot = Path.Combine(AppFolder, "data");
        }
        else if (!string.IsNullOrWhiteSpace(sandboxRoot))
        {
            AppFolder = Path.Combine(sandboxRoot, "PortableApp");
            PortableDataRoot = Path.Combine(AppFolder, "data");
        }
        else
        {
            var exeDir = Path.GetDirectoryName(Environment.ProcessPath);
            if (string.IsNullOrWhiteSpace(exeDir))
            {
                exeDir = AppContext.BaseDirectory.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            }
            AppFolder = exeDir;
            PortableDataRoot = IsDirectoryWritable(AppFolder)
                ? Path.Combine(AppFolder, "data")
                : AppRoot;
        }

        MachineName = SanitizeFileName(
            !string.IsNullOrWhiteSpace(machineNameOverride) ? machineNameOverride : Environment.MachineName);

        BackupRootDir = Path.Combine(PortableDataRoot, "backup");
        BackupDir = Path.Combine(BackupRootDir, MachineName, "initial");
        BackupManifestPath = Path.Combine(BackupDir, "manifest.json");
        CustomPresetsDir = Path.Combine(PortableDataRoot, "custom-presets");
        CustomPresetsIndexPath = Path.Combine(CustomPresetsDir, "index.json");
        AppSettingsPath = Path.Combine(PortableDataRoot, "app-settings.json");

        StarshipConfigPath = Path.Combine(UserProfile, ".config", "starship.toml");
        ClinkProfileDir = Path.Combine(LocalAppData, "clink");
        ClinkStarshipLuaPath = Path.Combine(ClinkProfileDir, "starship.lua");
        ClinkEzaLuaPath = Path.Combine(ClinkProfileDir, "eza.lua");

        Ps5Dir = Path.Combine(MyDocuments, "WindowsPowerShell");
        Ps5ProfilePath = Path.Combine(Ps5Dir, "Microsoft.PowerShell_profile.ps1");
        Ps5TerminalIconsDir = GetPs5TerminalIconsDir(DefaultTerminalIconsVersion);

        Ps7Dir = Path.Combine(MyDocuments, "PowerShell");
        Ps7ProfilePath = Path.Combine(Ps7Dir, "Microsoft.PowerShell_profile.ps1");
        Ps7TerminalIconsDir = GetPs7TerminalIconsDir(DefaultTerminalIconsVersion);

        UserFontsDir = Path.Combine(LocalAppData, "Microsoft", "Windows", "Fonts");
    }

    public string GetPs5TerminalIconsDir(string version) =>
        Path.Combine(Ps5Dir, "Modules", "Terminal-Icons", string.IsNullOrWhiteSpace(version) ? DefaultTerminalIconsVersion : version);

    public string GetPs7TerminalIconsDir(string version) =>
        Path.Combine(Ps7Dir, "Modules", "Terminal-Icons", string.IsNullOrWhiteSpace(version) ? DefaultTerminalIconsVersion : version);

    public string? ResolveWindowsTerminalSettingsPath(bool allowCreateStoreDefault = false)
    {
        var storeLocalState = Path.Combine(LocalAppData, "Packages", "Microsoft.WindowsTerminal_8wekyb3d8bbwe", "LocalState");
        var storeSettings = Path.Combine(storeLocalState, "settings.json");

        var previewLocalState = Path.Combine(LocalAppData, "Packages", "Microsoft.WindowsTerminalPreview_8wekyb3d8bbwe", "LocalState");
        var previewSettings = Path.Combine(previewLocalState, "settings.json");

        var unpackagedSettings = Path.Combine(LocalAppData, "Microsoft", "Windows Terminal", "settings.json");

        if (File.Exists(storeSettings)) return storeSettings;
        if (File.Exists(previewSettings)) return previewSettings;
        if (File.Exists(unpackagedSettings)) return unpackagedSettings;

        var storePkgDir = Path.Combine(LocalAppData, "Packages", "Microsoft.WindowsTerminal_8wekyb3d8bbwe");
        if (Directory.Exists(storePkgDir) || allowCreateStoreDefault)
        {
            return storeSettings;
        }

        return null;
    }

    private static bool IsDirectoryWritable(string dir)
    {
        if (string.IsNullOrWhiteSpace(dir) || !Directory.Exists(dir)) return false;
        var probe = Path.Combine(dir, $".tb_write_probe_{Guid.NewGuid():N}.tmp");
        try
        {
            using (File.Create(probe)) { }
            return true;
        }
        catch
        {
            return false;
        }
        finally
        {
            try { if (File.Exists(probe)) File.Delete(probe); } catch { }
        }
    }

    private static string SanitizeFileName(string name)
    {
        if (string.IsNullOrWhiteSpace(name)) return "DEFAULT-PC";
        var invalid = Path.GetInvalidFileNameChars();
        var chars = name.Trim().Select(c => invalid.Contains(c) ? '_' : c).ToArray();
        var result = new string(chars);
        return string.IsNullOrWhiteSpace(result) ? "DEFAULT-PC" : result;
    }
}
