using System.IO;
using System.IO.Compression;
using System.Reflection;
using System.Text;

namespace TerminalBeautifier.Services;

public sealed class PayloadExtractor
{
    public const string ResourceName = "TerminalBeautifier.Assets.payload.zip";

    private IReadOnlyList<string>? _cachedEntries;

    private Stream OpenPayloadStream()
    {
        var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream(ResourceName);
        if (stream is null)
        {
            throw new InvalidOperationException($"Embedded payload '{ResourceName}' was not found inside the executable.");
        }
        return stream;
    }

    public IReadOnlyList<string> ListEntries()
    {
        if (_cachedEntries is not null)
        {
            return _cachedEntries;
        }

        using var stream = OpenPayloadStream();
        using var zip = new ZipArchive(stream, ZipArchiveMode.Read);
        _cachedEntries = zip.Entries
            .Where(e => !string.IsNullOrEmpty(e.Name))
            .Select(e => e.FullName.Replace('\\', '/'))
            .ToList();
        return _cachedEntries;
    }

    /// <summary>
    /// Mendeteksi versi modul Terminal-Icons yang dikemas di dalam payload.zip
    /// (mis. "0.11.0" dari entri "modules/Terminal-Icons/0.11.0/Terminal-Icons.psd1").
    /// </summary>
    public string? DetectTerminalIconsVersion()
    {
        const string prefix = "modules/Terminal-Icons/";
        foreach (var entry in ListEntries())
        {
            if (!entry.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)) continue;
            var rest = entry[prefix.Length..];
            var slashIdx = rest.IndexOf('/');
            if (slashIdx > 0)
            {
                return rest[..slashIdx];
            }
        }
        return null;
    }

    public byte[] ReadEntryBytes(string entryPath)
    {
        var normalized = entryPath.Replace('\\', '/').TrimStart('/');
        using var stream = OpenPayloadStream();
        using var zip = new ZipArchive(stream, ZipArchiveMode.Read);
        var entry = zip.Entries.FirstOrDefault(e =>
            string.Equals(e.FullName.Replace('\\', '/'), normalized, StringComparison.OrdinalIgnoreCase))
            ?? throw new FileNotFoundException($"Payload entry '{normalized}' was not found.");

        using var entryStream = entry.Open();
        using var ms = new MemoryStream();
        entryStream.CopyTo(ms);
        return ms.ToArray();
    }

    public string ReadEntryUtf8(string entryPath) =>
        Encoding.UTF8.GetString(ReadEntryBytes(entryPath));

    public void ExtractDirectory(string zipPrefix, string destinationDir, bool overwrite = true)
    {
        var prefix = zipPrefix.Replace('\\', '/').Trim('/') + "/";
        var rootFull = Path.GetFullPath(destinationDir);
        var rootPrefix = rootFull.EndsWith(Path.DirectorySeparatorChar)
            ? rootFull
            : rootFull + Path.DirectorySeparatorChar;

        using var stream = OpenPayloadStream();
        using var zip = new ZipArchive(stream, ZipArchiveMode.Read);

        var matchedCount = 0;

        foreach (var entry in zip.Entries)
        {
            if (string.IsNullOrEmpty(entry.Name)) continue;

            var full = entry.FullName.Replace('\\', '/');
            if (!full.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)) continue;

            var relativePath = full[prefix.Length..].Replace('/', Path.DirectorySeparatorChar);
            var destPath = Path.GetFullPath(Path.Combine(rootFull, relativePath));
            if (!destPath.StartsWith(rootPrefix, StringComparison.OrdinalIgnoreCase))
            {
                throw new InvalidOperationException($"Invalid zip entry path: {full}");
            }

            if (matchedCount == 0)
            {
                Directory.CreateDirectory(rootFull);
            }
            matchedCount++;

            var parentDir = Path.GetDirectoryName(destPath);
            if (!string.IsNullOrEmpty(parentDir))
            {
                Directory.CreateDirectory(parentDir);
            }

            if (!overwrite && File.Exists(destPath))
            {
                continue;
            }

            try
            {
                entry.ExtractToFile(destPath, overwrite);
            }
            catch (IOException ex) when (File.Exists(destPath))
            {
                throw new IOException(
                    $"File '{destPath}' is currently locked by another process (close any running CMD/PowerShell windows and try again): {ex.Message}",
                    ex);
            }
        }

        if (matchedCount == 0)
        {
            throw new DirectoryNotFoundException($"No payload entries matched prefix '{prefix}'.");
        }
    }
}
