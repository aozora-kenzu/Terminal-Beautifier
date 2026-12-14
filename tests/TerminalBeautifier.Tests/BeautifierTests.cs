using System.IO;
using System.Text;
using System.Text.Json.Nodes;
using TerminalBeautifier.Models;
using TerminalBeautifier.Services;
using Xunit;

namespace TerminalBeautifier.Tests;

public sealed class BeautifierTests : IDisposable
{
    private readonly string _sandboxRoot;

    public BeautifierTests()
    {
        _sandboxRoot = Path.Combine(Path.GetTempPath(), $"TerminalBeautifier_Tests_{Guid.NewGuid():N}");
        Directory.CreateDirectory(_sandboxRoot);
    }

    public void Dispose()
    {
        try
        {
            if (Directory.Exists(_sandboxRoot))
            {
                Directory.Delete(_sandboxRoot, recursive: true);
            }
        }
        catch
        {
            // ignore cleanup error
        }
    }

    [Fact]
    public void PayloadContainsAllExpectedAssetsAndUtf8NoBomPresets()
    {
        var extractor = new PayloadExtractor();
        var entries = extractor.ListEntries();

        Assert.Contains("bin/starship.exe", entries);
        Assert.Contains("bin/eza.exe", entries);
        Assert.Contains("clink/clink.bat", entries);
        Assert.Contains("clink/clink_x64.exe", entries);
        Assert.Contains("clink-scripts/starship.lua", entries);
        Assert.Contains("clink-scripts/eza.lua", entries);
        Assert.Contains("fonts/IoskeleyMonoNerdFont-Regular.ttf", entries);
        Assert.Contains("modules/Terminal-Icons/0.11.0/Terminal-Icons.psd1", entries);

        foreach (var preset in StarshipPreset.Catalog)
        {
            Assert.NotNull(preset.ZipEntryPath);
            Assert.Contains(preset.ZipEntryPath!, entries);
            var bytes = extractor.ReadEntryBytes(preset.ZipEntryPath!);
            Assert.True(bytes.Length > 20, $"Preset {preset.Id} kosong.");
            // Verify no UTF-8 BOM (EF BB BF)
            Assert.False(bytes.Length >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF,
                $"Preset {preset.Id} tidak boleh memiliki UTF-8 BOM.");
        }
    }

    [Fact]
    public void WindowsTerminalMergePreservesCommentsTrailingCommasAndFontSize()
    {
        var input = """
            {
              // Komentar pengguna
              "defaultProfile": "{61c54bbd-c2c6-5271-96e7-009a87ff44bf}",
              "profiles": {
                "defaults": {
                  "font": {
                    "size": 12,
                  },
                },
                "list": [
                  { "name": "Command Prompt" },
                ]
              },
              "schemes": []
            }
            """;

        var merged = WindowsTerminalConfigurator.MergeSettingsJson(input, setPowerShell7AsDefault: true);
        var root = JsonNode.Parse(merged)!.AsObject();

        Assert.Equal(WindowsTerminalConfigurator.PowerShell7Guid, root["defaultProfile"]!.GetValue<string>());
        var defaults = root["profiles"]!["defaults"]!.AsObject();
        Assert.Equal("Dimidium", defaults["colorScheme"]!.GetValue<string>());
        Assert.Equal("IoskeleyMono Nerd Font", defaults["font"]!["face"]!.GetValue<string>());
        Assert.Equal(12, defaults["font"]!["size"]!.GetValue<int>());
        Assert.Equal("\ue756", defaults["icon"]!.GetValue<string>());

        var schemes = root["schemes"]!.AsArray();
        Assert.Single(schemes);
        Assert.Equal("Dimidium", schemes[0]!["name"]!.GetValue<string>());

        // Calling MergeSettingsJson again must not duplicate Dimidium
        var mergedAgain = WindowsTerminalConfigurator.MergeSettingsJson(merged, setPowerShell7AsDefault: true);
        var rootAgain = JsonNode.Parse(mergedAgain)!.AsObject();
        Assert.Single(rootAgain["schemes"]!.AsArray());
    }

