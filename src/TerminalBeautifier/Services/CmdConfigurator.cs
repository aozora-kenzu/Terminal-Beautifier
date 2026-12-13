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
        var segments = SplitAutoRunSegments(currentAutoRun);
        var existingClinkIdx = segments.FindIndex(s =>
            s.Command.Contains("clink.bat", StringComparison.OrdinalIgnoreCase));

        if (existingClinkIdx >= 0)
        {
            var existingBat = ExtractClinkBatPath(segments[existingClinkIdx].Command);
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

        string finalAutoRun;
        if (existingClinkIdx >= 0)
        {
            // Ganti entri clink.bat lama yang path-nya sudah tidak valid agar tidak menumpuk
            segments[existingClinkIdx] = (segments[existingClinkIdx].DelimiterBefore, injectCmd);
            finalAutoRun = JoinAutoRunSegments(segments);
        }
        else
        {
            finalAutoRun = string.IsNullOrWhiteSpace(currentAutoRun)
                ? injectCmd
                : $"{currentAutoRun} & {injectCmd}";
        }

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

    internal static string? ExtractClinkBatPath(string autoRunSegment)
    {
        if (string.IsNullOrWhiteSpace(autoRunSegment)) return null;

        var idx = autoRunSegment.IndexOf("clink.bat", StringComparison.OrdinalIgnoreCase);
        if (idx < 0) return null;

        var end = idx + "clink.bat".Length;
        var before = autoRunSegment[..end];
        var quoteStart = before.LastIndexOf('"');
        if (quoteStart >= 0)
        {
            return before[(quoteStart + 1)..].Trim();
        }

        var trimmed = before.Trim();
        if (trimmed.StartsWith("call ", StringComparison.OrdinalIgnoreCase))
        {
            trimmed = trimmed["call ".Length..].Trim();
        }
        if (trimmed.StartsWith("@", StringComparison.Ordinal))
        {
            trimmed = trimmed[1..].Trim();
        }
        return trimmed;
    }

    private static List<(string DelimiterBefore, string Command)> SplitAutoRunSegments(string? autoRun)
    {
        var result = new List<(string DelimiterBefore, string Command)>();
        if (string.IsNullOrWhiteSpace(autoRun)) return result;

        var current = new StringBuilder();
        var pendingDelimiter = string.Empty;
        var inQuotes = false;

        for (var i = 0; i < autoRun.Length; i++)
        {
            var ch = autoRun[i];
            if (ch == '"')
            {
                inQuotes = !inQuotes;
                current.Append(ch);
                continue;
            }

            if (!inQuotes && ch == '&')
            {
                var cmd = current.ToString().Trim();
                if (!string.IsNullOrEmpty(cmd))
                {
                    result.Add((pendingDelimiter, cmd));
                }
                current.Clear();

                if (i + 1 < autoRun.Length && autoRun[i + 1] == '&')
                {
                    pendingDelimiter = " && ";
                    i++;
                }
                else
                {
                    pendingDelimiter = " & ";
                }
                continue;
            }

            current.Append(ch);
        }

        var tail = current.ToString().Trim();
        if (!string.IsNullOrEmpty(tail))
        {
            result.Add((pendingDelimiter, tail));
        }

        return result;
    }

    private static string JoinAutoRunSegments(List<(string DelimiterBefore, string Command)> segments)
    {
        var sb = new StringBuilder();
        for (var i = 0; i < segments.Count; i++)
        {
            if (i > 0)
            {
                sb.Append(string.IsNullOrEmpty(segments[i].DelimiterBefore) ? " & " : segments[i].DelimiterBefore);
            }
            sb.Append(segments[i].Command);
        }
        return sb.ToString();
    }
}
