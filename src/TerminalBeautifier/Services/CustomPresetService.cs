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
    private static readonly TimeSpan ValidateTimeout = TimeSpan.FromSeconds(10);
    private static readonly TimeSpan PreviewTimeout = TimeSpan.FromSeconds(5);
    private static readonly UTF8Encoding Utf8NoBom = new(encoderShouldEmitUTF8Identifier: false);
    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true };

    private static readonly Regex TableHeaderRegex = new(
        @"^\s*\[{1,2}\s*(.+?)\s*\]{1,2}\s*(?:#.*)?$",
        RegexOptions.Compiled);

    private static readonly Regex RootCustomAssignmentRegex = new(
        @"^\s*(?:""custom""|'custom'|custom)\s*(?:\.|=)",
        RegexOptions.Compiled | RegexOptions.IgnoreCase);

    private static readonly Regex AnsiEscapeRegex = new(
        @"\x1B\[[0-9;]*[ -/]*[@-~]",
        RegexOptions.Compiled);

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
        client.DefaultRequestHeaders.UserAgent.ParseAdd($"TerminalBeautifier/{UpdateService.GetCurrentVersion()}");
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

        // Convert https://gist.github.com/{user}/{id} -> .../raw (kecuali sudah mengandung segmen /raw)
        if (string.Equals(uri.Host, "gist.github.com", StringComparison.OrdinalIgnoreCase))
        {
            var segments = uri.AbsolutePath.Trim('/').Split('/', StringSplitOptions.RemoveEmptyEntries);
            if (!segments.Any(s => string.Equals(s, "raw", StringComparison.OrdinalIgnoreCase)))
            {
                var path = uri.AbsolutePath.TrimEnd('/');
                var builder = new UriBuilder(uri) { Path = path + "/raw", Query = string.Empty };
                return builder.Uri.ToString();
            }
        }

        return uri.ToString();
    }

    /// <summary>
    /// Memeriksa apakah TOML mengandung definisi modul [custom.*] yang dapat
    /// mengeksekusi perintah shell saat Starship merender prompt.
    /// </summary>
    public static bool ContainsCustomModules(string tomlContent)
    {
        if (string.IsNullOrWhiteSpace(tomlContent)) return false;
        SanitizeTomlForPreviewInternal(tomlContent, out var foundCustom);
        return foundCustom;
    }

    /// <summary>
    /// Menghapus seluruh bagian [custom] / [custom.*] sebelum menjalankan
    /// `starship prompt` untuk preview agar preset dari pihak ketiga tidak
    /// mengeksekusi perintah shell arbitrer.
    /// </summary>
    public static string SanitizeTomlForPreview(string tomlContent) =>
        SanitizeTomlForPreviewInternal(tomlContent, out _);

    private static string SanitizeTomlForPreviewInternal(string tomlContent, out bool foundCustom)
    {
        foundCustom = false;
        if (string.IsNullOrEmpty(tomlContent))
        {
            return string.Empty;
        }

        var lines = tomlContent.Replace("\r\n", "\n").Split('\n');
        var sb = new StringBuilder(tomlContent.Length);
        var inRoot = true;
        var skippingCustomTable = false;
        string? multilineDelimiter = null;

        foreach (var rawLine in lines)
        {
            var line = rawLine;
            if (multilineDelimiter is not null)
            {
                if (!skippingCustomTable)
                {
                    sb.Append(line).Append('\n');
                }
                UpdateMultilineState(line, ref multilineDelimiter);
                continue;
            }

            var headerMatch = TableHeaderRegex.Match(line);
            if (headerMatch.Success)
            {
                inRoot = false;
                var tableSpec = headerMatch.Groups[1].Value.Trim();
                if (IsCustomTablePath(tableSpec))
                {
                    foundCustom = true;
                    skippingCustomTable = true;
                    continue;
                }

                skippingCustomTable = false;
                sb.Append(line).Append('\n');
                continue;
            }

            if (skippingCustomTable)
            {
                UpdateMultilineState(line, ref multilineDelimiter);
                continue;
            }

            if (inRoot && RootCustomAssignmentRegex.IsMatch(line))
            {
                foundCustom = true;
                UpdateMultilineState(line, ref multilineDelimiter);
                continue;
            }

            sb.Append(line).Append('\n');
            UpdateMultilineState(line, ref multilineDelimiter);
        }

        return sb.ToString();
    }

    private static bool IsCustomTablePath(string tableSpec)
    {
        if (string.IsNullOrWhiteSpace(tableSpec)) return false;

        // Ambil segmen kunci pertama (mendukung quoted key seperti "custom".foo atau 'custom'.foo)
        var s = tableSpec.Trim();
        string firstKey;
        if (s.StartsWith('"') || s.StartsWith('\''))
        {
            var quote = s[0];
            var closeIdx = s.IndexOf(quote, 1);
            if (closeIdx < 0) return false;
            firstKey = s[1..closeIdx];
        }
        else
        {
            var dotIdx = s.IndexOf('.');
            firstKey = (dotIdx >= 0 ? s[..dotIdx] : s).Trim();
        }

        return string.Equals(firstKey, "custom", StringComparison.OrdinalIgnoreCase);
    }

    private static void UpdateMultilineState(string line, ref string? delimiter)
    {
        var i = 0;
        while (i < line.Length)
        {
            if (delimiter is null)
            {
                if (line[i] == '#')
                {
                    // Komentar TOML di luar string
                    return;
                }

                if (i + 2 < line.Length && line[i] == '"' && line[i + 1] == '"' && line[i + 2] == '"')
                {
                    delimiter = "\"\"\"";
                    i += 3;
                    continue;
                }

                if (i + 2 < line.Length && line[i] == '\'' && line[i + 1] == '\'' && line[i + 2] == '\'')
                {
                    delimiter = "'''";
                    i += 3;
                    continue;
                }

                // Lewati string satu baris agar tanda # atau """ di dalamnya tidak memicu salah deteksi
                if (line[i] == '"')
                {
                    i++;
                    while (i < line.Length)
                    {
                        if (line[i] == '\\') { i += 2; continue; }
                        if (line[i] == '"') { i++; break; }
                        i++;
                    }
                    continue;
                }

                if (line[i] == '\'')
                {
                    i++;
                    while (i < line.Length && line[i] != '\'') i++;
                    if (i < line.Length) i++;
                    continue;
                }

                i++;
            }
            else
            {
                if (delimiter == "\"\"\"" && line[i] == '\\')
                {
                    i += 2;
                    continue;
                }

                if (i + 2 < line.Length &&
                    line[i] == delimiter[0] &&
                    line[i + 1] == delimiter[1] &&
                    line[i + 2] == delimiter[2])
                {
                    delimiter = null;
                    i += 3;
                    continue;
                }

                i++;
            }
        }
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

        // Baca stream secara bertahap dengan batas ketat agar chunked response besar tidak memicu OOM
        await using var stream = await response.Content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false);
        using var ms = new MemoryStream();
        var buffer = new byte[16384];
        int read;
        while ((read = await stream.ReadAsync(buffer, cancellationToken).ConfigureAwait(false)) > 0)
        {
            if (ms.Length + read > MaxTomlBytes)
            {
                throw new InvalidOperationException("Preset file exceeds the 512 KB size limit.");
            }
            ms.Write(buffer, 0, read);
        }

        var bytes = ms.ToArray();
        if (bytes.Length == 0)
        {
            throw new InvalidOperationException("Downloaded preset file is empty.");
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
            var res = await RunStarshipCommandAsync(starshipExe, "print-config", tempToml, ValidateTimeout, cancellationToken)
                .ConfigureAwait(false);

            var cleanStderr = StripAnsi(res.StandardError);
            var combined = (cleanStderr + "\n" + res.StandardOutput).Trim();
            if (res.ExitCode != 0 ||
                cleanStderr.Contains("[ERROR]", StringComparison.OrdinalIgnoreCase) ||
                combined.Contains("Unable to parse the config file", StringComparison.OrdinalIgnoreCase) ||
                combined.Contains("Unable to parse config file", StringComparison.OrdinalIgnoreCase) ||
                combined.Contains("TOML parse error", StringComparison.OrdinalIgnoreCase))
            {
                var detail = string.IsNullOrWhiteSpace(cleanStderr) ? combined : cleanStderr.Trim();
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
        List<CustomPresetRecord> records;
        try
        {
            records = LoadRecords();
        }
        catch (InvalidDataException)
        {
            return [];
        }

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

    public async Task<StarshipPreset> UpdateCustomPresetAsync(
        string id,
        string displayName,
        string tomlContent,
        CancellationToken cancellationToken = default)
    {
        var records = LoadRecords();
        var match = records.FirstOrDefault(r => string.Equals(r.Id, id, StringComparison.OrdinalIgnoreCase));
        if (match is null)
        {
            throw new InvalidOperationException("Only custom presets can be edited.");
        }

        var cleanToml = tomlContent.TrimStart('\uFEFF');
        await ValidateTomlWithStarshipAsync(cleanToml, cancellationToken).ConfigureAwait(false);

        Directory.CreateDirectory(_paths.CustomPresetsDir);
        var fullPath = Path.Combine(_paths.CustomPresetsDir, match.TomlFileName);
        await File.WriteAllTextAsync(fullPath, cleanToml, Utf8NoBom, cancellationToken).ConfigureAwait(false);

        if (!string.IsNullOrWhiteSpace(displayName))
        {
            match.DisplayName = displayName.Trim();
            SaveRecords(records);
        }

        return ToPreset(match);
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
            var rawToml = await File.ReadAllTextAsync(tomlPath, Encoding.UTF8, cancellationToken).ConfigureAwait(false);
            return await RenderLivePreviewInternalAsync(rawToml, cancellationToken).ConfigureAwait(false);
        }
        catch
        {
            return [[new PreviewSegment("~/projects/app ❯ ", "#37E57B"), new PreviewSegment("ls", "#EDF2F4")]];
        }
    }

    public async Task<IReadOnlyList<IReadOnlyList<PreviewSegment>>> RenderLivePreviewFromContentAsync(
        string tomlContent,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(tomlContent))
        {
            return [[new PreviewSegment("~/projects/app ❯ ", "#37E57B"), new PreviewSegment("ls", "#EDF2F4")]];
        }

        try
        {
            return await RenderLivePreviewInternalAsync(tomlContent, cancellationToken).ConfigureAwait(false);
        }
        catch
        {
            return [[new PreviewSegment("~/projects/app ❯ ", "#37E57B"), new PreviewSegment("ls", "#EDF2F4")]];
        }
    }

    private async Task<IReadOnlyList<IReadOnlyList<PreviewSegment>>> RenderLivePreviewInternalAsync(
        string rawToml,
        CancellationToken cancellationToken)
    {
        string? sanitizedTempPath = null;
        try
        {
            var sanitizedToml = SanitizeTomlForPreviewInternal(rawToml, out var strippedCustomModules);

            sanitizedTempPath = Path.Combine(Path.GetTempPath(), $"tb_preview_{Guid.NewGuid():N}.toml");
            await File.WriteAllTextAsync(sanitizedTempPath, sanitizedToml, Utf8NoBom, cancellationToken).ConfigureAwait(false);

            var starshipExe = EnsureStarshipExecutable();
            var previewProjectDir = EnsurePreviewProjectDir();
            var escapedPath = previewProjectDir.Replace("\"", "\\\"");
            var args = $"prompt --status=0 --cmd-duration=2400 --path=\"{escapedPath}\"";
            var res = await RunStarshipCommandAsync(
                    starshipExe,
                    args,
                    sanitizedTempPath,
                    PreviewTimeout,
                    cancellationToken,
                    workingDirectory: previewProjectDir,
                    starshipLogLevel: "warn")
                .ConfigureAwait(false);

            var cleanStderr = StripAnsi(res.StandardError);
            var hasConfigError = cleanStderr.Contains("[ERROR]", StringComparison.OrdinalIgnoreCase) ||
                                 cleanStderr.Contains("Unable to parse", StringComparison.OrdinalIgnoreCase);

            var configWarnings = cleanStderr
                .Replace("\r\n", "\n")
                .Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                .Where(l => l.Contains("[WARN]", StringComparison.OrdinalIgnoreCase) &&
                            l.Contains("starship::config", StringComparison.OrdinalIgnoreCase))
                .ToList();

            if (res.ExitCode != 0 || string.IsNullOrEmpty(res.StandardOutput))
            {
                if (hasConfigError)
                {
                    return [[new PreviewSegment("Warning: Starship reported a config error in this TOML.", "#CF494C")]];
                }
                return [[new PreviewSegment("~/projects/app ❯ ", "#37E57B"), new PreviewSegment("ls", "#EDF2F4")]];
            }

            var parsed = AnsiPromptParser.Parse(res.StandardOutput, "#BAB7B6")
                .Select(line => line.ToList())
                .ToList();

            // Pangkas baris kosong di awal akibat add_newline = true agar preview tetap ringkas
            while (parsed.Count > 1 && parsed[0].All(s => string.IsNullOrWhiteSpace(s.Text)))
            {
                parsed.RemoveAt(0);
            }

            if (parsed.Count == 0)
            {
                parsed.Add([]);
            }
            parsed[^1].Add(new PreviewSegment("ls", "#EDF2F4"));

            if (strippedCustomModules)
            {
                parsed.Add([new PreviewSegment("Note: [custom.*] shell commands are disabled in preview for safety.", "#E5C07B")]);
            }

            if (hasConfigError)
            {
                parsed.Add([new PreviewSegment("Warning: Starship reported a config error in this TOML.", "#CF494C")]);
            }
            else if (configWarnings.Count > 0)
            {
                var firstSummary = configWarnings[0];
                const string prefix = "[WARN] - (starship::config):";
                var prefixIdx = firstSummary.IndexOf(prefix, StringComparison.OrdinalIgnoreCase);
                if (prefixIdx >= 0)
                {
                    firstSummary = firstSummary[(prefixIdx + prefix.Length)..].Trim();
                }

                parsed.Add([new PreviewSegment(
                    $"Warning: {configWarnings.Count} deprecated/unknown Starship config key(s) detected (e.g. {Truncate(firstSummary, 72)}).",
                    "#E5C07B")]);
            }

            return parsed;
        }
        finally
        {
            if (!string.IsNullOrEmpty(sanitizedTempPath))
            {
                try { if (File.Exists(sanitizedTempPath)) File.Delete(sanitizedTempPath); } catch { }
            }
        }
    }

    private string EnsurePreviewProjectDir()
    {
        var previewDir = Path.Combine(_paths.CacheDir, "preview-project");
        var gitDir = Path.Combine(previewDir, ".git");
        Directory.CreateDirectory(Path.Combine(gitDir, "objects"));
        Directory.CreateDirectory(Path.Combine(gitDir, "refs", "heads"));

        var headPath = Path.Combine(gitDir, "HEAD");
        if (!File.Exists(headPath))
        {
            File.WriteAllText(headPath, "ref: refs/heads/main\n", Utf8NoBom);
        }

        var configPath = Path.Combine(gitDir, "config");
        if (!File.Exists(configPath))
        {
            File.WriteAllText(configPath, "[core]\n\trepositoryformatversion = 0\n\tfilemode = false\n\tbare = false\n", Utf8NoBom);
        }

        var pkgPath = Path.Combine(previewDir, "package.json");
        if (!File.Exists(pkgPath))
        {
            File.WriteAllText(pkgPath, "{\"name\":\"app\",\"version\":\"1.0.0\"}\n", Utf8NoBom);
        }

        var pyprojectPath = Path.Combine(previewDir, "pyproject.toml");
        if (!File.Exists(pyprojectPath))
        {
            File.WriteAllText(pyprojectPath, "[project]\nname = \"app\"\n", Utf8NoBom);
        }

        return previewDir;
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
            // Ekstrak ke file sementara unik lalu pindahkan secara atomik untuk menghindari race condition
            var tempFile = Path.Combine(_paths.CacheDir, $"starship.{Guid.NewGuid():N}.tmp");
            try
            {
                File.WriteAllBytes(tempFile, _payload.ReadEntryBytes("bin/starship.exe"));
                File.Move(tempFile, cached, overwrite: true);
            }
            catch (IOException) when (File.Exists(cached))
            {
                // Thread lain sudah mengekstrak file yang sama secara bersamaan
            }
            finally
            {
                try { if (File.Exists(tempFile)) File.Delete(tempFile); } catch { }
            }
        }
        return cached;
    }

    private static async Task<CommandResult> RunStarshipCommandAsync(
        string starshipExe,
        string arguments,
        string starshipConfigPath,
        TimeSpan timeout,
        CancellationToken cancellationToken,
        string? workingDirectory = null,
        string starshipLogLevel = "error")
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
        if (!string.IsNullOrWhiteSpace(workingDirectory) && Directory.Exists(workingDirectory))
        {
            psi.WorkingDirectory = workingDirectory;
        }
        psi.Environment["STARSHIP_CONFIG"] = starshipConfigPath;
        psi.Environment["STARSHIP_SHELL"] = "cmd";
        psi.Environment["STARSHIP_LOG"] = starshipLogLevel;
        psi.Environment["TERM"] = "xterm-256color";
        psi.Environment.Remove("NO_COLOR");

        using var cts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        cts.CancelAfter(timeout);

        using var proc = new Process { StartInfo = psi };
        proc.Start();

        try
        {
            var stdoutTask = proc.StandardOutput.ReadToEndAsync(cts.Token);
            var stderrTask = proc.StandardError.ReadToEndAsync(cts.Token);
            await Task.WhenAll(stdoutTask, stderrTask, proc.WaitForExitAsync(cts.Token)).ConfigureAwait(false);

            return new CommandResult(proc.ExitCode, await stdoutTask, await stderrTask);
        }
        catch (OperationCanceledException)
        {
            try
            {
                if (!proc.HasExited)
                {
                    proc.Kill(entireProcessTree: true);
                }
            }
            catch
            {
                // Abaikan error saat menghentikan proses yang sudah keluar
            }

            if (!cancellationToken.IsCancellationRequested)
            {
                throw new TimeoutException($"Starship command timed out after {timeout.TotalSeconds:0} seconds.");
            }
            throw;
        }
    }

    private List<CustomPresetRecord> LoadRecords()
    {
        if (!File.Exists(_paths.CustomPresetsIndexPath)) return [];
        try
        {
            var json = File.ReadAllText(_paths.CustomPresetsIndexPath, Encoding.UTF8);
            var records = JsonSerializer.Deserialize<List<CustomPresetRecord>>(json);
            if (records is null)
            {
                throw new InvalidDataException("Custom preset index must contain a JSON array.");
            }
            return records;
        }
        catch (Exception ex) when (ex is JsonException or InvalidDataException or IOException or UnauthorizedAccessException)
        {
            var corruptPath = _paths.CustomPresetsIndexPath +
                $".corrupt-{DateTimeOffset.Now:yyyyMMddHHmmss}-{Guid.NewGuid():N}";
            try
            {
                File.Move(_paths.CustomPresetsIndexPath, corruptPath);
            }
            catch (Exception moveEx) when (moveEx is IOException or UnauthorizedAccessException)
            {
                throw new InvalidDataException(
                    $"Custom preset index is corrupt and could not be backed up safely: {_paths.CustomPresetsIndexPath}",
                    ex);
            }

            throw new InvalidDataException(
                $"Custom preset index is corrupt. It was preserved at: {corruptPath}",
                ex);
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

    private static string StripAnsi(string s) =>
        string.IsNullOrEmpty(s) ? string.Empty : AnsiEscapeRegex.Replace(s, string.Empty);

    private static string Truncate(string s, int max) =>
        s.Length <= max ? s : s[..(max - 1)] + "…";
}