    [Fact]
    public void PowerShellMergePreservesChocolateyAndIsIdempotent()
    {
        var original = """
            # Chocolatey profile
            $ChocolateyProfile = "$env:ChocolateyInstall\helpers\chocolateyProfile.psm1"
            if (Test-Path($ChocolateyProfile)) {
              Import-Module "$ChocolateyProfile"
            }
            """;

        var first = PowerShellConfigurator.MergeProfileContent(original);
        Assert.Contains(PowerShellConfigurator.BlockStart, first);
        Assert.Contains("Import-Module \"$ChocolateyProfile\"", first);

        var second = PowerShellConfigurator.MergeProfileContent(first);
        Assert.Equal(first, second);
    }

    [Fact]
    public void PowerShellMergeDeduplicatesExistingUnmanagedStarshipLines()
    {
        var existingManual = """
            Invoke-Expression (&starship init powershell)
            Import-Module Terminal-Icons
            # Keep my custom alias
            Set-Alias g git
            """;

        var merged = PowerShellConfigurator.MergeProfileContent(existingManual);
        var count = merged.Split("Invoke-Expression (&starship init powershell)").Length - 1;
        Assert.Equal(1, count);
        Assert.Contains("Set-Alias g git", merged);
    }

    [Fact]
    public async Task FullApplySwitchPresetAndRestoreInCustomOneDriveDocumentsSandbox()
    {
        var oneDriveDocs = Path.Combine(_sandboxRoot, "UserProfile", "OneDrive", "Documents");
        var paths = new PathResolver(_sandboxRoot, oneDriveDocs);
        var facade = new FakeSystemFacade();
        facade.SetHkcuString("Environment", "Path", @"C:\Existing\Tool");
        facade.SetHkcuString(CmdConfigurator.CommandProcessorSubKey, "AutoRun", "echo Hello");

        // Seed existing WT settings.json and PS5 profile
        var wtDir = Path.Combine(paths.LocalAppData, "Packages", "Microsoft.WindowsTerminal_8wekyb3d8bbwe", "LocalState");
        Directory.CreateDirectory(wtDir);
        var wtPath = Path.Combine(wtDir, "settings.json");
        File.WriteAllText(wtPath, "{ \"profiles\": { \"defaults\": {} } }");

        Directory.CreateDirectory(paths.Ps5Dir);
        File.WriteAllText(paths.Ps5ProfilePath, "# Original PS5\n");

        var orchestrator = new BeautifierOrchestrator(facade, paths);
        var progress = new Progress<ProgressReport>(_ => { });

        // 1. Apply
        await orchestrator.ApplyAsync(new InstallOptions
        {
            SelectedPresetId = "custom-default",
            InstallFont = true,
            ConfigurePs5 = true,
            ConfigurePs7 = true,
            ConfigureCmd = true,
            ConfigureWindowsTerminal = true
        }, progress);

        Assert.True(File.Exists(paths.StarshipConfigPath));
        Assert.True(File.Exists(Path.Combine(paths.BinDir, "starship.exe")));
        Assert.True(File.Exists(Path.Combine(paths.BinDir, "eza.exe")));
        Assert.True(File.Exists(Path.Combine(paths.ClinkBinDir, "clink.bat")));
        Assert.True(File.Exists(paths.ClinkStarshipLuaPath));
        Assert.True(File.Exists(paths.ClinkEzaLuaPath));
        Assert.True(File.Exists(Path.Combine(paths.Ps5TerminalIconsDir, "Terminal-Icons.psd1")));
        Assert.True(File.Exists(Path.Combine(paths.Ps7TerminalIconsDir, "Terminal-Icons.psd1")));
        Assert.True(File.Exists(paths.BackupManifestPath));

        // Check OneDrive docs used for profiles
        Assert.StartsWith(oneDriveDocs, paths.Ps5ProfilePath);
        Assert.Contains("# Original PS5", File.ReadAllText(paths.Ps5ProfilePath));
        Assert.Contains(PowerShellConfigurator.BlockStart, File.ReadAllText(paths.Ps5ProfilePath));

        // Check User PATH & AutoRun chaining & Font registration
        var userPath = facade.GetHkcuString("Environment", "Path")!;
        Assert.Contains(@"C:\Existing\Tool", userPath);
        Assert.Contains(paths.BinDir, userPath);

        var autoRun = facade.GetHkcuString(CmdConfigurator.CommandProcessorSubKey, "AutoRun")!;
        Assert.StartsWith("echo Hello & ", autoRun);
        Assert.Contains("clink.bat", autoRun);

        Assert.Equal(4, facade.RegisteredFonts.Count);

        // 2. Switch Preset must NOT overwrite initial backup
        var originalBackupTimestamp = orchestrator.DetectStatus().BackupTimestamp;
        await orchestrator.ApplyPresetOnlyAsync("catppuccin-powerline", progress);
        Assert.Equal(originalBackupTimestamp, orchestrator.DetectStatus().BackupTimestamp);
        Assert.Contains("catppuccin", File.ReadAllText(paths.StarshipConfigPath), StringComparison.OrdinalIgnoreCase);

        // 3. Re-Apply with different preset also must NOT overwrite initial backup
        await orchestrator.ApplyAsync(new InstallOptions
        {
            SelectedPresetId = "pure-preset",
            InstallFont = true,
            ConfigurePs5 = true,
            ConfigurePs7 = true,
            ConfigureCmd = true,
            ConfigureWindowsTerminal = true
        }, progress);
        Assert.Equal(originalBackupTimestamp, orchestrator.DetectStatus().BackupTimestamp);

        // 4. Restore must bring everything back to pre-app state
        await orchestrator.RestoreAsync(progress);

        Assert.False(File.Exists(paths.StarshipConfigPath));
        Assert.False(File.Exists(paths.Ps7ProfilePath));
        Assert.False(File.Exists(paths.ClinkStarshipLuaPath));
        Assert.False(File.Exists(paths.ClinkEzaLuaPath));
        Assert.False(File.Exists(paths.BackupManifestPath));
        Assert.False(Directory.Exists(paths.BinDir));
        Assert.False(Directory.Exists(paths.ClinkBinDir));

        Assert.Equal("# Original PS5\n", File.ReadAllText(paths.Ps5ProfilePath));
        Assert.Equal("{ \"profiles\": { \"defaults\": {} } }", File.ReadAllText(wtPath));
        Assert.Equal(@"C:\Existing\Tool", facade.GetHkcuString("Environment", "Path"));
        Assert.Equal("echo Hello", facade.GetHkcuString(CmdConfigurator.CommandProcessorSubKey, "AutoRun"));
        Assert.Empty(facade.RegisteredFonts);
    }

