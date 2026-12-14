using System.IO;
using System.Text;
using TerminalBeautifier.Models;

namespace TerminalBeautifier.Services;

public sealed class BeautifierOrchestrator
{
    private static readonly UTF8Encoding Utf8NoBom = new(encoderShouldEmitUTF8Identifier: false);

    private readonly ISystemFacade _system;
    private readonly PathResolver _paths;
    private readonly PayloadExtractor _payload;
    private readonly FontInstaller _fontInstaller;
    private readonly EnvironmentPathService _pathService;
    private readonly PowerShellConfigurator _psConfigurator;
    private readonly CmdConfigurator _cmdConfigurator;
    private readonly WindowsTerminalConfigurator _wtConfigurator;
    private readonly WingetService _winget;
    private readonly BackupRestoreService _backupRestore;
    private readonly CustomPresetService _customPresets;

    public BeautifierOrchestrator(ISystemFacade system, PathResolver paths)
    {
        _system = system;
        _paths = paths;
        _payload = new PayloadExtractor();
        _fontInstaller = new FontInstaller(system, paths, _payload);
        _pathService = new EnvironmentPathService(system);
        _psConfigurator = new PowerShellConfigurator(system, paths, _payload);
        _cmdConfigurator = new CmdConfigurator(system, paths, _payload);
        _wtConfigurator = new WindowsTerminalConfigurator(paths);
        _winget = new WingetService(system);
        _backupRestore = new BackupRestoreService(
            system,
            paths,
            _fontInstaller,
            _pathService,
            _psConfigurator,
            _cmdConfigurator);
        _customPresets = new CustomPresetService(system, paths, _payload);
    }

    public IReadOnlyList<StarshipPreset> GetAllPresets()
    {
        var availableEntries = GetAvailablePayloadEntries();
        var builtIn = availableEntries is null
            ? StarshipPreset.Catalog
            : StarshipPreset.Catalog
                .Where(p => string.IsNullOrEmpty(p.ZipEntryPath) || availableEntries.Contains(p.ZipEntryPath))
                .ToList();

        if (builtIn.Count == 0)
        {
            builtIn = StarshipPreset.Catalog;
        }

        return [.. builtIn, .. _customPresets.LoadCustomPresets()];
    }

    public StarshipPreset ResolvePresetById(string? presetId)
    {
        var all = GetAllPresets();
        return all.FirstOrDefault(p => string.Equals(p.Id, presetId, StringComparison.OrdinalIgnoreCase))
            ?? all[0];
    }

    private HashSet<string>? GetAvailablePayloadEntries()
    {
        try
        {
            return new HashSet<string>(_payload.ListEntries(), StringComparer.OrdinalIgnoreCase);
        }
        catch
        {
            return null;
        }
    }

    public Task<StarshipPreset> ImportCustomPresetFromUrlAsync(
        string? displayName,
        string url,
        CancellationToken cancellationToken = default) =>
        _customPresets.ImportFromUrlAsync(displayName, url, cancellationToken);

    public Task<StarshipPreset> ImportCustomPresetFromFileAsync(
        string? displayName,
        string filePath,
        CancellationToken cancellationToken = default) =>
        _customPresets.ImportFromFileAsync(displayName, filePath, cancellationToken);

    public Task<StarshipPreset> ImportCustomPresetContentAsync(
        string displayName,
        string tomlContent,
        string sourceLabel,
        CancellationToken cancellationToken = default) =>
        _customPresets.ImportTomlContentAsync(displayName, tomlContent, sourceLabel, cancellationToken);

    public void DeleteCustomPreset(string presetId) =>
        _customPresets.DeleteCustomPreset(presetId);

    public Task<IReadOnlyList<IReadOnlyList<PreviewSegment>>> RenderCustomPreviewAsync(
        StarshipPreset preset,
        CancellationToken cancellationToken = default)
    {
        if (!preset.IsCustom || string.IsNullOrEmpty(preset.CustomTomlPath))
        {
            return Task.FromResult(preset.PreviewLines);
        }
        return _customPresets.RenderLivePreviewAsync(preset.CustomTomlPath, cancellationToken);
    }

