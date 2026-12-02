using System.IO;
using TerminalBeautifier.Models;

namespace TerminalBeautifier.Services;

public sealed class FontInstaller
{
    private const string FontsRegistrySubKey = @"SOFTWARE\Microsoft\Windows NT\CurrentVersion\Fonts";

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

    public bool IsFontAlreadyInstalled()
    {
        var hklm = _system.GetHklmValues(FontsRegistrySubKey);
        var hkcu = _system.GetHkcuValues(FontsRegistrySubKey);

        foreach (var (fileName, regName) in CoreFonts)
        {
            var foundInHklm = hklm.ContainsKey(regName) ||
                hklm.Values.Any(v => v.EndsWith(fileName, StringComparison.OrdinalIgnoreCase));
            var foundInHkcu = hkcu.ContainsKey(regName) ||
                hkcu.Values.Any(v => v.EndsWith(fileName, StringComparison.OrdinalIgnoreCase));

            if (!foundInHklm && !foundInHkcu)
            {
                return false;
            }
        }
        return true;
    }

    public void Install(BackupManifest manifest, Action<string> log)
    {
        if (IsFontAlreadyInstalled())
        {
            log("IoskeleyMono Nerd Font is already installed on this system. Skipping font install.");
            return;
        }

        Directory.CreateDirectory(_paths.UserFontsDir);
        var installedAny = false;

        foreach (var (fileName, regName) in CoreFonts)
        {
            var destPath = Path.Combine(_paths.UserFontsDir, fileName);
            if (!File.Exists(destPath))
            {
                var bytes = _payload.ReadEntryBytes($"fonts/{fileName}");
                File.WriteAllBytes(destPath, bytes);
            }

            if (!_system.HkcuValueExists(FontsRegistrySubKey, regName))
            {
                _system.SetHkcuString(FontsRegistrySubKey, regName, destPath);
                manifest.InstalledFonts.Add(new InstalledFontEntry
                {
                    RegistryValueName = regName,
                    FilePath = destPath
                });
                installedAny = true;
            }

            _system.RegisterFontResource(destPath);
        }

        if (installedAny)
        {
            _system.BroadcastFontChange();
            log("Installed IoskeleyMono Nerd Font (4 core styles) for current user.");
        }
        else
        {
            log("IoskeleyMono Nerd Font is already registered in HKCU.");
        }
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