    [Fact]
    public async Task ExistingFontAndExecutionPolicyBypassAreRespected()
    {
        var paths = new PathResolver(_sandboxRoot);
        var facade = new FakeSystemFacade();
        // Pre-install fonts in HKLM
        foreach (var (fileName, regName) in FontInstaller.CoreFonts)
        {
            facade.SetHklmFont(regName, fileName);
        }
        facade.SetHkcuString(@"SOFTWARE\Microsoft\PowerShell\1\ShellIds\Microsoft.PowerShell", "ExecutionPolicy", "Bypass");

        var orchestrator = new BeautifierOrchestrator(facade, paths);
        await orchestrator.ApplyAsync(new InstallOptions { SelectedPresetId = "jetpack" }, new Progress<ProgressReport>(_ => { }));

        // Should NOT install duplicate user fonts or downgrade Bypass
        Assert.Empty(facade.RegisteredFonts);
        Assert.Equal("Bypass", facade.GetHkcuString(@"SOFTWARE\Microsoft\PowerShell\1\ShellIds\Microsoft.PowerShell", "ExecutionPolicy"));
    }

    [Fact]
    public void GitHubUrlNormalizationHandlesBlobGistAndRawUrls()
    {
        var blobUrl = "https://github.com/starship/starship/blob/master/docs/public/presets/toml/tokyo-night.toml";
        Assert.Equal(
            "https://raw.githubusercontent.com/starship/starship/master/docs/public/presets/toml/tokyo-night.toml",
            CustomPresetService.NormalizeGitHubUrl(blobUrl));

        var gistUrl = "https://gist.github.com/someone/abcdef1234567890";
        Assert.Equal(
            "https://gist.github.com/someone/abcdef1234567890/raw",
            CustomPresetService.NormalizeGitHubUrl(gistUrl));

        var rawUrl = "https://raw.githubusercontent.com/user/repo/main/starship.toml";
        Assert.Equal(rawUrl, CustomPresetService.NormalizeGitHubUrl(rawUrl));

        Assert.Throws<ArgumentException>(() => CustomPresetService.NormalizeGitHubUrl("ftp://example.com/starship.toml"));
    }

