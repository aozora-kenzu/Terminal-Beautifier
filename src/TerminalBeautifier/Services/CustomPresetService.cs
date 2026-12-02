using System.Diagnostics;
using System.IO;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using TerminalBeautifier.Models;

namespace TerminalBeautifier.Services;

public sealed class CustomPresetService
{
    private const int MaxTomlBytes = 512 * 1024;
    private static readonly UTF8Encoding Utf8NoBom = new(encoderShouldEmitUTF8Identifier: false);
    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true };

    private static readonly HttpClient SharedHttpClient = CreateHttpClient();

    private readonly ISystemFacade _system;
    private readonly PathResolver _paths;
    private readonly PayloadExtractor _payload;

    public CustomPresetService(ISystemFacade system, PathResolver paths, PayloadExtractor payload)
    {
        _system = system;
        _paths = paths;
        _payload = payload;
    }

    private static HttpClient CreateHttpClient()
    {
        var client = new HttpClient { Timeout = TimeSpan.FromSeconds(15) };
        client.DefaultRequestHeaders.UserAgent.ParseAdd("TerminalBeautifier/1.0");
        return client;
    }

    public static string NormalizeGitHubUrl(string inputUrl)
    {
        if (string.IsNullOrWhiteSpace(inputUrl))
        {
            throw new ArgumentException("URL cannot be empty.");
        }

        var trimmed = inputUrl.Trim();
        if (!Uri.TryCreate(trimmed, UriKind.Absolute, out var uri) ||
            (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps))
        {
            throw new ArgumentException("URL must start with http:// or https://.");
        }

        // Convert https://github.com/{owner}/{repo}/blob/{branch}/{path}
        if (string.Equals(uri.Host, "github.com", StringComparison.OrdinalIgnoreCase))
        {
            var segments = uri.AbsolutePath.Trim('/').Split('/', StringSplitOptions.RemoveEmptyEntries);
            if (segments.Length >= 5 && string.Equals(segments[2], "blob", StringComparison.OrdinalIgnoreCase))
            {
                var owner = segments[0];
                var repo = segments[1];
                var branch = segments[3];
                var filePath = string.Join('/', segments.Skip(4));
                return $"https://raw.githubusercontent.com/{owner}/{repo}/{branch}/{filePath}";
            }
        }

        // Convert https://gist.github.com/{user}/{id} -> .../raw
        if (string.Equals(uri.Host, "gist.github.com", StringComparison.OrdinalIgnoreCase))
        {
            var path = uri.AbsolutePath.TrimEnd('/');
            if (!path.EndsWith("/raw", StringComparison.OrdinalIgnoreCase))
            {
                var builder = new UriBuilder(uri) { Path = path + "/raw", Query = string.Empty };
                return builder.Uri.ToString();
            }
        }

        return uri.ToString();
    }

    public async Task<string> DownloadTomlAsync(string url, CancellationToken cancellationToken = default)
    {
        var rawUrl = NormalizeGitHubUrl(url);
        using var response = await SharedHttpClient.GetAsync(rawUrl, HttpCompletionOption.ResponseHeadersRead, cancellationToken)
            .ConfigureAwait(false);

        if (!response.IsSuccessStatusCode)
        {
            throw new InvalidOperationException($"Failed to download preset (HTTP {(int)response.StatusCode} {response.ReasonPhrase}).");
        }

        if (response.Content.Headers.ContentLength is > MaxTomlBytes)
        {
            throw new InvalidOperationException("Preset file exceeds the 512 KB size limit.");
        }

        var bytes = await response.Content.ReadAsByteArrayAsync(cancellationToken).ConfigureAwait(false);
        if (bytes.Length == 0)
        {
            throw new InvalidOperationException("Downloaded preset file is empty.");
        }
        if (bytes.Length > MaxTomlBytes)
        {
            throw new InvalidOperationException("Preset file exceeds the 512 KB size limit.");
        }

        var text = Encoding.UTF8.GetString(bytes);
        var leading = text.TrimStart('\uFEFF', ' ', '\t', '\r', '\n');
        if (leading.StartsWith("<!DOCTYPE", StringComparison.OrdinalIgnoreCase) ||
            leading.StartsWith("<html", StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException("URL returned an HTML page instead of raw TOML. Make sure the link points directly to a .toml file.");
        }

        return text;
    }

    public async Task ValidateTomlWithStarshipAsync(string tomlContent, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(tomlContent))
        {
            throw new InvalidOperationException("TOML content is empty.");
        }

        var starshipExe = EnsureStarshipExecutable();
        var tempToml = Path.Combine(Path.GetTempPath(), $"tb_validate_{Guid.NewGuid():N}.toml");
        try
        {
            await File.WriteAllTextAsync(tempToml, tomlContent, Utf8NoBom, cancellationToken).ConfigureAwait(false);
            var res = await RunStarshipCommandAsync(starshipExe, "print-config", tempToml, cancellationToken)
                .ConfigureAwait(false);

            var combined = (res.StandardError + "\n" + res.StandardOutput).Trim();
            if (res.ExitCode != 0 ||
                combined.Contains("Unable to parse config file", StringComparison.OrdinalIgnoreCase) ||
                combined.Contains("TOML parse error", StringComparison.OrdinalIgnoreCase))
            {
                var detail = string.IsNullOrWhiteSpace(res.StandardError) ? combined : res.StandardError.Trim();
                throw new InvalidOperationException($"Invalid Starship TOML file: {detail}");
            }
        }
        finally
        {
            try { if (File.Exists(tempToml)) File.Delete(tempToml); } catch { }
        }
    }

    public async Task<StarshipPreset> ImportFromUrlAsync(
        string? displayName,
        string url,
        CancellationToken cancellationToken = default)
    {
        var rawUrl = NormalizeGitHubUrl(url);
        var toml = await DownloadTomlAsync(rawUrl, cancellationToken).ConfigureAwait(false);
        var inferredName = InferNameFromPathOrUrl(displayName, rawUrl);
        return await ImportTomlContentAsync(inferredName, toml, rawUrl, cancellationToken).ConfigureAwait(false);
    }

    public async Task<StarshipPreset> ImportFromFileAsync(
        string? displayName,
        string filePath,
        CancellationToken cancellationToken = default)
    {
        if (!File.Exists(filePath))
        {
            throw new FileNotFoundException("TOML file was not found.", filePath);
        }

        var info = new FileInfo(filePath);
        if (info.Length > MaxTomlBytes)
        {
            throw new InvalidOperationException("Preset file exceeds the 512 KB size limit.");
        }

        var toml = await File.ReadAllTextAsync(filePath, Encoding.UTF8, cancellationToken).ConfigureAwait(false);
        var inferredName = InferNameFromPathOrUrl(displayName, filePath);
        return await ImportTomlContentAsync(inferredName, toml, Path.GetFileName(filePath), cancellationToken)
            .ConfigureAwait(false);
    }

    public async Task<StarshipPreset> ImportTomlContentAsync(
        string displayName,
        string tomlContent,
        string sourceLabel,
        CancellationToken cancellationToken = default)
    {
        var cleanToml = tomlContent.TrimStart('\uFEFF');
        await ValidateTomlWithStarshipAsync(cleanToml, cancellationToken).ConfigureAwait(false);

        Directory.CreateDirectory(_paths.CustomPresetsDir);
        var records = LoadRecords();

        var slug = CreateUniqueSlug(displayName, records);
        var id = $"custom-{slug}";
        var fileName = $"{slug}.toml";
        var destTomlPath = Path.Combine(_paths.CustomPresetsDir, fileName);

        await File.WriteAllTextAsync(destTomlPath, cleanToml, Utf8NoBom, cancellationToken).ConfigureAwait(false);

        var record = new CustomPresetRecord
        {
            Id = id,
            DisplayName = displayName.Trim(),
            Tagline = $"Custom preset · {Truncate(sourceLabel, 48)}",
            Description = $"Custom preset imported from: {sourceLabel}",
            SourceLabel = sourceLabel,
            AccentHex = "#38BDF8",
            TomlFileName = fileName
        };

        records.Add(record);
        SaveRecords(records);

        return ToPreset(record);
    }

    public IReadOnlyList<StarshipPreset> LoadCustomPresets()
    {
        var records = LoadRecords();
        var list = new List<StarshipPreset>();
        foreach (var rec in records)
        {
            var fullPath = Path.Combine(_paths.CustomPresetsDir, rec.TomlFileName);
            if (File.Exists(fullPath))
            {
                list.Add(ToPreset(rec));
            }
        }
        return list;
    }

    public void DeleteCustomPreset(string id)
    {
        var records = LoadRecords();
        var match = records.FirstOrDefault(r => string.Equals(r.Id, id, StringComparison.OrdinalIgnoreCase));
        if (match is null) return;

        var fullPath = Path.Combine(_paths.CustomPresetsDir, match.TomlFileName);
        if (File.Exists(fullPath))
        {
            File.Delete(fullPath);
        }

        records.Remove(match);
        SaveRecords(records);
    }

    public async Task<IReadOnlyList<IReadOnlyList<PreviewSegment>>> RenderLivePreviewAsync(
        string tomlPath,
        CancellationToken cancellationToken = default)
    {
        if (!File.Exists(tomlPath))
        {
            return [[new PreviewSegment("Preset TOML file not found.", "#CF494C")]];
        }

        try
        {
            var starshipExe = EnsureStarshipExecutable();
            var escapedPath = _paths.UserProfile.Replace("\"", "\\\"");
            var args = $"prompt --status=0 --cmd-duration=840 --path=\"{escapedPath}\"";
            var res = await RunStarshipCommandAsync(starshipExe, args, tomlPath, cancellationToken)
                .ConfigureAwait(false);

            if (res.ExitCode != 0 || string.IsNullOrEmpty(res.StandardOutput))
            {
                return [[new PreviewSegment("~/projects/app ❯ ", "#37E57B"), new PreviewSegment("ls", "#EDF2F4")]];
            }

            var parsed = AnsiPromptParser.Parse(res.StandardOutput, "#BAB7B6")
                .Select(line => line.ToList())
                .ToList();

            if (parsed.Count == 0)
            {
                parsed.Add([]);
            }
            parsed[^1].Add(new PreviewSegment("ls", "#EDF2F4"));
            return parsed;
        }
        catch
        {
            return [[new PreviewSegment("~/projects/app ❯ ", "#37E57B"), new PreviewSegment("ls", "#EDF2F4")]];
        }
    }

    private StarshipPreset ToPreset(CustomPresetRecord rec)
    {
        var fullPath = Path.Combine(_paths.CustomPresetsDir, rec.TomlFileName);
        return new StarshipPreset(
            Id: rec.Id,
            DisplayName: rec.DisplayName,
            Tagline: rec.Tagline,
            Description: rec.Description,
            ZipEntryPath: null,
            AccentHex: rec.AccentHex,
            PreviewLines: [[new PreviewSegment("Loading live ANSI preview...", "#817E7E")]],
            IsCustom: true,
            CustomTomlPath: fullPath);
    }

    private string EnsureStarshipExecutable()
    {
        var onPath = _system.FindExecutableOnPath("starship.exe");
        if (!string.IsNullOrEmpty(onPath) && File.Exists(onPath)) return onPath;

        var binStarship = Path.Combine(_paths.BinDir, "starship.exe");
        if (File.Exists(binStarship)) return binStarship;

        Directory.CreateDirectory(_paths.CacheDir);
        var cached = Path.Combine(_paths.CacheDir, "starship.exe");
        if (!File.Exists(cached))
        {
            File.WriteAllBytes(cached, _payload.ReadEntryBytes("bin/starship.exe"));
        }
        return cached;
    }

    private static async Task<CommandResult> RunStarshipCommandAsync(
        string starshipExe,
        string arguments,
        string starshipConfigPath,
        CancellationToken cancellationToken)
    {
        var psi = new ProcessStartInfo
        {
            FileName = starshipExe,
            Arguments = arguments,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8,
            UseShellExecute = false,
            CreateNoWindow = true
        };
        psi.Environment["STARSHIP_CONFIG"] = starshipConfigPath;
        psi.Environment["STARSHIP_SHELL"] = "cmd";
        psi.Environment["TERM"] = "xterm-256color";
        psi.Environment.Remove("NO_COLOR");

        using var proc = new Process { StartInfo = psi };
        proc.Start();

        var stdoutTask = proc.StandardOutput.ReadToEndAsync(cancellationToken);
        var stderrTask = proc.StandardError.ReadToEndAsync(cancellationToken);
        await Task.WhenAll(stdoutTask, stderrTask, proc.WaitForExitAsync(cancellationToken)).ConfigureAwait(false);

        return new CommandResult(proc.ExitCode, await stdoutTask, await stderrTask);
    }

    private List<CustomPresetRecord> LoadRecords()
    {
        if (!File.Exists(_paths.CustomPresetsIndexPath)) return [];
        try
        {
            var json = File.ReadAllText(_paths.CustomPresetsIndexPath, Encoding.UTF8);
            return JsonSerializer.Deserialize<List<CustomPresetRecord>>(json) ?? [];
        }
        catch
        {
            return [];
        }
    }

    private void SaveRecords(List<CustomPresetRecord> records)
    {
        Directory.CreateDirectory(_paths.CustomPresetsDir);
        var json = JsonSerializer.Serialize(records, JsonOptions);
        File.WriteAllText(_paths.CustomPresetsIndexPath, json, Utf8NoBom);
    }

    private static string InferNameFromPathOrUrl(string? displayName, string source)
    {
        if (!string.IsNullOrWhiteSpace(displayName)) return displayName.Trim();

        var fileName = Path.GetFileNameWithoutExtension(source.Split('?')[0].TrimEnd('/'));
        if (string.IsNullOrWhiteSpace(fileName) ||
            string.Equals(fileName, "raw", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(fileName, "starship", StringComparison.OrdinalIgnoreCase))
        {
            return "GitHub Custom Preset";
        }
        return fileName.Replace('-', ' ').Replace('_', ' ');
    }

    private static string CreateUniqueSlug(string name, List<CustomPresetRecord> existing)
    {
        var baseSlug = Regex.Replace(name.ToLowerInvariant(), @"[^a-z0-9]+", "-").Trim('-');
        if (string.IsNullOrEmpty(baseSlug)) baseSlug = "preset";

        var candidate = baseSlug;
        var counter = 2;
        while (existing.Any(r => string.Equals(r.Id, $"custom-{candidate}", StringComparison.OrdinalIgnoreCase)))
        {
            candidate = $"{baseSlug}-{counter++}";
        }
        return candidate;
    }

    private static string Truncate(string s, int max) =>
        s.Length <= max ? s : s[..(max - 1)] + "…";
}
