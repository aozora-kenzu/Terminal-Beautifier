using System.IO;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace TerminalBeautifier.Services;

public sealed class WindowsTerminalConfigurator
{
    public const string PowerShell7Guid = "{574e775e-4f2a-5b96-ac1e-a2962a402336}";
    public const string FontFaceName = "IoskeleyMono Nerd Font";
    public const string SchemeName = "Dimidium";
    public const string DefaultIcon = "\ue756";

    private static readonly UTF8Encoding Utf8NoBom = new(encoderShouldEmitUTF8Identifier: false);
    private static readonly JsonDocumentOptions ParseOptions = new()
    {
        CommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true
    };
    private static readonly JsonSerializerOptions WriteOptions = new()
    {
        WriteIndented = true
    };

    private readonly PathResolver _paths;

    public WindowsTerminalConfigurator(PathResolver paths)
    {
        _paths = paths;
    }

    public void Configure(bool ps7Available, Action<string> log, string? fontFaceName = null)
    {
        var settingsPath = _paths.ResolveWindowsTerminalSettingsPath(allowCreateStoreDefault: false);
        if (string.IsNullOrEmpty(settingsPath))
        {
            log("Windows Terminal was not detected. Skipping Windows Terminal settings.");
            return;
        }

        var updatedJson = MergeSettingsJson(
            File.Exists(settingsPath) ? File.ReadAllText(settingsPath, Encoding.UTF8) : null,
            ps7Available,
            fontFaceName);

        var dir = Path.GetDirectoryName(settingsPath);
        if (!string.IsNullOrEmpty(dir))
        {
            Directory.CreateDirectory(dir);
        }

        File.WriteAllText(settingsPath, updatedJson, Utf8NoBom);
        log($"Updated Windows Terminal settings.json: {settingsPath}");
    }

    public static string MergeSettingsJson(string? existingJson, bool setPowerShell7AsDefault, string? fontFaceName = null)
    {
        JsonObject root;
        if (!string.IsNullOrWhiteSpace(existingJson))
        {
            var parsed = JsonNode.Parse(existingJson, nodeOptions: null, documentOptions: ParseOptions);
            root = parsed as JsonObject ?? new JsonObject();
        }
        else
        {
            root = new JsonObject
            {
                ["$help"] = "https://aka.ms/terminal-documentation",
                ["$schema"] = "https://aka.ms/terminal-profiles-schema"
            };
        }

        if (setPowerShell7AsDefault)
        {
            root["defaultProfile"] = PowerShell7Guid;
        }

        var profiles = root["profiles"] as JsonObject;
        if (profiles is null)
        {
            profiles = new JsonObject();
            root["profiles"] = profiles;
        }

        var defaults = profiles["defaults"] as JsonObject;
        if (defaults is null)
        {
            defaults = new JsonObject();
            profiles["defaults"] = defaults;
        }

        defaults["colorScheme"] = SchemeName;
        defaults["icon"] = DefaultIcon;

        var font = defaults["font"] as JsonObject;
        if (font is null)
        {
            font = new JsonObject();
            defaults["font"] = font;
        }
        font["face"] = string.IsNullOrWhiteSpace(fontFaceName) ? FontFaceName : fontFaceName;

        // Hapus override per-profil pada profil PowerShell/CMD agar mewarisi Dimidium & Nerd Font dari defaults
        if (profiles["list"] is JsonArray profileList)
        {
            foreach (var node in profileList)
            {
                if (node is not JsonObject profileObj || !IsTargetShellProfile(profileObj))
                {
                    continue;
                }

                profileObj.Remove("colorScheme");
                if (profileObj["font"] is JsonObject profileFont)
                {
                    profileFont.Remove("face");
                    if (profileFont.Count == 0)
                    {
                        profileObj.Remove("font");
                    }
                }
            }
        }

        var schemes = root["schemes"] as JsonArray;
        if (schemes is null)
        {
            schemes = new JsonArray();
            root["schemes"] = schemes;
        }

        var hasDimidium = schemes.Any(s =>
            s is JsonObject obj &&
            obj["name"] is JsonValue nameVal &&
            nameVal.TryGetValue<string>(out var schemeName) &&
            string.Equals(schemeName, SchemeName, StringComparison.OrdinalIgnoreCase));

        if (!hasDimidium)
        {
            schemes.Add(CreateDimidiumScheme());
        }

        return root.ToJsonString(WriteOptions) + Environment.NewLine;
    }

    private static bool IsTargetShellProfile(JsonObject profile)
    {
        foreach (var propName in new[] { "name", "source", "commandline" })
        {
            if (profile[propName] is JsonValue val &&
                val.TryGetValue<string>(out var text) &&
                !string.IsNullOrWhiteSpace(text))
            {
                if (text.Contains("powershell", StringComparison.OrdinalIgnoreCase) ||
                    text.Contains("pwsh", StringComparison.OrdinalIgnoreCase) ||
                    text.Contains("command prompt", StringComparison.OrdinalIgnoreCase) ||
                    text.Contains("cmd.exe", StringComparison.OrdinalIgnoreCase))
                {
                    return true;
                }
            }
        }
        return false;
    }

    public static JsonObject CreateDimidiumScheme() => new()
    {
        ["name"] = SchemeName,
        ["background"] = "#141414",
        ["foreground"] = "#BAB7B6",
        ["cursorColor"] = "#37E57B",
        ["selectionBackground"] = "#8DB8E5",
        ["black"] = "#000000",
        ["red"] = "#CF494C",
        ["green"] = "#60B442",
        ["yellow"] = "#DB9C11",
        ["blue"] = "#0575D8",
        ["purple"] = "#AF5ED2",
        ["cyan"] = "#1DB6BB",
        ["white"] = "#BAB7B6",
        ["brightBlack"] = "#817E7E",
        ["brightRed"] = "#FF643B",
        ["brightGreen"] = "#37E57B",
        ["brightYellow"] = "#FCCD1A",
        ["brightBlue"] = "#688DFD",
        ["brightPurple"] = "#ED6FE9",
        ["brightCyan"] = "#32E0FB",
        ["brightWhite"] = "#DEE3E4"
    };
}