    [Fact]
    public void AnsiPromptParserParsesTrueColor256AndStandardCodes()
    {
        var ansi = "\x1b[1;38;2;22;244;208mRahma\x1b[0m \x1b[48;5;21;97m ~/app \x1b[0m\n\x1b[32m❯ \x1b[0m";
        var lines = AnsiPromptParser.Parse(ansi);

        Assert.Equal(2, lines.Count);
        Assert.Equal("Rahma", lines[0][0].Text);
        Assert.Equal("#16F4D0", lines[0][0].ForegroundHex);
        Assert.True(lines[0][0].IsBold);

        Assert.Equal(" ~/app ", lines[0][2].Text);
        Assert.Equal("#DEE3E4", lines[0][2].ForegroundHex);
        Assert.Equal("#0000FF", lines[0][2].BackgroundHex);

        Assert.Equal("❯ ", lines[1][0].Text);
        Assert.Equal("#60B442", lines[1][0].ForegroundHex);
    }

    [Fact]
    public async Task CustomPresetImportApplyAndDeleteWorksInSandbox()
    {
        var paths = new PathResolver(_sandboxRoot);
        var facade = new FakeSystemFacade();
        var orchestrator = new BeautifierOrchestrator(facade, paths);

        var customToml = """
            add_newline = false
            [character]
            success_symbol = "[λ](bold green)"
            """;

        var imported = await orchestrator.ImportCustomPresetContentAsync(
            "My GitHub Lambda",
            customToml,
            "https://raw.githubusercontent.com/demo/repo/main/starship.toml");

        Assert.True(imported.IsCustom);
        Assert.Contains(orchestrator.GetAllPresets(), p => p.Id == imported.Id);

        // Render live ANSI preview using bundled starship.exe
        var preview = await orchestrator.RenderCustomPreviewAsync(imported);
        Assert.NotEmpty(preview);

        // Apply custom preset
        await orchestrator.ApplyPresetOnlyAsync(imported.Id, new Progress<ProgressReport>(_ => { }));
        Assert.Contains("[λ](bold green)", File.ReadAllText(paths.StarshipConfigPath));

        // Reject invalid TOML
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            orchestrator.ImportCustomPresetContentAsync("Broken", "format = [unclosed", "local"));

