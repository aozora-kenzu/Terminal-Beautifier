using System.Diagnostics;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace TerminalBeautifier.Services;

public sealed record UpdateCheckResult(
    bool IsUpdateAvailable,
    string CurrentVersion,
    string LatestVersion,
    string? DownloadUrl,
    string? AssetName,
    string? ReleaseUrl,
    string StatusMessage,
    bool IsError = false,
    string? ExpectedSha256 = null);

public sealed class UpdateService
{
    public const string RepoOwner = "aozora-kenzu";
    public const string RepoName = "Terminal-Beautifier";
    public const string GitHubRepoUrl = "https://github.com/aozora-kenzu/Terminal-Beautifier";
    public const string TelegramUrl = "https://t.me/AozoraKZ";
    public const string WebsiteUrl = "https://botsec.dev";
    public const string EmailAddress = "aozora@botsec.dev";
    public const string LatestReleaseApiUrl = "https://api.github.com/repos/aozora-kenzu/Terminal-Beautifier/releases/latest";

    private static readonly UTF8Encoding Utf8NoBom = new(encoderShouldEmitUTF8Identifier: false);
    private static readonly HttpClient SharedHttpClient = CreateHttpClient();

    private static HttpClient CreateHttpClient()
    {
        var client = new HttpClient { Timeout = TimeSpan.FromSeconds(15) };
        client.DefaultRequestHeaders.UserAgent.ParseAdd($"TerminalBeautifier/{GetCurrentVersion()}");
        client.DefaultRequestHeaders.Accept.ParseAdd("application/vnd.github+json");
        return client;
    }

    public static string GetCurrentVersion()
    {
        var ver = Assembly.GetExecutingAssembly().GetName().Version;
        if (ver is null) return "1.0.0";
        return $"{ver.Major}.{ver.Minor}.{Math.Max(0, ver.Build)}";
    }

    public async Task<UpdateCheckResult> CheckForUpdateAsync(CancellationToken cancellationToken = default)
    {
        var current = GetCurrentVersion();
        try
        {
            using var response = await SharedHttpClient.GetAsync(LatestReleaseApiUrl, cancellationToken).ConfigureAwait(false);

            if (response.StatusCode == HttpStatusCode.NotFound)
            {
                return new UpdateCheckResult(
                    IsUpdateAvailable: false,
                    CurrentVersion: current,
                    LatestVersion: current,
                    DownloadUrl: null,
                    AssetName: null,
                    ReleaseUrl: GitHubRepoUrl,
                    StatusMessage: $"No GitHub releases published yet · Current version v{current}",
                    IsError: false);
            }

            if (!response.IsSuccessStatusCode)
            {
                return new UpdateCheckResult(
                    IsUpdateAvailable: false,
                    CurrentVersion: current,
                    LatestVersion: current,
                    DownloadUrl: null,
                    AssetName: null,
                    ReleaseUrl: GitHubRepoUrl,
                    StatusMessage: $"Update check failed (HTTP {(int)response.StatusCode})",
                    IsError: true);
            }

            var json = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
            return ParseLatestReleaseJson(json, current);
        }
        catch (OperationCanceledException)
        {
            return new UpdateCheckResult(false, current, current, null, null, GitHubRepoUrl, "Update check timed out.", IsError: true);
        }
        catch (Exception ex)
        {
            return new UpdateCheckResult(false, current, current, null, null, GitHubRepoUrl, $"Unable to check updates: {ex.Message}", IsError: true);
        }
    }

    public static UpdateCheckResult ParseLatestReleaseJson(string json, string currentVersion)
    {
        using var doc = JsonDocument.Parse(json);
        var root = doc.RootElement;

        var rawTag = root.TryGetProperty("tag_name", out var tagProp) ? tagProp.GetString() : null;
        var htmlUrl = root.TryGetProperty("html_url", out var urlProp) ? urlProp.GetString() : GitHubRepoUrl;
        var latestVersion = NormalizeVersion(rawTag) ?? currentVersion;

        string? preferredUrl = null;
        string? preferredName = null;
        string? preferredSha256 = null;
        string? fallbackUrl = null;
        string? fallbackName = null;
        string? fallbackSha256 = null;

        if (root.TryGetProperty("assets", out var assetsProp) && assetsProp.ValueKind == JsonValueKind.Array)
        {
            foreach (var asset in assetsProp.EnumerateArray())
            {
                var name = asset.TryGetProperty("name", out var n) ? n.GetString() : null;
                var dl = asset.TryGetProperty("browser_download_url", out var u) ? u.GetString() : null;
                var rawDigest = asset.TryGetProperty("digest", out var d) && d.ValueKind == JsonValueKind.String
                    ? d.GetString()
                    : null;
                var sha256 = ParseSha256Digest(rawDigest);

                if (string.IsNullOrWhiteSpace(name) || string.IsNullOrWhiteSpace(dl)) continue;
                if (!name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) continue;

                if (name.Contains("TerminalBeautifier", StringComparison.OrdinalIgnoreCase))
                {
                    preferredUrl = dl;
                    preferredName = name;
                    preferredSha256 = sha256;
                    break;
                }

                if (fallbackUrl is null)
                {
                    fallbackUrl = dl;
                    fallbackName = name;
                    fallbackSha256 = sha256;
                }
            }
        }

        var chosenUrl = preferredUrl ?? fallbackUrl;
        var chosenName = preferredName ?? fallbackName;
        var chosenSha256 = preferredUrl is not null ? preferredSha256 : fallbackSha256;

        if (CompareSemVer(latestVersion, currentVersion) > 0)
        {
            var msg = chosenUrl is not null
                ? $"Update available: v{latestVersion} (Current v{currentVersion})"
                : $"Release v{latestVersion} found on GitHub (no .exe asset attached)";
            return new UpdateCheckResult(
                IsUpdateAvailable: chosenUrl is not null,
                CurrentVersion: currentVersion,
                LatestVersion: latestVersion,
                DownloadUrl: chosenUrl,
                AssetName: chosenName,
                ReleaseUrl: htmlUrl,
                StatusMessage: msg,
                IsError: false,
                ExpectedSha256: chosenUrl is not null ? chosenSha256 : null);
        }

        return new UpdateCheckResult(
            IsUpdateAvailable: false,
            CurrentVersion: currentVersion,
            LatestVersion: latestVersion,
            DownloadUrl: null,
            AssetName: null,
            ReleaseUrl: htmlUrl,
            StatusMessage: $"You are on the latest version (v{currentVersion})",
            IsError: false);
    }

