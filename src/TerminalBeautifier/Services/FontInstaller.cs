using System.IO;
using System.IO.Compression;
using System.Net.Http;
using TerminalBeautifier.Models;

namespace TerminalBeautifier.Services;

public sealed class FontInstaller
{
    private const string FontsRegistrySubKey = @"SOFTWARE\Microsoft\Windows NT\CurrentVersion\Fonts";
    private const long MaxFontZipBytes = 200L * 1024 * 1024;
    private static readonly HttpClient SharedHttpClient = CreateHttpClient();

    public static readonly (string FileName, string RegistryName)[] CoreFonts =
    [
        ("IoskeleyMonoNerdFont-Regular.ttf", "IoskeleyMono Nerd Font (TrueType)"),
        ("IoskeleyMonoNerdFont-Bold.ttf", "IoskeleyMono Nerd Font Bold (TrueType)"),
        ("IoskeleyMonoNerdFont-Italic.ttf", "IoskeleyMono Nerd Font Italic (TrueType)"),
        ("IoskeleyMonoNerdFont-BoldItalic.ttf", "IoskeleyMono Nerd Font Bold Italic (TrueType)")
    ];

    private readonly ISystemFacade _system;
    private readonly PathResolver _paths;
    private readonly PayloadExtractor _payload;

    public FontInstaller(ISystemFacade system, PathResolver paths, PayloadExtractor payload)
    {
        _system = system;
        _paths = paths;
        _payload = payload;
    }

    private static HttpClient CreateHttpClient()
    {
        var client = new HttpClient { Timeout = TimeSpan.FromSeconds(120) };
        client.DefaultRequestHeaders.UserAgent.ParseAdd($"TerminalBeautifier/{UpdateService.GetCurrentVersion()}");
        return client;
    }

    public string GetFontCacheDir(TerminalFontOption font) =>
        Path.Combine(_paths.CacheDir, "fonts", font.Id);

    public bool IsFontAlreadyInstalled() =>
        IsFontInstalled(TerminalFontOption.Catalog[0]);

    public bool IsFontInstalled(TerminalFontOption font)
    {
        var hklm = _system.GetHklmValues(FontsRegistrySubKey);
        var hkcu = _system.GetHkcuValues(FontsRegistrySubKey);

        foreach (var spec in font.CoreFiles)
        {
            var foundInHklm = hklm.ContainsKey(spec.RegistryName) ||
                hklm.Values.Any(v => v.EndsWith(spec.FileName, StringComparison.OrdinalIgnoreCase));
            var foundInHkcu = hkcu.ContainsKey(spec.RegistryName) ||
                hkcu.Values.Any(v => v.EndsWith(spec.FileName, StringComparison.OrdinalIgnoreCase));

            if (!foundInHklm && !foundInHkcu)
            {
                return false;
            }
        }
        return true;
    }

    public void Install(BackupManifest manifest, Action<string> log) =>
        InstallFromSources(
            TerminalFontOption.Catalog[0],
            spec => _payload.ReadEntryBytes($"fonts/{spec.FileName}"),
            manifest,
            log);

    public async Task InstallAsync(
        TerminalFontOption font,
        BackupManifest manifest,
        Action<string> log,
        CancellationToken cancellationToken = default)
    {
        if (IsFontInstalled(font))
        {
            log($"{font.FaceName} is already installed on this system. Skipping font install.");
            return;
        }

        if (font.IsBundled)
        {
            InstallFromSources(
                font,
                spec => _payload.ReadEntryBytes($"fonts/{spec.FileName}"),
                manifest,
                log);
            return;
        }

        var cacheDir = GetFontCacheDir(font);
        var hasAllCached = font.CoreFiles.All(spec => File.Exists(Path.Combine(cacheDir, spec.FileName)));
        if (!hasAllCached)
        {
            await DownloadAndCacheFontAsync(font, cacheDir, log, cancellationToken).ConfigureAwait(false);
        }
        else
        {
            log($"Using cached {font.FaceName} files.");
        }

        InstallFromSources(
            font,
            spec => File.ReadAllBytes(Path.Combine(cacheDir, spec.FileName)),
            manifest,
            log);
    }

    private void InstallFromSources(
        TerminalFontOption font,
        Func<FontFileSpec, byte[]> readFontBytes,
        BackupManifest manifest,
        Action<string> log)
    {
        if (IsFontInstalled(font))
        {
            log($"{font.FaceName} is already installed on this system. Skipping font install.");
            return;
        }

        Directory.CreateDirectory(_paths.UserFontsDir);
        var installedAny = false;

        foreach (var spec in font.CoreFiles)
        {
            var destPath = Path.Combine(_paths.UserFontsDir, spec.FileName);
            if (!File.Exists(destPath))
            {
                var bytes = readFontBytes(spec);
                File.WriteAllBytes(destPath, bytes);
            }

            if (!_system.HkcuValueExists(FontsRegistrySubKey, spec.RegistryName))
            {
                _system.SetHkcuString(FontsRegistrySubKey, spec.RegistryName, destPath);
                if (!manifest.InstalledFonts.Any(f =>
                        string.Equals(f.RegistryValueName, spec.RegistryName, StringComparison.OrdinalIgnoreCase)))
                {
                    manifest.InstalledFonts.Add(new InstalledFontEntry
                    {
                        RegistryValueName = spec.RegistryName,
                        FilePath = destPath
                    });
                }
                installedAny = true;
            }

            _system.RegisterFontResource(destPath);
        }

        if (installedAny)
        {
            _system.BroadcastFontChange();
            log($"Installed {font.FaceName} ({font.CoreFiles.Count} styles) for current user.");
        }
        else
        {
            log($"{font.FaceName} is already registered in HKCU.");
        }
    }

