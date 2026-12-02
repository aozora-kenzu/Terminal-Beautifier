using System.IO;
using System.Text.Json.Nodes;
using TerminalBeautifier.Models;
using TerminalBeautifier.Services;

namespace TerminalBeautifier;

internal static class SelfTestRunner
{
    public static int Run()
    {
        var sandboxRoot = Path.Combine(Path.GetTempPath(), $"TerminalBeautifier_SelfTest_{Guid.NewGuid():N}");
        try
        {
            Directory.CreateDirectory(sandboxRoot);
            var facade = new SandboxSystemFacade();
            var paths = new PathResolver(sandboxRoot);

            // Seed mock Windows Terminal settings.json with comments & trailing comma
            var wtDir = Path.Combine(paths.LocalAppData, "Packages", "Microsoft.WindowsTerminal_8wekyb3d8bbwe", "LocalState");
            Directory.CreateDirectory(wtDir);
            var wtSettingsPath = Path.Combine(wtDir, "settings.json");
            File.WriteAllText(wtSettingsPath, """
                {
                  // Existing user comment
                  "defaultProfile": "{61c54bbd-c2c6-5271-96e7-009a87ff44bf}",
                  "profiles": {
                    "defaults": {
                      "font": { "size": 11 },
                    },
                    "list": []
                  }
                }
                """);

            // Seed existing PS5 profile (Chocolatey)
            Directory.CreateDirectory(paths.Ps5Dir);
            File.WriteAllText(paths.Ps5ProfilePath, "# Chocolatey test line\nImport-Module choco\n");

            // Verify payload entries
            var extractor = new PayloadExtractor();
            var entries = extractor.ListEntries();
            foreach (var preset in StarshipPreset.Catalog)
            {
                if (!entries.Contains(preset.ZipEntryPath!, StringComparer.OrdinalIgnoreCase))
                {
                    throw new Exception($"Preset missing from payload: {preset.ZipEntryPath}");
                }
            }

            var orchestrator = new BeautifierOrchestrator(facade, paths);
            var progress = new Progress<ProgressReport>(_ => { });

            // 1. Apply full setup
            orchestrator.ApplyAsync(new InstallOptions
            {
                SelectedPresetId = "custom-default",
                InstallFont = true,
                ConfigurePs5 = true,
                ConfigurePs7 = true,
                ConfigureCmd = true,
                ConfigureWindowsTerminal = true
            }, progress).GetAwaiter().GetResult();

            if (!File.Exists(paths.StarshipConfigPath)) throw new Exception("starship.toml was not created.");
            if (!File.Exists(Path.Combine(paths.BinDir, "starship.exe"))) throw new Exception("starship.exe was not extracted.");
            if (!File.Exists(Path.Combine(paths.BinDir, "eza.exe"))) throw new Exception("eza.exe was not extracted.");
            if (!File.Exists(Path.Combine(paths.ClinkBinDir, "clink.bat"))) throw new Exception("clink.bat was not extracted.");
            if (!File.Exists(paths.ClinkStarshipLuaPath) || !File.Exists(paths.ClinkEzaLuaPath)) throw new Exception("Clink Lua scripts were not created.");
            if (!File.Exists(Path.Combine(paths.Ps5TerminalIconsDir, "Terminal-Icons.psd1"))) throw new Exception("Terminal-Icons for PS5 was not installed.");
            if (!File.Exists(Path.Combine(paths.Ps7TerminalIconsDir, "Terminal-Icons.psd1"))) throw new Exception("Terminal-Icons for PS7 was not installed.");

            var ps5Text = File.ReadAllText(paths.Ps5ProfilePath);
            if (!ps5Text.Contains("Import-Module choco", StringComparison.Ordinal) ||
                !ps5Text.Contains(PowerShellConfigurator.BlockStart, StringComparison.Ordinal))
            {
                throw new Exception("PS5 profile failed to preserve existing content or add managed block.");
            }

            var wtJson = JsonNode.Parse(File.ReadAllText(wtSettingsPath))!.AsObject();
            var defaults = wtJson["profiles"]!["defaults"]!.AsObject();
            if (defaults["colorScheme"]?.GetValue<string>() != "Dimidium") throw new Exception("colorScheme Dimidium was not set.");
            if (defaults["font"]!["face"]?.GetValue<string>() != "IoskeleyMono Nerd Font") throw new Exception("font.face was not set.");
            if (defaults["font"]!["size"]?.GetValue<int>() != 11) throw new Exception("Original font.size was lost.");

            // 2. Switch preset
            orchestrator.ApplyPresetOnlyAsync("tokyo-night", progress).GetAwaiter().GetResult();
            var tokyoText = File.ReadAllText(paths.StarshipConfigPath);
            if (!tokyoText.Contains("Tokyo Night", StringComparison.OrdinalIgnoreCase) && !tokyoText.Contains("#769ff0", StringComparison.OrdinalIgnoreCase))
            {
                throw new Exception("Tokyo Night preset was not applied.");
            }

            // 3. Restore
            orchestrator.RestoreAsync(progress).GetAwaiter().GetResult();
            if (File.Exists(paths.StarshipConfigPath)) throw new Exception("starship.toml should have been removed on restore.");
            if (File.Exists(paths.Ps7ProfilePath)) throw new Exception("PS7 profile should have been removed on restore.");
            if (!File.ReadAllText(paths.Ps5ProfilePath).Contains("Import-Module choco", StringComparison.Ordinal) ||
                File.ReadAllText(paths.Ps5ProfilePath).Contains(PowerShellConfigurator.BlockStart, StringComparison.Ordinal))
            {
                throw new Exception("PS5 profile did not revert to original state.");
            }
            if (facade.GetHkcuString(CmdConfigurator.CommandProcessorSubKey, "AutoRun") is not null)
            {
                throw new Exception("AutoRun registry entry was not removed on restore.");
            }

            Console.WriteLine("SELF-TEST PASSED");
            return 0;
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"SELF-TEST FAILED: {ex}");
            return 1;
        }
        finally
        {
            try
            {
                if (Directory.Exists(sandboxRoot)) Directory.Delete(sandboxRoot, recursive: true);
            }
            catch
            {
                // ignore cleanup failure
            }
        }
    }

    private sealed class SandboxSystemFacade : ISystemFacade
    {
        private readonly Dictionary<string, Dictionary<string, string>> _hkcu = new(StringComparer.OrdinalIgnoreCase);

        public string? GetHkcuString(string subKey, string valueName) =>
            _hkcu.TryGetValue(subKey, out var map) && map.TryGetValue(valueName, out var v) ? v : null;

        public void SetHkcuString(string subKey, string valueName, string value, bool expandString = false)
        {
            if (!_hkcu.TryGetValue(subKey, out var map))
            {
                map = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                _hkcu[subKey] = map;
            }
            map[valueName] = value;
        }

        public void DeleteHkcuValue(string subKey, string valueName)
        {
            if (_hkcu.TryGetValue(subKey, out var map))
            {
                map.Remove(valueName);
            }
        }

        public bool HkcuValueExists(string subKey, string valueName) =>
            GetHkcuString(subKey, valueName) is not null;

        public IReadOnlyDictionary<string, string> GetHkcuValues(string subKey) =>
            _hkcu.TryGetValue(subKey, out var map)
                ? new Dictionary<string, string>(map, StringComparer.OrdinalIgnoreCase)
                : new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        public IReadOnlyDictionary<string, string> GetHklmValues(string subKey) =>
            new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        public void RegisterFontResource(string fontFilePath) { }
        public void UnregisterFontResource(string fontFilePath) { }
        public void BroadcastFontChange() { }
        public void BroadcastEnvironmentChange() { }

        public string? FindExecutableOnPath(string exeName) =>
            string.Equals(exeName, "pwsh.exe", StringComparison.OrdinalIgnoreCase) ? @"C:\Mock\pwsh.exe" : null;

        public Task<CommandResult> RunProcessAsync(string fileName, string arguments, Action<string>? onOutputLine = null, CancellationToken cancellationToken = default) =>
            Task.FromResult(new CommandResult(0, string.Empty, string.Empty));
    }
}
