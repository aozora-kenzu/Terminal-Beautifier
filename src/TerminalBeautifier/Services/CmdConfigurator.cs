using System.IO;
using System.Text;
using TerminalBeautifier.Models;

namespace TerminalBeautifier.Services;

public sealed class CmdConfigurator
{
    public const string CommandProcessorSubKey = @"Software\Microsoft\Command Processor";

    private static readonly UTF8Encoding Utf8NoBom = new(encoderShouldEmitUTF8Identifier: false);

    private readonly ISystemFacade _system;
    private readonly PathResolver _paths;
    private readonly PayloadExtractor _payload;

    public CmdConfigurator(ISystemFacade system, PathResolver paths, PayloadExtractor payload)
    {
        _system = system;
        _paths = paths;
        _payload = payload;
    }

    public bool IsClinkAlreadyActive()
    {
        var autoRun = _system.GetHkcuString(CommandProcessorSubKey, "AutoRun");
        if (string.IsNullOrWhiteSpace(autoRun)) return false;
        return autoRun.Contains("clink.bat", StringComparison.OrdinalIgnoreCase) &&
               autoRun.Contains("inject", StringComparison.OrdinalIgnoreCase);
    }

    public void Configure(BackupManifest manifest, Action<string> log)
    {
        Directory.CreateDirectory(_paths.ClinkProfileDir);

        // Always update starship.lua and eza.lua in Clink profile directory
        var starshipLua = _payload.ReadEntryUtf8("clink-scripts/starship.lua");
        var ezaLua = _payload.ReadEntryUtf8("clink-scripts/eza.lua");
        File.WriteAllText(_paths.ClinkStarshipLuaPath, starshipLua, Utf8NoBom);
        File.WriteAllText(_paths.ClinkEzaLuaPath, ezaLua, Utf8NoBom);
        log("Applied Clink Lua scripts (starship.lua & eza.lua).");

        var currentAutoRun = _system.GetHkcuString(CommandProcessorSubKey, "AutoRun");
        if (!string.IsNullOrWhiteSpace(currentAutoRun) &&
            currentAutoRun.Contains("clink.bat", StringComparison.OrdinalIgnoreCase))
        {
            var existingBat = ExtractClinkBatPath(currentAutoRun);
            if (!string.IsNullOrEmpty(existingBat) && File.Exists(existingBat))
            {
                log("Clink AutoRun is already installed and active. Keeping existing Clink setup.");
                return;
            }
        }

        // Extract portable Clink binaries
        _payload.ExtractDirectory("clink", _paths.ClinkBinDir, overwrite: true);
        if (!manifest.CreatedDirectories.Contains(_paths.ClinkBinDir, StringComparer.OrdinalIgnoreCase))
        {
            manifest.CreatedDirectories.Add(_paths.ClinkBinDir);
        }

        var clinkBatPath = Path.Combine(_paths.ClinkBinDir, "clink.bat");
        var injectCmd = $"\"{clinkBatPath}\" inject --autorun --profile ~\\clink";

        var finalAutoRun = string.IsNullOrWhiteSpace(currentAutoRun)
            ? injectCmd
            : $"{currentAutoRun} & {injectCmd}";

        _system.SetHkcuString(CommandProcessorSubKey, "AutoRun", finalAutoRun);
        log("Installed portable Clink and enabled CMD AutoRun.");
    }

    public void RestoreAutoRun(BackupManifest manifest)
    {
        if (manifest.HadAutoRunValue && manifest.OriginalAutoRunValue is not null)
        {
            _system.SetHkcuString(CommandProcessorSubKey, "AutoRun", manifest.OriginalAutoRunValue);
        }
        else
        {
            _system.DeleteHkcuValue(CommandProcessorSubKey, "AutoRun");
        }
    }

    private static string? ExtractClinkBatPath(string autoRun)
    {
        var idx = autoRun.IndexOf("clink.bat", StringComparison.OrdinalIgnoreCase);
        if (idx < 0) return null;

        var end = idx + "clink.bat".Length;
        var before = autoRun[..end];
        var quoteStart = before.LastIndexOf('"');
        if (quoteStart >= 0)
        {
            return before[(quoteStart + 1)..];
        }
        return before.Trim();
    }
}
