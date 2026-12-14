using System.IO;
using System.Text.Json;
using System.Text.Json.Nodes;
using TerminalBeautifier.Models;
using TerminalBeautifier.Services;
using Xunit;

namespace TerminalBeautifier.Tests;

/// <summary>
/// Failure-case tests for the pure, deterministic parts of the app:
/// settings merging, preset URL handling, update checks, profile merging
/// and ANSI parsing. None of these need the embedded payload, the UI,
/// local files on a specific PC, or the network, so they run in CI
/// exactly as they run locally.
/// </summary>
public sealed class FailureCaseTests
{
    // ------------------------------------------------------------------
    // WindowsTerminalConfigurator.MergeSettingsJson
    // ------------------------------------------------------------------

    [Fact]
    public void MergeSettingsJsonRejectsMalformedJson()
    {
        Assert.ThrowsAny<JsonException>(() =>
            WindowsTerminalConfigurator.MergeSettingsJson("{ not valid json", setPowerShell7AsDefault: true));
    }

    [Fact]
    public void MergeSettingsJsonRejectsTruncatedJson()
    {
        Assert.ThrowsAny<JsonException>(() =>
            WindowsTerminalConfigurator.MergeSettingsJson("{\"profiles\": {", setPowerShell7AsDefault: false));
    }

    [Fact]
    public void MergeSettingsJsonRecoversFromNonObjectRoot()
    {
        // A JSON array is valid JSON but not a settings object: the merge
        // must not crash, it starts from an empty settings object instead.
        var merged = WindowsTerminalConfigurator.MergeSettingsJson("[]", setPowerShell7AsDefault: true);
        var root = JsonNode.Parse(merged)!.AsObject();

        Assert.Equal(WindowsTerminalConfigurator.PowerShell7Guid, root["defaultProfile"]!.GetValue<string>());
        Assert.Equal("Dimidium", root["profiles"]!["defaults"]!["colorScheme"]!.GetValue<string>());
        Assert.Single(root["schemes"]!.AsArray());
    }

    [Fact]
    public void MergeSettingsJsonCreatesDefaultsFromEmptyInput()
    {
        foreach (var input in new string?[] { null, "", "   " })
        {
            var merged = WindowsTerminalConfigurator.MergeSettingsJson(input, setPowerShell7AsDefault: true);
            var root = JsonNode.Parse(merged)!.AsObject();

            Assert.Equal("https://aka.ms/terminal-documentation", root["$help"]!.GetValue<string>());
            Assert.Equal("Dimidium", root["profiles"]!["defaults"]!["colorScheme"]!.GetValue<string>());
            Assert.Equal("IoskeleyMono Nerd Font", root["profiles"]!["defaults"]!["font"]!["face"]!.GetValue<string>());
        }
    }

    [Fact]
    public void MergeSettingsJsonReplacesWronglyTypedSections()
    {
        // A settings.json whose "profiles"/"schemes" are strings instead of
        // objects/arrays must not crash the merge; the bad sections are
        // rebuilt from scratch.
        var merged = WindowsTerminalConfigurator.MergeSettingsJson(
            "{\"profiles\": \"not-an-object\", \"schemes\": \"nope\"}",
            setPowerShell7AsDefault: false);
        var root = JsonNode.Parse(merged)!.AsObject();

        Assert.Equal("Dimidium", root["profiles"]!["defaults"]!["colorScheme"]!.GetValue<string>());
        Assert.Single(root["schemes"]!.AsArray());
        Assert.Equal("Dimidium", root["schemes"]![0]!["name"]!.GetValue<string>());
    }

    [Fact]
    public void MergeSettingsJsonHandlesNonStringSchemeNamesWithoutCrashing()
    {
        var merged = WindowsTerminalConfigurator.MergeSettingsJson(
            "{\"schemes\": [{\"name\": 12345}, {\"name\": null}, {\"name\": [\"bad\"]}]}",
            setPowerShell7AsDefault: false);
        var root = JsonNode.Parse(merged)!.AsObject();
        var schemes = root["schemes"]!.AsArray();

        Assert.Equal(4, schemes.Count);
        Assert.Equal("Dimidium", schemes[3]!["name"]!.GetValue<string>());
    }

    [Fact]
    public void MergeSettingsJsonKeepsExistingDefaultProfileWhenNotRequested()
    {
        const string existingGuid = "{61c54bbd-c2c6-5271-96e7-009a87ff44bf}";
        var merged = WindowsTerminalConfigurator.MergeSettingsJson(
            $"{{\"defaultProfile\": \"{existingGuid}\"}}",
            setPowerShell7AsDefault: false);
        var root = JsonNode.Parse(merged)!.AsObject();

        Assert.Equal(existingGuid, root["defaultProfile"]!.GetValue<string>());
    }

