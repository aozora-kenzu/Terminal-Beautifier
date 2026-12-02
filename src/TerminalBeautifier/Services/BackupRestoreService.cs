using System.IO;
using System.Text;
using System.Text.Json;
using TerminalBeautifier.Models;

namespace TerminalBeautifier.Services;

public sealed class BackupRestoreService
{
    private static readonly UTF8Encoding Utf8NoBom = new(encoderShouldEmitUTF8Identifier: false);
    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true };

    private readonly ISystemFacade _system;
    private readonly PathResolver _paths;
    private readonly FontInstaller _fontInstaller;
    private readonly EnvironmentPathService _pathService;
    private readonly PowerShellConfigurator _psConfigurator;
    private readonly CmdConfigurator _cmdConfigurator;

    public BackupRestoreService(
        ISystemFacade system,
        PathResolver paths,
        FontInstaller fontInstaller,
        EnvironmentPathService pathService,
        PowerShellConfigurator psConfigurator,
        CmdConfigurator cmdConfigurator)
    {
        _system = system;
        _paths = paths;
        _fontInstaller = fontInstaller;
        _pathService = pathService;
        _psConfigurator = psConfigurator;
        _cmdConfigurator = cmdConfigurator;
    }

    public bool HasBackup() => File.Exists(_paths.BackupManifestPath);

    public BackupManifest? TryLoadManifest()
    {
        if (!File.Exists(_paths.BackupManifestPath)) return null;
        var json = File.ReadAllText(_paths.BackupManifestPath, Encoding.UTF8);
        return JsonSerializer.Deserialize<BackupManifest>(json);
    }

    public BackupManifest EnsureInitialBackup(Action<string> log) =>
        CreateOrRefreshBackup(overwriteExisting: false, log);

    public BackupManifest CreateOrRefreshBackup(bool overwriteExisting, Action<string> log)
    {
        var existing = TryLoadManifest();
        if (existing is not null)
        {
            if (!overwriteExisting)
            {
                log($"Initial backup already exists ({existing.CreatedAtIso}); preserving original snapshot.");
                return existing;
            }

            if (Directory.Exists(_paths.BackupDir))
            {
                Directory.Delete(_paths.BackupDir, recursive: true);
            }
            log("Previous backup cleared; creating a fresh snapshot of current configuration...");
        }

        Directory.CreateDirectory(_paths.BackupDir);
        var manifest = new BackupManifest
        {
            CreatedAtIso = DateTimeOffset.Now.ToString("yyyy-MM-dd HH:mm:ss zzz")
        };

        var candidateTargets = new List<(string Key, string? Path)>
        {
            ("starship.toml", _paths.StarshipConfigPath),
            ("ps5_profile.ps1", _paths.Ps5ProfilePath),
            ("ps7_profile.ps1", _paths.Ps7ProfilePath),
            ("clink_starship.lua", _paths.ClinkStarshipLuaPath),
            ("clink_eza.lua", _paths.ClinkEzaLuaPath),
            ("wt_settings.json", _paths.ResolveWindowsTerminalSettingsPath(allowCreateStoreDefault: false))
        };

        foreach (var (key, targetPath) in candidateTargets)
        {
            if (string.IsNullOrEmpty(targetPath)) continue;
            SnapshotFile(manifest, key, targetPath);
        }

        var autoRun = _system.GetHkcuString(CmdConfigurator.CommandProcessorSubKey, "AutoRun");
        manifest.HadAutoRunValue = autoRun is not null;
        manifest.OriginalAutoRunValue = autoRun;

        var psPolicy = _system.GetHkcuString(@"SOFTWARE\Microsoft\PowerShell\1\ShellIds\Microsoft.PowerShell", "ExecutionPolicy");
        manifest.HadPs5ExecutionPolicy = psPolicy is not null;
        manifest.OriginalPs5ExecutionPolicy = psPolicy;

        SaveManifest(manifest);
        log($"Backup created at {_paths.BackupDir}");
        return manifest;
    }

    public void EnsureFileSnapshotted(BackupManifest manifest, string key, string targetPath)
    {
        if (manifest.Files.Any(f => string.Equals(f.TargetPath, targetPath, StringComparison.OrdinalIgnoreCase)))
        {
            return;
        }
        SnapshotFile(manifest, key, targetPath);
        SaveManifest(manifest);
    }

    public void SaveManifest(BackupManifest manifest)
    {
        Directory.CreateDirectory(_paths.BackupDir);
        var json = JsonSerializer.Serialize(manifest, JsonOptions);
        File.WriteAllText(_paths.BackupManifestPath, json, Utf8NoBom);
    }

    public void Restore(Action<string> log)
    {
        var manifest = TryLoadManifest()
            ?? throw new InvalidOperationException("No backup snapshot found to restore.");

        foreach (var entry in manifest.Files)
        {
            if (entry.ExistedOriginally && !string.IsNullOrEmpty(entry.BackupFileName))
            {
                var backupFile = Path.Combine(_paths.BackupDir, entry.BackupFileName);
                if (File.Exists(backupFile))
                {
                    var dir = Path.GetDirectoryName(entry.TargetPath);
                    if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
                    File.Copy(backupFile, entry.TargetPath, overwrite: true);
                    log($"Restored: {entry.TargetPath}");
                }
            }
            else if (!entry.ExistedOriginally && File.Exists(entry.TargetPath))
            {
                File.Delete(entry.TargetPath);
                log($"Removed (created by app): {entry.TargetPath}");
            }
        }

        _cmdConfigurator.RestoreAutoRun(manifest);
        log("Restored CMD AutoRun registry value.");

        _psConfigurator.RestoreExecutionPolicy(manifest);

        if (manifest.AddedBinToUserPath)
        {
            _pathService.RemoveFromUserPath(_paths.BinDir);
            log("Removed app bin folder from User PATH.");
        }

        _fontInstaller.Uninstall(manifest, log);

        foreach (var dir in manifest.CreatedDirectories)
        {
            TryDeleteDirectory(dir, log);
        }
        TryDeleteDirectory(_paths.BinDir, log);
        TryDeleteDirectory(_paths.ClinkBinDir, log);

        // Clean up empty backup folders and empty data\ folder (never touch AppFolder)
        TryDeleteDirectory(_paths.BackupDir, _ => { });
        var machineBackupDir = Path.GetDirectoryName(_paths.BackupDir);
        DeleteDirectoryIfEmpty(machineBackupDir);
        DeleteDirectoryIfEmpty(_paths.BackupRootDir);

        if (!string.Equals(_paths.PortableDataRoot, _paths.AppRoot, StringComparison.OrdinalIgnoreCase))
        {
            DeleteDirectoryIfEmpty(_paths.PortableDataRoot);
        }

        DeleteDirectoryIfEmpty(_paths.AppRoot);

        log("Restore complete! Your terminal settings have been reverted to their original state.");
    }

    private void SnapshotFile(BackupManifest manifest, string key, string targetPath)
    {
        if (File.Exists(targetPath))
        {
            var backupPath = Path.Combine(_paths.BackupDir, key);
            File.Copy(targetPath, backupPath, overwrite: true);
            manifest.Files.Add(new FileBackupEntry
            {
                TargetPath = targetPath,
                ExistedOriginally = true,
                BackupFileName = key
            });
        }
        else
        {
            manifest.Files.Add(new FileBackupEntry
            {
                TargetPath = targetPath,
                ExistedOriginally = false
            });
        }
    }

    private static void DeleteDirectoryIfEmpty(string? dir)
    {
        if (string.IsNullOrEmpty(dir) || !Directory.Exists(dir)) return;
        try
        {
            if (!Directory.EnumerateFileSystemEntries(dir).Any())
            {
                Directory.Delete(dir, recursive: false);
            }
        }
        catch
        {
            // ignore cleanup errors
        }
    }

    private static void TryDeleteDirectory(string dir, Action<string> log)
    {
        if (!Directory.Exists(dir)) return;
        try
        {
            Directory.Delete(dir, recursive: true);
            log($"Removed folder: {dir}");
        }
        catch (IOException)
        {
            log($"Note: folder '{dir}' is in use and could not be completely removed.");
        }
        catch (UnauthorizedAccessException)
        {
            log($"Note: access denied while removing '{dir}'.");
        }
    }
}