    public async Task<string> DownloadUpdateAsync(
        string downloadUrl,
        string currentExePath,
        IProgress<int>? progress = null,
        CancellationToken cancellationToken = default,
        string? expectedSha256 = null)
    {
        if (string.IsNullOrWhiteSpace(currentExePath) || !currentExePath.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException("Self-update is only supported when running from the packaged .exe binary.");
        }

        var exeDir = Path.GetDirectoryName(currentExePath);
        if (string.IsNullOrWhiteSpace(exeDir) || !IsDirectoryWritable(exeDir))
        {
            throw new InvalidOperationException($"Cannot update in place because the application folder is read-only: {exeDir}");
        }

        var stagedPath = currentExePath + ".update.tmp";
        if (File.Exists(stagedPath))
        {
            File.Delete(stagedPath);
        }

        try
        {
            using var response = await SharedHttpClient.GetAsync(downloadUrl, HttpCompletionOption.ResponseHeadersRead, cancellationToken)
                .ConfigureAwait(false);
            response.EnsureSuccessStatusCode();

            var totalBytes = response.Content.Headers.ContentLength ?? -1L;
            long totalRead = 0;

            await using (var remoteStream = await response.Content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false))
            await using (var localStream = new FileStream(stagedPath, FileMode.Create, FileAccess.Write, FileShare.None, 81920, useAsync: true))
            {
                var buffer = new byte[81920];
                int read;
                while ((read = await remoteStream.ReadAsync(buffer, cancellationToken).ConfigureAwait(false)) > 0)
                {
                    await localStream.WriteAsync(buffer.AsMemory(0, read), cancellationToken).ConfigureAwait(false);
                    totalRead += read;
                    if (totalBytes > 0)
                    {
                        var pct = (int)Math.Clamp((totalRead * 100L) / totalBytes, 0, 100);
                        progress?.Report(pct);
                    }
                }
            }

            if (totalBytes > 0 && totalRead != totalBytes)
            {
                throw new InvalidOperationException(
                    $"Downloaded update file is incomplete ({totalRead} of {totalBytes} bytes received). Please try again.");
            }

            // Validasi header Windows PE ("MZ") dan digest SHA-256 (jika tersedia dari GitHub Release)
            var header = new byte[2];
            await using (var verifyStream = File.OpenRead(stagedPath))
            {
                if (verifyStream.Length < 1024 || await verifyStream.ReadAsync(header, cancellationToken).ConfigureAwait(false) < 2 ||
                    header[0] != (byte)'M' || header[1] != (byte)'Z')
                {
                    throw new InvalidOperationException("Downloaded update file is not a valid Windows executable.");
                }

                if (!string.IsNullOrWhiteSpace(expectedSha256))
                {
                    verifyStream.Position = 0;
                    var hashBytes = await SHA256.HashDataAsync(verifyStream, cancellationToken).ConfigureAwait(false);
                    var actualSha256 = Convert.ToHexString(hashBytes).ToLowerInvariant();
                    var normalizedExpected = ParseSha256Digest(expectedSha256);
                    if (normalizedExpected is null || !string.Equals(actualSha256, normalizedExpected, StringComparison.OrdinalIgnoreCase))
                    {
                        throw new InvalidOperationException(
                            "Downloaded update failed SHA-256 integrity verification. Aborting update.");
                    }
                }
            }

            progress?.Report(100);
            return stagedPath;
        }
        catch
        {
            try
            {
                if (File.Exists(stagedPath)) File.Delete(stagedPath);
            }
            catch
            {
                // Abaikan error saat membersihkan file sementara yang gagal
            }
            throw;
        }
    }

    public static string BuildUpdaterScript(int currentPid, string currentExePath, string stagedExePath)
    {
        var safeOldExe = EscapeBatchValue(currentExePath, nameof(currentExePath));
        var safeNewExe = EscapeBatchValue(stagedExePath, nameof(stagedExePath));

        return string.Join("\r\n",
        [
            "@echo off",
            "chcp 65001 >NUL",
            "setlocal",
            $"set \"TARGET_PID={currentPid}\"",
            $"set \"OLD_EXE={safeOldExe}\"",
            $"set \"NEW_EXE={safeNewExe}\"",
            "",
            "set /a WAIT_RETRIES=0",
            ":wait_exit",
            "tasklist /FI \"PID eq %TARGET_PID%\" 2>NUL | find /I \"%TARGET_PID%\" >NUL",
            "if not errorlevel 1 (",
            "    set /a WAIT_RETRIES+=1",
            "    if %WAIT_RETRIES% GEQ 30 goto end_fail",
            "    timeout /t 1 /nobreak >NUL",
            "    goto wait_exit",
            ")",
            "",
            "set /a RETRIES=0",
            ":replace_exe",
            "move /Y \"%NEW_EXE%\" \"%OLD_EXE%\" >NUL 2>&1",
            "if errorlevel 1 (",
            "    set /a RETRIES+=1",
            "    if %RETRIES% GEQ 10 goto end_fail",
            "    timeout /t 1 /nobreak >NUL",
            "    goto replace_exe",
            ")",
            "",
            "start \"\" \"%OLD_EXE%\"",
            ":end_fail",
            "del \"%~f0\" >NUL 2>&1"
        ]);
    }

    public void LaunchUpdaterAndRestart(string currentExePath, string stagedExePath)
    {
        var pid = Environment.ProcessId;
        var scriptPath = Path.Combine(Path.GetTempPath(), $"TerminalBeautifier_Updater_{pid}.cmd");
        var scriptContent = BuildUpdaterScript(pid, currentExePath, stagedExePath);
        File.WriteAllText(scriptPath, scriptContent, Utf8NoBom);

        var psi = new ProcessStartInfo
        {
            FileName = "cmd.exe",
            Arguments = $"/c \"{scriptPath}\"",
            UseShellExecute = false,
            CreateNoWindow = true,
            WindowStyle = ProcessWindowStyle.Hidden
        };
        Process.Start(psi);
    }

    public static int CompareSemVer(string a, string b)
    {
        var va = ParseVersionParts(a);
        var vb = ParseVersionParts(b);
        for (var i = 0; i < 3; i++)
        {
            if (va[i] != vb[i]) return va[i].CompareTo(vb[i]);
        }
        return 0;
    }

    private static string? ParseSha256Digest(string? digest)
    {
        if (string.IsNullOrWhiteSpace(digest)) return null;
        var trimmed = digest.Trim();
        if (trimmed.StartsWith("sha256:", StringComparison.OrdinalIgnoreCase))
        {
            trimmed = trimmed["sha256:".Length..].Trim();
        }
        if (trimmed.Length == 64 && trimmed.All(Uri.IsHexDigit))
        {
            return trimmed.ToLowerInvariant();
        }
        return null;
    }

    private static string EscapeBatchValue(string path, string paramName)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            throw new ArgumentException("Executable path cannot be empty.", paramName);
        }

        if (path.IndexOfAny(['\r', '\n', '"']) >= 0)
        {
            throw new ArgumentException("Executable path contains unsupported characters for updater script.", paramName);
        }

        // Di file batch, karakter '%' harus digandakan menjadi '%%' agar tidak diekspansi sebagai variabel env
        return path.Replace("%", "%%", StringComparison.Ordinal);
    }

    private static bool IsDirectoryWritable(string dir)
    {
        if (string.IsNullOrWhiteSpace(dir) || !Directory.Exists(dir)) return false;
        var probe = Path.Combine(dir, $".tb_update_probe_{Guid.NewGuid():N}.tmp");
        try
        {
            using (File.Create(probe)) { }
            return true;
        }
        catch
        {
            return false;
        }
        finally
        {
            try { if (File.Exists(probe)) File.Delete(probe); } catch { }
        }
    }

    private static string? NormalizeVersion(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw)) return null;
        var s = raw.Trim();
        if (s.StartsWith("v", StringComparison.OrdinalIgnoreCase)) s = s[1..];
        var dash = s.IndexOf('-');
        if (dash > 0) s = s[..dash];
        var parts = ParseVersionParts(s);
        return $"{parts[0]}.{parts[1]}.{parts[2]}";
    }

    private static int[] ParseVersionParts(string s)
    {
        var clean = s.Trim().TrimStart('v', 'V');
        var dash = clean.IndexOf('-');
        if (dash > 0) clean = clean[..dash];
        var segments = clean.Split('.');
        var result = new int[3];
        for (var i = 0; i < Math.Min(3, segments.Length); i++)
        {
            if (int.TryParse(segments[i], out var n)) result[i] = n;
        }
        return result;
    }
}
