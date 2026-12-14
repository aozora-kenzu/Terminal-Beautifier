using System.IO;
using System.Text;
using System.Text.Json;
using TerminalBeautifier.Models;

namespace TerminalBeautifier.Services;

public sealed class AppSettings
{
    public bool IsDarkTheme { get; set; } = true;
    public string SelectedFontId { get; set; } = TerminalFontOption.DefaultId;
}

public sealed class AppSettingsService
{
    private static readonly UTF8Encoding Utf8NoBom = new(encoderShouldEmitUTF8Identifier: false);
    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true };

    private readonly PathResolver _paths;

    public AppSettingsService(PathResolver paths)
    {
        _paths = paths;
    }

    public AppSettings Load()
    {
        if (!File.Exists(_paths.AppSettingsPath))
        {
            return new AppSettings();
        }

        try
        {
            var json = File.ReadAllText(_paths.AppSettingsPath, Encoding.UTF8);
            return JsonSerializer.Deserialize<AppSettings>(json) ?? new AppSettings();
        }
        catch
        {
            return new AppSettings();
        }
    }

    public void Save(AppSettings settings)
    {
        var dir = Path.GetDirectoryName(_paths.AppSettingsPath);
        if (!string.IsNullOrEmpty(dir))
        {
            Directory.CreateDirectory(dir);
        }

        var json = JsonSerializer.Serialize(settings, JsonOptions);
        File.WriteAllText(_paths.AppSettingsPath, json, Utf8NoBom);
    }
}
