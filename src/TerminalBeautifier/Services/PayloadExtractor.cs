using System.IO;
using System.IO.Compression;
using System.Reflection;
using System.Text;

namespace TerminalBeautifier.Services;

public sealed class PayloadExtractor
{
    public const string ResourceName = "TerminalBeautifier.Assets.payload.zip";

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
        using var stream = OpenPayloadStream();
        using var zip = new ZipArchive(stream, ZipArchiveMode.Read);
        return zip.Entries
            .Where(e => !string.IsNullOrEmpty(e.Name))
            .Select(e => e.FullName.Replace('\\', '/'))
            .ToList();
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
        Directory.CreateDirectory(destinationDir);

        using var stream = OpenPayloadStream();
        using var zip = new ZipArchive(stream, ZipArchiveMode.Read);

        foreach (var entry in zip.Entries)
        {
            if (string.IsNullOrEmpty(entry.Name)) continue;

            var full = entry.FullName.Replace('\\', '/');
            if (!full.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)) continue;

            var relativePath = full[prefix.Length..].Replace('/', Path.DirectorySeparatorChar);
            var destPath = Path.GetFullPath(Path.Combine(destinationDir, relativePath));
            var rootFull = Path.GetFullPath(destinationDir);
            if (!destPath.StartsWith(rootFull, StringComparison.OrdinalIgnoreCase))
            {
                throw new InvalidOperationException($"Invalid zip entry path: {full}");
            }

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
    }
}