    public EnvironmentStatus DetectStatus()
    {
        var wtPath = _paths.ResolveWindowsTerminalSettingsPath(allowCreateStoreDefault: false);
        var wtExe = _system.FindExecutableOnPath("wt.exe");
        var pwshExe = _system.FindExecutableOnPath("pwsh.exe");
        var ps5Exe = _system.FindExecutableOnPath("powershell.exe") ??
                     Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System), @"WindowsPowerShell\v1.0\powershell.exe");

        var starshipPath = _system.FindExecutableOnPath("starship.exe") ??
                           (File.Exists(Path.Combine(_paths.BinDir, "starship.exe")) ? Path.Combine(_paths.BinDir, "starship.exe") : null);
        var ezaPath = _system.FindExecutableOnPath("eza.exe") ??
                      (File.Exists(Path.Combine(_paths.BinDir, "eza.exe")) ? Path.Combine(_paths.BinDir, "eza.exe") : null);

        var manifest = _backupRestore.TryLoadManifest();

        return new EnvironmentStatus
        {
            HasWindowsTerminal = wtPath is not null || wtExe is not null,
            WindowsTerminalSettingsPath = wtPath,
            HasPowerShell5 = File.Exists(ps5Exe) || _system.FindExecutableOnPath("powershell.exe") is not null,
            HasPowerShell7 = pwshExe is not null,
            PwshPath = pwshExe,
            HasClinkConfigured = _cmdConfigurator.IsClinkAlreadyActive(),
            HasStarshipInstalled = starshipPath is not null,
            HasEzaInstalled = ezaPath is not null,
            HasFontInstalled = _fontInstaller.IsFontAlreadyInstalled(),
            HasWinget = _winget.IsWingetAvailable(),
            HasBackup = manifest is not null,
            BackupTimestamp = manifest?.CreatedAtIso
        };
    }

    public Task ApplyAsync(
        InstallOptions options,
        IProgress<ProgressReport> progress,
        CancellationToken cancellationToken = default)
    {
        // Jalankan seluruh operasi I/O berat di background thread agar UI WPF tetap responsif
        return Task.Run(async () =>
        {
            void Log(int pct, string msg) => progress.Report(new ProgressReport(pct, msg));

            Log(5, "Creating initial backup snapshot...");
            var manifest = _backupRestore.EnsureInitialBackup(msg => Log(8, msg));

            // Pastikan manifest selalu disimpan meski terjadi error di tengah jalan
            // supaya perubahan parsial (font, PATH, ExecutionPolicy, folder) tetap bisa di-Restore.
            try
            {
                if (options.InstallPs7ViaWinget && _system.FindExecutableOnPath("pwsh.exe") is null)
                {
                    Log(12, "Installing PowerShell 7 via winget...");
                    await _winget.InstallPackageAsync("Microsoft.PowerShell", "PowerShell 7", msg => Log(15, msg), cancellationToken)
                        .ConfigureAwait(false);
                }

                if (options.InstallWindowsTerminalViaWinget && _paths.ResolveWindowsTerminalSettingsPath(false) is null)
                {
                    Log(18, "Installing Windows Terminal via winget...");
                    await _winget.InstallPackageAsync("Microsoft.WindowsTerminal", "Windows Terminal", msg => Log(20, msg), cancellationToken)
                        .ConfigureAwait(false);
                    var wtSettingsNow = _paths.ResolveWindowsTerminalSettingsPath(false);
                    if (!string.IsNullOrEmpty(wtSettingsNow))
                    {
                        _backupRestore.EnsureFileSnapshotted(manifest, "wt_settings.json", wtSettingsNow);
                    }
                }

                cancellationToken.ThrowIfCancellationRequested();

                Log(25, "Preparing starship & eza binaries...");
                EnsureCliBinaries(manifest, msg => Log(32, msg));

                if (options.InstallFont)
                {
                    Log(40, "Checking and installing IoskeleyMono Nerd Font...");
                    _fontInstaller.Install(manifest, msg => Log(46, msg));
                }

                var chosenPreset = ResolvePresetById(options.SelectedPresetId);
                Log(52, $"Applying Starship preset '{chosenPreset.DisplayName}'...");
                WriteStarshipPreset(chosenPreset, msg => Log(56, msg));

                if (options.ConfigurePs5 || options.ConfigurePs7)
                {
                    Log(62, "Configuring PowerShell (Starship + Terminal-Icons + eza)...");
                    var ps7Available = _system.FindExecutableOnPath("pwsh.exe") is not null;
                    _psConfigurator.Configure(options.ConfigurePs5, options.ConfigurePs7, ps7Available, manifest, msg => Log(70, msg));
                }

                if (options.ConfigureCmd)
                {
                    Log(76, "Configuring CMD (Clink + Starship + eza)...");
                    _cmdConfigurator.Configure(manifest, msg => Log(82, msg));
                }

                if (options.ConfigureWindowsTerminal)
                {
                    Log(88, "Configuring Windows Terminal (Dimidium + IoskeleyMono Nerd Font)...");
                    var ps7Available = _system.FindExecutableOnPath("pwsh.exe") is not null;
                    _wtConfigurator.Configure(ps7Available, msg => Log(94, msg));
                }

                Log(100, "Done! Open a new terminal tab to see the updated setup.");
            }
            finally
            {
                _backupRestore.SaveManifest(manifest);
            }
        }, cancellationToken);
    }

    public Task ApplyPresetOnlyAsync(string presetId, IProgress<ProgressReport> progress)
    {
        return Task.Run(() =>
        {
            void Log(int pct, string msg) => progress.Report(new ProgressReport(pct, msg));

            Log(15, "Ensuring initial backup exists...");
            var manifest = _backupRestore.EnsureInitialBackup(msg => Log(25, msg));
            try
            {
                _backupRestore.EnsureFileSnapshotted(manifest, "starship.toml", _paths.StarshipConfigPath);

                if (_system.FindExecutableOnPath("starship.exe") is null &&
                    !File.Exists(Path.Combine(_paths.BinDir, "starship.exe")))
                {
                    Log(45, "Extracting starship.exe and adding to User PATH...");
                    EnsureCliBinaries(manifest, msg => Log(60, msg));
                }

                var preset = ResolvePresetById(presetId);
                Log(75, $"Applying preset '{preset.DisplayName}'...");
                WriteStarshipPreset(preset, msg => Log(90, msg));

                Log(100, $"Starship preset switched to '{preset.DisplayName}'.");
            }
            finally
            {
                _backupRestore.SaveManifest(manifest);
            }
        });
    }

    public Task CreateManualBackupAsync(bool overwriteExisting, IProgress<ProgressReport> progress)
    {
        return Task.Run(() =>
        {
            void Log(int pct, string msg) => progress.Report(new ProgressReport(pct, msg));
            Log(20, overwriteExisting ? "Refreshing backup snapshot..." : "Creating backup snapshot of current settings...");
            _backupRestore.CreateOrRefreshBackup(overwriteExisting, msg => Log(75, msg));
            Log(100, "Backup saved successfully.");
        });
    }

    public Task RestoreAsync(IProgress<ProgressReport> progress)
    {
        return Task.Run(() =>
        {
            void Log(int pct, string msg) => progress.Report(new ProgressReport(pct, msg));
            Log(10, "Starting restore to original state...");
            _backupRestore.Restore(msg => Log(65, msg));
            Log(100, "Restore complete! Close and reopen your terminal.");
        });
    }

    private void EnsureCliBinaries(BackupManifest manifest, Action<string> log)
    {
        var starshipExists = _system.FindExecutableOnPath("starship.exe") is not null;
        var ezaExists = _system.FindExecutableOnPath("eza.exe") is not null;

        var binDirExisted = Directory.Exists(_paths.BinDir);
        Directory.CreateDirectory(_paths.BinDir);
        if (!binDirExisted && !manifest.CreatedDirectories.Contains(_paths.BinDir, StringComparer.OrdinalIgnoreCase))
        {
            manifest.CreatedDirectories.Add(_paths.BinDir);
        }

        var localStarship = Path.Combine(_paths.BinDir, "starship.exe");
        var localEza = Path.Combine(_paths.BinDir, "eza.exe");

        var extracted = false;
        if (!starshipExists && !File.Exists(localStarship))
        {
            File.WriteAllBytes(localStarship, _payload.ReadEntryBytes("bin/starship.exe"));
            extracted = true;
            log($"Extracted starship.exe to {_paths.BinDir}");
        }
        else if (starshipExists)
        {
            log("starship.exe is already available on PATH.");
        }

        if (!ezaExists && !File.Exists(localEza))
        {
            File.WriteAllBytes(localEza, _payload.ReadEntryBytes("bin/eza.exe"));
            extracted = true;
            log($"Extracted eza.exe to {_paths.BinDir}");
        }
        else if (ezaExists)
        {
            log("eza.exe is already available on PATH.");
        }

        if (extracted || File.Exists(localStarship) || File.Exists(localEza))
        {
            if (_pathService.EnsureUserPathContains(_paths.BinDir))
            {
                manifest.AddedBinToUserPath = true;
                log($"Added {_paths.BinDir} to User PATH.");
            }
        }
    }

    private void WriteStarshipPreset(StarshipPreset preset, Action<string> log)
    {
        string tomlContent;
        if (preset.IsCustom && !string.IsNullOrEmpty(preset.CustomTomlPath) && File.Exists(preset.CustomTomlPath))
        {
            tomlContent = File.ReadAllText(preset.CustomTomlPath, Encoding.UTF8);
        }
        else
        {
            var entryPath = preset.ZipEntryPath ?? ResolvePresetById(null).ZipEntryPath!;
            tomlContent = _payload.ReadEntryUtf8(entryPath);
        }

        var configDir = Path.GetDirectoryName(_paths.StarshipConfigPath);
        if (!string.IsNullOrEmpty(configDir))
        {
            Directory.CreateDirectory(configDir);
        }

        File.WriteAllText(_paths.StarshipConfigPath, tomlContent, Utf8NoBom);
        log($"Starship config written to {_paths.StarshipConfigPath} (Preset: {preset.DisplayName}).");
    }
}