    private static async Task DownloadAndCacheFontAsync(
        TerminalFontOption font,
        string cacheDir,
        Action<string> log,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(font.DownloadUrl))
        {
            throw new InvalidOperationException($"No download URL configured for font '{font.DisplayName}'.");
        }

        log($"Downloading {font.FaceName} from Nerd Fonts releases...");
        Directory.CreateDirectory(cacheDir);
        var tempZipPath = Path.Combine(Path.GetTempPath(), $"tb_font_{font.Id}_{Guid.NewGuid():N}.zip");

        try
        {
            using (var response = await SharedHttpClient.GetAsync(font.DownloadUrl, HttpCompletionOption.ResponseHeadersRead, cancellationToken)
                       .ConfigureAwait(false))
            {
                if (!response.IsSuccessStatusCode)
                {
                    throw new InvalidOperationException(
                        $"Failed to download {font.FaceName} (HTTP {(int)response.StatusCode} {response.ReasonPhrase}).");
                }

                if (response.Content.Headers.ContentLength is > MaxFontZipBytes)
                {
                    throw new InvalidOperationException($"Font archive for {font.FaceName} exceeds the 200 MB size limit.");
                }

                await using var remote = await response.Content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false);
                await using var local = new FileStream(tempZipPath, FileMode.Create, FileAccess.Write, FileShare.None, 81920, useAsync: true);
                var buffer = new byte[81920];
                long totalRead = 0;
                int read;
                while ((read = await remote.ReadAsync(buffer, cancellationToken).ConfigureAwait(false)) > 0)
                {
                    totalRead += read;
                    if (totalRead > MaxFontZipBytes)
                    {
                        throw new InvalidOperationException($"Font archive for {font.FaceName} exceeds the 200 MB size limit.");
                    }
                    await local.WriteAsync(buffer.AsMemory(0, read), cancellationToken).ConfigureAwait(false);
                }
            }

            using var archive = ZipFile.OpenRead(tempZipPath);
            foreach (var spec in font.CoreFiles)
            {
                var entry = FindFontEntry(archive, font, spec);
                if (entry is null)
                {
                    throw new InvalidOperationException(
                        $"Expected font file '{spec.FileName}' was not found inside the downloaded {font.FaceName} archive.");
                }

                var destFile = Path.Combine(cacheDir, spec.FileName);
                var tempExtract = destFile + $".{Guid.NewGuid():N}.tmp";
                try
                {
                    entry.ExtractToFile(tempExtract, overwrite: true);
                    File.Move(tempExtract, destFile, overwrite: true);
                }
                finally
                {
                    try { if (File.Exists(tempExtract)) File.Delete(tempExtract); } catch { }
                }
            }

            log($"Downloaded and cached {font.FaceName} ({font.CoreFiles.Count} core styles).");
        }
        finally
        {
            try { if (File.Exists(tempZipPath)) File.Delete(tempZipPath); } catch { }
        }
    }

    private static ZipArchiveEntry? FindFontEntry(ZipArchive archive, TerminalFontOption font, FontFileSpec spec)
    {
        var exact = archive.Entries.FirstOrDefault(e =>
            string.Equals(Path.GetFileName(e.FullName), spec.FileName, StringComparison.OrdinalIgnoreCase));
        if (exact is not null) return exact;

        var dashIdx = spec.FileName.LastIndexOf('-');
        if (dashIdx < 0) return null;
        var styleSuffix = spec.FileName[dashIdx..]; // e.g. "-Regular.ttf"

        return archive.Entries.FirstOrDefault(e =>
        {
            var fileName = Path.GetFileName(e.FullName);
            if (!fileName.EndsWith(styleSuffix, StringComparison.OrdinalIgnoreCase)) return false;
            if (!fileName.StartsWith(font.FilePrefix, StringComparison.OrdinalIgnoreCase)) return false;
            var remainder = fileName[font.FilePrefix.Length..];
            return !remainder.StartsWith("Mono", StringComparison.OrdinalIgnoreCase) &&
                   !remainder.StartsWith("Propo", StringComparison.OrdinalIgnoreCase);
        });
    }

    public void Uninstall(BackupManifest manifest, Action<string> log)
    {
        if (manifest.InstalledFonts.Count == 0)
        {
            return;
        }

        foreach (var font in manifest.InstalledFonts)
        {
            _system.UnregisterFontResource(font.FilePath);
            _system.DeleteHkcuValue(FontsRegistrySubKey, font.RegistryValueName);

            try
            {
                if (File.Exists(font.FilePath))
                {
                    File.Delete(font.FilePath);
                }
            }
            catch (IOException)
            {
                log($"Note: font file '{Path.GetFileName(font.FilePath)}' is currently locked by GDI; registry entry removed.");
            }
        }

        _system.BroadcastFontChange();
        log("Removed fonts installed by TerminalBeautifier.");
    }
}