        // Delete custom preset
        orchestrator.DeleteCustomPreset(imported.Id);
        Assert.DoesNotContain(orchestrator.GetAllPresets(), p => p.Id == imported.Id);
    }

    [Fact]
    public async Task ManualBackupCreatesAndRefreshesSnapshot()
    {
        var paths = new PathResolver(_sandboxRoot);
        var facade = new FakeSystemFacade();
        Directory.CreateDirectory(Path.GetDirectoryName(paths.StarshipConfigPath)!);
        File.WriteAllText(paths.StarshipConfigPath, "# v1\n");

        var orchestrator = new BeautifierOrchestrator(facade, paths);
        var progress = new Progress<ProgressReport>(_ => { });

        await orchestrator.CreateManualBackupAsync(overwriteExisting: false, progress);
        Assert.True(orchestrator.DetectStatus().HasBackup);
        Assert.Equal("# v1\n", File.ReadAllText(Path.Combine(paths.BackupDir, "starship.toml")));

        // Modify file and refresh backup explicitly
        File.WriteAllText(paths.StarshipConfigPath, "# v2\n");
        await orchestrator.CreateManualBackupAsync(overwriteExisting: true, progress);
        Assert.Equal("# v2\n", File.ReadAllText(Path.Combine(paths.BackupDir, "starship.toml")));
    }

    [Fact]
    public async Task PortableDataLivesNextToAppWhileRuntimeStaysInLocalAppData()
    {
        var portableAppDir = Path.Combine(_sandboxRoot, "UsbStick", "TerminalBeautifier");
        Directory.CreateDirectory(portableAppDir);
        var sentinelExe = Path.Combine(portableAppDir, "TerminalBeautifier.exe");
        File.WriteAllText(sentinelExe, "dummy-exe");

        var paths = new PathResolver(
            _sandboxRoot,
            portableRootOverride: portableAppDir,
            machineNameOverride: "MY-LAPTOP");

        Assert.Equal(portableAppDir, paths.AppFolder);
        Assert.Equal(Path.Combine(portableAppDir, "data"), paths.PortableDataRoot);
        Assert.Equal(Path.Combine(portableAppDir, "data", "backup", "MY-LAPTOP", "initial"), paths.BackupDir);
        Assert.Equal(Path.Combine(portableAppDir, "data", "custom-presets"), paths.CustomPresetsDir);
        Assert.Equal(Path.Combine(portableAppDir, "data", "app-settings.json"), paths.AppSettingsPath);
        Assert.Equal(Path.Combine(_sandboxRoot, "LocalAppData", "TerminalBeautifier", "bin"), paths.BinDir);
        Assert.Equal(Path.Combine(_sandboxRoot, "LocalAppData", "TerminalBeautifier", "clink-bin"), paths.ClinkBinDir);

        var facade = new FakeSystemFacade();
        var orchestrator = new BeautifierOrchestrator(facade, paths);
        var progress = new Progress<ProgressReport>(_ => { });

        await orchestrator.ImportCustomPresetContentAsync("Test Portable", "add_newline = false\n", "local");
        await orchestrator.ApplyAsync(new InstallOptions { SelectedPresetId = "custom-test-portable" }, progress);

        Assert.True(File.Exists(paths.BackupManifestPath));
        Assert.True(File.Exists(Path.Combine(portableAppDir, "data", "custom-presets", "test-portable.toml")));
        Assert.True(File.Exists(Path.Combine(paths.BinDir, "starship.exe")));

        await orchestrator.RestoreAsync(progress);

        // Portable app dir & custom-presets MUST remain intact, while empty backup folder is cleaned
        Assert.True(File.Exists(sentinelExe));
        Assert.True(File.Exists(Path.Combine(portableAppDir, "data", "custom-presets", "test-portable.toml")));
        Assert.False(Directory.Exists(paths.BackupRootDir));
    }

    [Fact]
    public void AppSettingsPersistsThemePreferenceBesideExecutable()
    {
        var portableAppDir = Path.Combine(_sandboxRoot, "PortableSettings");
        Directory.CreateDirectory(portableAppDir);
        var paths = new PathResolver(_sandboxRoot, portableRootOverride: portableAppDir);
        var service = new AppSettingsService(paths);

        // Load before saving must return default true without creating file
        var initial = service.Load();
        Assert.True(initial.IsDarkTheme);
        Assert.False(File.Exists(paths.AppSettingsPath));

        service.Save(new AppSettings { IsDarkTheme = false });
        Assert.True(File.Exists(paths.AppSettingsPath));
        Assert.False(service.Load().IsDarkTheme);
    }

    [Fact]
    public void UpdateServiceParsesGitHubReleaseAndComparesSemVer()
    {
        var jsonNewer = """
            {
              "tag_name": "v1.2.0",
              "html_url": "https://github.com/aozora-kenzu/Terminal-Beautifier/releases/tag/v1.2.0",
              "assets": [
                {
                  "name": "checksums.txt",
                  "browser_download_url": "https://example.com/checksums.txt"
                },
                {
                  "name": "TerminalBeautifier.exe",
                  "browser_download_url": "https://example.com/TerminalBeautifier.exe"
                }
              ]
            }
            """;

        var newer = UpdateService.ParseLatestReleaseJson(jsonNewer, "1.0.0");
        Assert.True(newer.IsUpdateAvailable);
        Assert.Equal("1.2.0", newer.LatestVersion);
        Assert.Equal("https://example.com/TerminalBeautifier.exe", newer.DownloadUrl);
        Assert.Equal("TerminalBeautifier.exe", newer.AssetName);

        var same = UpdateService.ParseLatestReleaseJson(jsonNewer, "1.2.0");
        Assert.False(same.IsUpdateAvailable);
        Assert.Contains("latest version", same.StatusMessage, StringComparison.OrdinalIgnoreCase);

        Assert.True(UpdateService.CompareSemVer("1.2.0", "1.0.0") > 0);
        Assert.Equal(0, UpdateService.CompareSemVer("v1.0.0", "1.0.0"));
    }

    [Fact]
    public async Task AllBuiltInPresetsRenderLivePreviewWithoutErrorsAndJetpackIncludesDirectory()
    {
        var paths = new PathResolver(_sandboxRoot);
        var facade = new FakeSystemFacade();
        var orchestrator = new BeautifierOrchestrator(facade, paths);

        foreach (var preset in StarshipPreset.Catalog)
        {
            var lines = await orchestrator.RenderPresetPreviewAsync(preset);
            Assert.NotEmpty(lines);
            var fullText = string.Join("\n", lines.Select(l => string.Concat(l.Select(s => s.Text))));
            Assert.DoesNotContain("config error", fullText, StringComparison.OrdinalIgnoreCase);

            if (preset.Id == "jetpack")
            {
                Assert.Contains("preview-project", fullText, StringComparison.OrdinalIgnoreCase);
            }
        }
    }

    [Fact]
    public async Task CustomPresetValidationRejectsInvalidTomlEvenWhenStarshipExitsZero()
    {
        var paths = new PathResolver(_sandboxRoot);
        var facade = new FakeSystemFacade();
        var customService = new CustomPresetService(facade, paths, new PayloadExtractor());

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            customService.ValidateTomlWithStarshipAsync("format = [unclosed"));

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            customService.ValidateTomlWithStarshipAsync("[character\nsuccess_symbol = 'x'"));
    }

    [Fact]
    public void WindowsTerminalMergeClearsConflictingShellProfileOverridesWhilePreservingFontSize()
    {
        var input = """
            {
              "profiles": {
                "defaults": {},
                "list": [
                  {
                    "name": "PowerShell",
                    "colorScheme": "Campbell",
                    "font": { "face": "Cascadia Mono", "size": 11 }
                  },
                  {
                    "name": "Command Prompt",
                    "colorScheme": "One Half Dark",
                    "font": { "face": "Consolas" }
                  },
                  {
                    "name": "Ubuntu",
                    "colorScheme": "Tango Dark",
                    "font": { "face": "DejaVu Sans Mono", "size": 10 }
                  }
                ]
              },
              "schemes": []
            }
            """;

        var merged = WindowsTerminalConfigurator.MergeSettingsJson(input, setPowerShell7AsDefault: true);
        var root = JsonNode.Parse(merged)!.AsObject();
        var list = root["profiles"]!["list"]!.AsArray();

        var pwsh = list[0]!.AsObject();
        Assert.False(pwsh.ContainsKey("colorScheme"));
        Assert.False(pwsh["font"]!.AsObject().ContainsKey("face"));
        Assert.Equal(11, pwsh["font"]!["size"]!.GetValue<int>());

        var cmd = list[1]!.AsObject();
        Assert.False(cmd.ContainsKey("colorScheme"));
        Assert.False(cmd.ContainsKey("font"));

        var ubuntu = list[2]!.AsObject();
        Assert.Equal("Tango Dark", ubuntu["colorScheme"]!.GetValue<string>());
        Assert.Equal("DejaVu Sans Mono", ubuntu["font"]!["face"]!.GetValue<string>());
    }

    [Fact]
    public void AnsiPromptParserSupportsReverseVideoSgr()
    {
        var ansi = "\x1b[31;47;7mREV\x1b[27mNORM\x1b[0m";
        var lines = AnsiPromptParser.Parse(ansi);

        Assert.Single(lines);
        Assert.Equal("REV", lines[0][0].Text);
        Assert.Equal("#BAB7B6", lines[0][0].ForegroundHex);
        Assert.Equal("#CF494C", lines[0][0].BackgroundHex);

        Assert.Equal("NORM", lines[0][1].Text);
        Assert.Equal("#CF494C", lines[0][1].ForegroundHex);
        Assert.Equal("#BAB7B6", lines[0][1].BackgroundHex);
    }

    [Fact]
    public void TerminalFontOptionCatalogAndFallbackWork()
    {
        Assert.True(TerminalFontOption.Catalog.Count >= 6);
        Assert.True(TerminalFontOption.Catalog[0].IsBundled);
        Assert.Equal(TerminalFontOption.DefaultId, TerminalFontOption.GetById(null).Id);
        Assert.Equal(TerminalFontOption.DefaultId, TerminalFontOption.GetById("non-existent").Id);
        Assert.Equal("JetBrainsMono Nerd Font", TerminalFontOption.GetById("jetbrains-mono").FaceName);
    }

    [Fact]
    public async Task FontInstallerInstallsCachedOnDemandFontAndUninstallsCleanly()
    {
        var paths = new PathResolver(_sandboxRoot);
        var facade = new FakeSystemFacade();
        var installer = new FontInstaller(facade, paths, new PayloadExtractor());
        var font = TerminalFontOption.GetById("jetbrains-mono");

        var cacheDir = installer.GetFontCacheDir(font);
        Directory.CreateDirectory(cacheDir);
        foreach (var spec in font.CoreFiles)
        {
            File.WriteAllBytes(Path.Combine(cacheDir, spec.FileName), [0x00, 0x01, 0x00, 0x00]);
        }

        var manifest = new BackupManifest();
        await installer.InstallAsync(font, manifest, _ => { });

        Assert.True(installer.IsFontInstalled(font));
        Assert.Equal(font.CoreFiles.Count, manifest.InstalledFonts.Count);
        Assert.Equal(font.CoreFiles.Count, facade.RegisteredFonts.Count);

        installer.Uninstall(manifest, _ => { });
        Assert.False(installer.IsFontInstalled(font));
        Assert.Empty(facade.RegisteredFonts);
    }

    [Fact]
    public void WindowsTerminalMergeUsesCustomFontFaceNameWhenProvided()
    {
        var merged = WindowsTerminalConfigurator.MergeSettingsJson(null, setPowerShell7AsDefault: true, fontFaceName: "JetBrainsMono Nerd Font");
        var root = JsonNode.Parse(merged)!.AsObject();
        Assert.Equal("JetBrainsMono Nerd Font", root["profiles"]!["defaults"]!["font"]!["face"]!.GetValue<string>());
    }

    [Fact]
    public void AppSettingsPersistsSelectedFontIdAlongsideTheme()
    {
        var portableAppDir = Path.Combine(_sandboxRoot, "PortableFontSettings");
        Directory.CreateDirectory(portableAppDir);
        var paths = new PathResolver(_sandboxRoot, portableRootOverride: portableAppDir);
        var service = new AppSettingsService(paths);

        service.Save(new AppSettings { IsDarkTheme = false, SelectedFontId = "fira-code" });
        var loaded = service.Load();
        Assert.False(loaded.IsDarkTheme);
        Assert.Equal("fira-code", loaded.SelectedFontId);
    }

    [Fact]
    public async Task LivePreviewWarnsOnDeprecatedOrUnknownStarshipConfigKeys()
    {
        var paths = new PathResolver(_sandboxRoot);
        var facade = new FakeSystemFacade();
        var customService = new CustomPresetService(facade, paths, new PayloadExtractor());

        var legacyToml = """
            [prompt]
            add_newline = true
            [character]
            symbol = "$"
            """;

        var lines = await customService.RenderLivePreviewFromContentAsync(legacyToml);
        var allText = string.Join("\n", lines.Select(l => string.Concat(l.Select(s => s.Text))));
        Assert.Contains("deprecated/unknown Starship config key", allText, StringComparison.OrdinalIgnoreCase);

        var validLines = await customService.RenderLivePreviewFromContentAsync("add_newline = false\n[character]\nsuccess_symbol = \"[❯](green)\"\n");
        var validText = string.Join("\n", validLines.Select(l => string.Concat(l.Select(s => s.Text))));
        Assert.DoesNotContain("deprecated/unknown", validText, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task CustomPresetCanBeEditedWhileBuiltInPresetIsRejected()
    {
        var paths = new PathResolver(_sandboxRoot);
        var facade = new FakeSystemFacade();
        var orchestrator = new BeautifierOrchestrator(facade, paths);

        var imported = await orchestrator.ImportCustomPresetContentAsync(
            "Editable Preset",
            "add_newline = false\n[character]\nsuccess_symbol = \"[>](green)\"\n",
            "Pasted TOML");

        var updated = await orchestrator.UpdateCustomPresetAsync(
            imported.Id,
            "Edited Preset",
            "add_newline = false\n[character]\nsuccess_symbol = \"[λ](cyan)\"\n");

        Assert.Equal("Edited Preset", updated.DisplayName);
        Assert.Contains("[λ](cyan)", File.ReadAllText(updated.CustomTomlPath!));
        Assert.Contains(orchestrator.GetAllPresets(), p => p.Id == imported.Id && p.DisplayName == "Edited Preset");

        // Invalid TOML edit must fail without overwriting existing content
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            orchestrator.UpdateCustomPresetAsync(imported.Id, "Edited Preset", "format = [unclosed"));
        Assert.Contains("[λ](cyan)", File.ReadAllText(updated.CustomTomlPath!));

        // Built-in presets cannot be edited
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            orchestrator.UpdateCustomPresetAsync("tokyo-night", "Hacked", "add_newline = false\n"));
    }

    [Fact]
    public void UpdateServiceBuildsValidPortableRestartScript()
    {
        var script = UpdateService.BuildUpdaterScript(
            4242,
            @"D:\Apps\TerminalBeautifier.exe",
            @"D:\Apps\TerminalBeautifier.exe.update.tmp");

        Assert.Contains("TARGET_PID=4242", script);
        Assert.Contains("tasklist /FI", script);
        Assert.Contains("move /Y \"%NEW_EXE%\" \"%OLD_EXE%\"", script);
        Assert.Contains("start \"\" \"%OLD_EXE%\"", script);
        Assert.Contains("del \"%~f0\"", script);
    }

    private sealed class FakeSystemFacade : ISystemFacade
    {
        private readonly Dictionary<string, Dictionary<string, string>> _hkcu = new(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, string> _hklmFonts = new(StringComparer.OrdinalIgnoreCase);

        public HashSet<string> RegisteredFonts { get; } = new(StringComparer.OrdinalIgnoreCase);

        public void SetHklmFont(string name, string value) => _hklmFonts[name] = value;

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
            subKey.EndsWith("Fonts", StringComparison.OrdinalIgnoreCase)
                ? new Dictionary<string, string>(_hklmFonts, StringComparer.OrdinalIgnoreCase)
                : new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        public void RegisterFontResource(string fontFilePath) => RegisteredFonts.Add(fontFilePath);
        public void UnregisterFontResource(string fontFilePath) => RegisteredFonts.Remove(fontFilePath);
        public void BroadcastFontChange() { }
        public void BroadcastEnvironmentChange() { }

        public string? FindExecutableOnPath(string exeName) =>
            string.Equals(exeName, "pwsh.exe", StringComparison.OrdinalIgnoreCase) ? @"C:\Mock\pwsh.exe" : null;

        public Task<CommandResult> RunProcessAsync(string fileName, string arguments, Action<string>? onOutputLine = null, CancellationToken cancellationToken = default) =>
            Task.FromResult(new CommandResult(0, string.Empty, string.Empty));
    }
}
