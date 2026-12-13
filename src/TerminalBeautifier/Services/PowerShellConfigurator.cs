using System.IO;
using System.Text;
using TerminalBeautifier.Models;

namespace TerminalBeautifier.Services;

public sealed class PowerShellConfigurator
{
    public const string BlockStart = "# >>> TerminalBeautifier START >>>";
    public const string BlockEnd = "# <<< TerminalBeautifier END <<<";
    private const string ExecutionPolicySubKey = @"SOFTWARE\Microsoft\PowerShell\1\ShellIds\Microsoft.PowerShell";

    private static readonly UTF8Encoding Utf8NoBom = new(encoderShouldEmitUTF8Identifier: false);

    private static readonly string ManagedBlock = string.Join(Environment.NewLine,
    [
        BlockStart,
        "Invoke-Expression (&starship init powershell)",
        "Import-Module Terminal-Icons",
        "",
        "Remove-Item Alias:ls -Force -ErrorAction SilentlyContinue",
        "function ls { eza --icons --group-directories-first @args }",
        "function ll { eza -l --icons --group-directories-first @args }",
        BlockEnd
    ]);

    private readonly ISystemFacade _system;
    private readonly PathResolver _paths;
    private readonly PayloadExtractor _payload;

    public PowerShellConfigurator(ISystemFacade system, PathResolver paths, PayloadExtractor payload)
    {
        _system = system;
        _paths = paths;
        _payload = payload;
    }

    public void Configure(
        bool configurePs5,
        bool configurePs7,
        bool ps7Available,
        BackupManifest manifest,
        Action<string> log)
    {
        var bundledVersion = _payload.DetectTerminalIconsVersion() ?? PathResolver.DefaultTerminalIconsVersion;

        if (configurePs5)
        {
            EnsureTerminalIcons(_paths.GetPs5TerminalIconsDir(bundledVersion), bundledVersion, manifest, log, "PowerShell 5");
            PatchProfile(_paths.Ps5ProfilePath, log, "PowerShell 5");
            EnsurePs5ExecutionPolicy(manifest, log);
        }

        if (configurePs7)
        {
            if (!ps7Available && !Directory.Exists(_paths.Ps7Dir))
            {
                log("PowerShell 7 is not installed yet; pre-configuring its profile so it activates automatically once installed.");
            }
            EnsureTerminalIcons(_paths.GetPs7TerminalIconsDir(bundledVersion), bundledVersion, manifest, log, "PowerShell 7");
            PatchProfile(_paths.Ps7ProfilePath, log, "PowerShell 7");
        }
    }

    private void EnsureTerminalIcons(
        string targetDir,
        string bundledVersion,
        BackupManifest manifest,
        Action<string> log,
        string shellLabel)
    {
        var psd1 = Path.Combine(targetDir, "Terminal-Icons.psd1");
        if (File.Exists(psd1))
        {
            log($"Terminal-Icons {bundledVersion} for {shellLabel} already exists. Skipping copy.");
            return;
        }

        _payload.ExtractDirectory($"modules/Terminal-Icons/{bundledVersion}", targetDir, overwrite: true);
        if (!manifest.CreatedDirectories.Contains(targetDir, StringComparer.OrdinalIgnoreCase))
        {
            manifest.CreatedDirectories.Add(targetDir);
        }
        log($"Installed Terminal-Icons {bundledVersion} for {shellLabel}.");
    }

    public static string MergeProfileContent(string existingContent)
    {
        if (string.IsNullOrWhiteSpace(existingContent))
        {
            return ManagedBlock + Environment.NewLine;
        }

        var normalized = existingContent.Replace("\r\n", "\n");
        var startIdx = normalized.IndexOf(BlockStart, StringComparison.Ordinal);
        var endIdx = normalized.IndexOf(BlockEnd, StringComparison.Ordinal);

        if (startIdx >= 0 && endIdx > startIdx)
        {
            var before = normalized[..startIdx].TrimEnd('\n');
            var after = normalized[(endIdx + BlockEnd.Length)..].TrimStart('\n');

            var parts = new List<string>();
            if (!string.IsNullOrWhiteSpace(before)) parts.Add(before);
            parts.Add(ManagedBlock.Replace("\r\n", "\n"));
            if (!string.IsNullOrWhiteSpace(after)) parts.Add(after);
            return string.Join("\n\n", parts).Replace("\n", Environment.NewLine).TrimEnd() + Environment.NewLine;
        }

        // Handle existing unmanaged lines cleanly without clobbering unrelated config (e.g. Chocolatey)
        var managedSignatures = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "Invoke-Expression (&starship init powershell)",
            "Import-Module Terminal-Icons",
            "Remove-Item Alias:ls -Force -ErrorAction SilentlyContinue",
            "function ls { eza --icons --group-directories-first @args }",
            "function ll { eza -l --icons --group-directories-first @args }"
        };

        var remainingLines = normalized
            .Split('\n')
            .Where(line => !managedSignatures.Contains(line.Trim()))
            .ToList();

        var preserved = string.Join('\n', remainingLines).Trim();
        if (string.IsNullOrEmpty(preserved))
        {
            return ManagedBlock + Environment.NewLine;
        }

        var combined = ManagedBlock + Environment.NewLine + Environment.NewLine + preserved.Replace("\n", Environment.NewLine);
        return combined.TrimEnd() + Environment.NewLine;
    }

    private static void PatchProfile(string profilePath, Action<string> log, string shellLabel)
    {
        var dir = Path.GetDirectoryName(profilePath);
        if (!string.IsNullOrEmpty(dir))
        {
            Directory.CreateDirectory(dir);
        }

        var existing = File.Exists(profilePath)
            ? File.ReadAllText(profilePath, Encoding.UTF8)
            : string.Empty;

        var updated = MergeProfileContent(existing);
        File.WriteAllText(profilePath, updated, Utf8NoBom);
        log($"Updated {shellLabel} profile: {profilePath}");
    }

    private void EnsurePs5ExecutionPolicy(BackupManifest manifest, Action<string> log)
    {
        var current = _system.GetHkcuString(ExecutionPolicySubKey, "ExecutionPolicy");
        if (string.IsNullOrWhiteSpace(current) ||
            string.Equals(current, "Restricted", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(current, "AllSigned", StringComparison.OrdinalIgnoreCase))
        {
            _system.SetHkcuString(ExecutionPolicySubKey, "ExecutionPolicy", "RemoteSigned");
            manifest.ModifiedPs5ExecutionPolicy = true;
            log("Set PowerShell ExecutionPolicy (CurrentUser) to RemoteSigned.");
        }
    }

    public void RestoreExecutionPolicy(BackupManifest manifest)
    {
        if (!manifest.ModifiedPs5ExecutionPolicy) return;

        if (manifest.HadPs5ExecutionPolicy && manifest.OriginalPs5ExecutionPolicy is not null)
        {
            _system.SetHkcuString(ExecutionPolicySubKey, "ExecutionPolicy", manifest.OriginalPs5ExecutionPolicy);
        }
        else
        {
            _system.DeleteHkcuValue(ExecutionPolicySubKey, "ExecutionPolicy");
        }
    }
}