    // ------------------------------------------------------------------
    // CustomPresetService.NormalizeGitHubUrl & SanitizeTomlForPreview
    // ------------------------------------------------------------------

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("not a url")]
    [InlineData("ftp://example.com/starship.toml")]
    [InlineData("file:///C:/presets/starship.toml")]
    public void NormalizeGitHubUrlRejectsEmptyAndNonHttpUrls(string input)
    {
        Assert.Throws<ArgumentException>(() => CustomPresetService.NormalizeGitHubUrl(input));
    }

    [Fact]
    public void NormalizeGitHubUrlLeavesNonBlobUrlsAlone()
    {
        const string repoUrl = "https://github.com/user/repo";
        Assert.Equal(repoUrl, CustomPresetService.NormalizeGitHubUrl(repoUrl));

        const string gistRaw = "https://gist.github.com/someone/abcdef1234567890/raw";
        Assert.Equal(gistRaw, CustomPresetService.NormalizeGitHubUrl(gistRaw));

        var gistRawRevisionFile = gistRaw + "/rev1234/starship.toml";
        Assert.Equal(gistRawRevisionFile, CustomPresetService.NormalizeGitHubUrl(gistRawRevisionFile));
    }

    [Fact]
    public void NormalizeGitHubUrlConvertsHttpBlobUrlToHttpsRaw()
    {
        Assert.Equal(
            "https://raw.githubusercontent.com/starship/starship/master/docs/public/presets/toml/tokyo-night.toml",
            CustomPresetService.NormalizeGitHubUrl(
                "http://github.com/starship/starship/blob/master/docs/public/presets/toml/tokyo-night.toml"));
    }

    [Fact]
    public void SanitizeTomlForPreviewStripsCustomModulesWhileKeepingNormalConfig()
    {
        var toml = """
            add_newline = false
            custom.inline_evil.command = "calc.exe"

            [character]
            success_symbol = "[❯](bold green)"

            [custom.danger]
            command = "powershell -c whoami"
            when = true

            [directory]
            style = "cyan"
            """;

        Assert.True(CustomPresetService.ContainsCustomModules(toml));

        var sanitized = CustomPresetService.SanitizeTomlForPreview(toml);
        Assert.Contains("add_newline = false", sanitized);
        Assert.Contains("[character]", sanitized);
        Assert.Contains("[directory]", sanitized);
        Assert.DoesNotContain("calc.exe", sanitized);
        Assert.DoesNotContain("[custom.danger]", sanitized);
        Assert.DoesNotContain("whoami", sanitized);
    }

    [Fact]
    public void SanitizeTomlForPreviewLeavesSafeTomlUnchanged()
    {
        var toml = """
            add_newline = false
            [character]
            success_symbol = "[❯](bold green)"
            """;

        Assert.False(CustomPresetService.ContainsCustomModules(toml));
        Assert.Contains("[character]", CustomPresetService.SanitizeTomlForPreview(toml));
    }

    // ------------------------------------------------------------------
    // UpdateService.ParseLatestReleaseJson / BuildUpdaterScript / CompareSemVer
    // ------------------------------------------------------------------

    [Fact]
    public void ParseLatestReleaseJsonRejectsMalformedJson()
    {
        Assert.ThrowsAny<JsonException>(() =>
            UpdateService.ParseLatestReleaseJson("{ not json", "1.0.1"));
    }

    [Fact]
    public void ParseLatestReleaseJsonReportsNoUpdateWhenNewerReleaseHasNoExeAsset()
    {
        var json = """
            {
              "tag_name": "v2.0.0",
              "html_url": "https://github.com/aozora-kenzu/Terminal-Beautifier/releases/tag/v2.0.0",
              "assets": [
                { "name": "checksums.txt", "browser_download_url": "https://example.com/checksums.txt" }
              ]
            }
            """;

        var result = UpdateService.ParseLatestReleaseJson(json, "1.0.1");

        Assert.Equal("2.0.0", result.LatestVersion);
        Assert.False(result.IsUpdateAvailable);
        Assert.Null(result.DownloadUrl);
        Assert.Contains("no .exe asset", result.StatusMessage, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void ParseLatestReleaseJsonTreatsMissingTagAsCurrentVersion()
    {
        var result = UpdateService.ParseLatestReleaseJson("{}", "1.0.1");

        Assert.Equal("1.0.1", result.LatestVersion);
        Assert.False(result.IsUpdateAvailable);
        Assert.False(result.IsError);
    }

    [Fact]
    public void ParseLatestReleaseJsonIgnoresNonExeAssetsAndExtractsSha256Digest()
    {
        const string digestHex = "4e4b290a7cad227b371337b14639becec74ca082c459996b00629da60fcdc839";
        var json = $$"""
            {
              "tag_name": "v1.2.0",
              "html_url": "https://github.com/aozora-kenzu/Terminal-Beautifier/releases/tag/v1.2.0",
              "assets": [
                { "name": "TerminalBeautifier-v1.2.0-windows-x64-portable.zip", "browser_download_url": "https://example.com/portable.zip" },
                { "name": "TerminalBeautifier.exe", "browser_download_url": "https://example.com/TerminalBeautifier.exe", "digest": "sha256:{{digestHex}}" }
              ]
            }
            """;

        var result = UpdateService.ParseLatestReleaseJson(json, "1.0.1");

        Assert.True(result.IsUpdateAvailable);
        Assert.Equal("TerminalBeautifier.exe", result.AssetName);
        Assert.Equal("https://example.com/TerminalBeautifier.exe", result.DownloadUrl);
        Assert.Equal(digestHex, result.ExpectedSha256);
    }

    [Fact]
    public void BuildUpdaterScriptAddsUtf8CodePageWaitCapAndEscapesPercent()
    {
        var script = UpdateService.BuildUpdaterScript(
            1234,
            @"D:\Apps\100%\TerminalBeautifier.exe",
            @"D:\Apps\100%\TerminalBeautifier.exe.update.tmp");

        Assert.Contains("chcp 65001 >NUL", script);
        Assert.Contains("WAIT_RETRIES", script);
        Assert.Contains("100%%", script);
        Assert.Throws<ArgumentException>(() =>
            UpdateService.BuildUpdaterScript(1234, "C:\\bad\"quote\\app.exe", "C:\\tmp\\app.tmp"));
    }

    [Theory]
    [InlineData("1.2", "1.2.0", 0)]
    [InlineData("1.10.0", "1.9.0", 1)]
    [InlineData("v1.2.3", "1.2.3", 0)]
    [InlineData("1.0.1-beta", "1.0.1", 0)]
    [InlineData("abc", "1.0.0", -1)]
    [InlineData("2.0", "10.0.0", -1)]
    public void CompareSemVerHandlesPartialAndNonNumericVersions(string a, string b, int expectedSign)
    {
        var actual = UpdateService.CompareSemVer(a, b);
        Assert.Equal(expectedSign, Math.Sign(actual));
    }

    // ------------------------------------------------------------------
    // BackupRestoreService / PayloadExtractor / CmdConfigurator
    // ------------------------------------------------------------------

    [Fact]
    public void TryLoadManifestRecoversGracefullyFromCorruptJson()
    {
        var sandbox = Path.Combine(Path.GetTempPath(), $"tb_corrupt_manifest_{Guid.NewGuid():N}");
        try
        {
            var paths = new PathResolver(sandbox);
            Directory.CreateDirectory(paths.BackupDir);
            File.WriteAllText(paths.BackupManifestPath, "{ invalid json");

            var system = new WindowsSystemFacade();
            var payload = new PayloadExtractor();
            var backup = new BackupRestoreService(
                system,
                paths,
                new FontInstaller(system, paths, payload),
                new EnvironmentPathService(system),
                new PowerShellConfigurator(system, paths, payload),
                new CmdConfigurator(system, paths, payload));

            Assert.Null(backup.TryLoadManifest());
            Assert.False(backup.HasBackup());
        }
        finally
        {
            try { if (Directory.Exists(sandbox)) Directory.Delete(sandbox, recursive: true); } catch { }
        }
    }

    [Fact]
    public void PayloadExtractorThrowsWhenExtractDirectoryPrefixMatchesNothing()
    {
        var tempOut = Path.Combine(Path.GetTempPath(), $"tb_empty_prefix_{Guid.NewGuid():N}");
        try
        {
            var extractor = new PayloadExtractor();
            Assert.Throws<DirectoryNotFoundException>(() =>
                extractor.ExtractDirectory("does-not-exist/prefix", tempOut));
        }
        finally
        {
            try { if (Directory.Exists(tempOut)) Directory.Delete(tempOut, recursive: true); } catch { }
        }
    }

    [Fact]
    public void CorruptCustomPresetIndexIsPreservedInsteadOfSilentlyReset()
    {
        var sandbox = Path.Combine(Path.GetTempPath(), $"tb_corrupt_presets_{Guid.NewGuid():N}");
        try
        {
            var paths = new PathResolver(sandbox);
            Directory.CreateDirectory(paths.CustomPresetsDir);
            File.WriteAllText(paths.CustomPresetsIndexPath, "{ invalid json");

            var presetService = new CustomPresetService(
                new WindowsSystemFacade(),
                paths,
                new PayloadExtractor());

            Assert.Empty(presetService.LoadCustomPresets());
            Assert.False(File.Exists(paths.CustomPresetsIndexPath));
            Assert.Single(Directory.GetFiles(paths.CustomPresetsDir, "index.json.corrupt-*"));
        }
        finally
        {
            try { if (Directory.Exists(sandbox)) Directory.Delete(sandbox, recursive: true); } catch { }
        }
    }

    [Fact]
    public void RestorePreservesPreexistingAppDataDirectories()
    {
        var sandbox = Path.Combine(Path.GetTempPath(), $"tb_restore_dirs_{Guid.NewGuid():N}");
        try
        {
            var paths = new PathResolver(sandbox);
            var system = new WindowsSystemFacade();
            var payload = new PayloadExtractor();
            var backup = new BackupRestoreService(
                system,
                paths,
                new FontInstaller(system, paths, payload),
                new EnvironmentPathService(system),
                new PowerShellConfigurator(system, paths, payload),
                new CmdConfigurator(system, paths, payload));

            Directory.CreateDirectory(paths.BinDir);
            Directory.CreateDirectory(paths.ClinkBinDir);
            Directory.CreateDirectory(paths.CacheDir);
            File.WriteAllText(Path.Combine(paths.BinDir, "existing.txt"), "keep");
            File.WriteAllText(Path.Combine(paths.ClinkBinDir, "existing.txt"), "keep");
            File.WriteAllText(Path.Combine(paths.CacheDir, "existing.txt"), "keep");

            var manifest = new BackupManifest();
            backup.SaveManifest(manifest);
            backup.Restore(_ => { });

            Assert.True(File.Exists(Path.Combine(paths.BinDir, "existing.txt")));
            Assert.True(File.Exists(Path.Combine(paths.ClinkBinDir, "existing.txt")));
            Assert.True(File.Exists(Path.Combine(paths.CacheDir, "existing.txt")));
        }
        finally
        {
            try { if (Directory.Exists(sandbox)) Directory.Delete(sandbox, recursive: true); } catch { }
        }
    }

    // ------------------------------------------------------------------
    // PowerShellConfigurator.MergeProfileContent
    // ------------------------------------------------------------------

    [Fact]
    public void MergeProfileContentReturnsManagedBlockForEmptyInput()
    {
        foreach (var input in new[] { "", "   ", "\n\n" })
        {
            var merged = PowerShellConfigurator.MergeProfileContent(input);
            Assert.Contains(PowerShellConfigurator.BlockStart, merged);
            Assert.Contains("Invoke-Expression (&starship init powershell)", merged);
            Assert.Contains("Import-Module Terminal-Icons", merged);
        }
    }

    [Fact]
    public void MergeProfileContentDeduplicatesRepeatedUnmanagedBlocks()
    {
        var unmanaged = """
            Invoke-Expression (&starship init powershell)
            Import-Module Terminal-Icons
            Invoke-Expression (&starship init powershell)
            # my own line
            """;

        var merged = PowerShellConfigurator.MergeProfileContent(unmanaged);

        var count = merged.Split("Invoke-Expression (&starship init powershell)").Length - 1;
        Assert.Equal(1, count);
        Assert.Contains("# my own line", merged);
    }

    // ------------------------------------------------------------------
    // AnsiPromptParser.Parse
    // ------------------------------------------------------------------

    [Fact]
    public void AnsiParserHandlesEmptyAndPlainText()
    {
        var empty = AnsiPromptParser.Parse(string.Empty);
        Assert.Single(empty);
        Assert.Empty(empty[0]);

        var plain = AnsiPromptParser.Parse("hello");
        Assert.Single(plain);
        Assert.Single(plain[0]);
        Assert.Equal("hello", plain[0][0].Text);
        Assert.Equal("#BAB7B6", plain[0][0].ForegroundHex);
        Assert.False(plain[0][0].IsBold);
    }

    [Fact]
    public void AnsiParserIgnoresUnknownSgrCodes()
    {
        var lines = AnsiPromptParser.Parse("\x1b[999mhi");

        Assert.Single(lines);
        Assert.Single(lines[0]);
        Assert.Equal("hi", lines[0][0].Text);
        Assert.Equal("#BAB7B6", lines[0][0].ForegroundHex);
        Assert.False(lines[0][0].IsBold);
    }

    [Fact]
    public void AnsiParserHandlesUnterminatedEscapeSequences()
    {
        // Unterminated CSI: the ESC is skipped, the bracket becomes text.
        var csi = AnsiPromptParser.Parse("\x1b[");
        Assert.Single(csi);
        Assert.Single(csi[0]);
        Assert.Equal("[", csi[0][0].Text);

        // Unterminated OSC (title) sequence: swallowed, produces no text.
        var osc = AnsiPromptParser.Parse("\x1b]0;My Title");
        Assert.Single(osc);
        Assert.Empty(osc[0]);
    }
}
