using System.Text.Json;
using System.Text.Json.Nodes;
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
    // CustomPresetService.NormalizeGitHubUrl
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
    }

    [Fact]
    public void NormalizeGitHubUrlConvertsHttpBlobUrlToHttpsRaw()
    {
        Assert.Equal(
            "https://raw.githubusercontent.com/starship/starship/master/docs/public/presets/toml/tokyo-night.toml",
            CustomPresetService.NormalizeGitHubUrl(
                "http://github.com/starship/starship/blob/master/docs/public/presets/toml/tokyo-night.toml"));
    }

    // ------------------------------------------------------------------
    // UpdateService.ParseLatestReleaseJson / CompareSemVer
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
    public void ParseLatestReleaseJsonIgnoresNonExeAssetsWhenChoosingDownload()
    {
        var json = """
            {
              "tag_name": "v1.2.0",
              "html_url": "https://github.com/aozora-kenzu/Terminal-Beautifier/releases/tag/v1.2.0",
              "assets": [
                { "name": "TerminalBeautifier-v1.2.0-windows-x64-portable.zip", "browser_download_url": "https://example.com/portable.zip" },
                { "name": "TerminalBeautifier.exe", "browser_download_url": "https://example.com/TerminalBeautifier.exe" }
              ]
            }
            """;

        var result = UpdateService.ParseLatestReleaseJson(json, "1.0.1");

        Assert.True(result.IsUpdateAvailable);
        Assert.Equal("TerminalBeautifier.exe", result.AssetName);
        Assert.Equal("https://example.com/TerminalBeautifier.exe", result.DownloadUrl);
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
