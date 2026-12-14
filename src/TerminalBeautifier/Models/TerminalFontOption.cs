namespace TerminalBeautifier.Models;

public sealed record FontFileSpec(string FileName, string RegistryName);

public sealed record TerminalFontOption(
    string Id,
    string DisplayName,
    string FaceName,
    bool IsBundled,
    string? DownloadUrl,
    string FilePrefix,
    IReadOnlyList<FontFileSpec> CoreFiles)
{
    public const string DefaultId = "ioskeley-mono";

    public static IReadOnlyList<TerminalFontOption> Catalog { get; } =
    [
        new(
            Id: DefaultId,
            DisplayName: "IoskeleyMono Nerd Font",
            FaceName: "IoskeleyMono Nerd Font",
            IsBundled: true,
            DownloadUrl: null,
            FilePrefix: "IoskeleyMonoNerdFont",
            CoreFiles:
            [
                new("IoskeleyMonoNerdFont-Regular.ttf", "IoskeleyMono Nerd Font (TrueType)"),
                new("IoskeleyMonoNerdFont-Bold.ttf", "IoskeleyMono Nerd Font Bold (TrueType)"),
                new("IoskeleyMonoNerdFont-Italic.ttf", "IoskeleyMono Nerd Font Italic (TrueType)"),
                new("IoskeleyMonoNerdFont-BoldItalic.ttf", "IoskeleyMono Nerd Font Bold Italic (TrueType)")
            ]),

        new(
            Id: "jetbrains-mono",
            DisplayName: "JetBrainsMono Nerd Font",
            FaceName: "JetBrainsMono Nerd Font",
            IsBundled: false,
            DownloadUrl: "https://github.com/ryanoasis/nerd-fonts/releases/latest/download/JetBrainsMono.zip",
            FilePrefix: "JetBrainsMonoNerdFont",
            CoreFiles:
            [
                new("JetBrainsMonoNerdFont-Regular.ttf", "JetBrainsMono Nerd Font (TrueType)"),
                new("JetBrainsMonoNerdFont-Bold.ttf", "JetBrainsMono Nerd Font Bold (TrueType)"),
                new("JetBrainsMonoNerdFont-Italic.ttf", "JetBrainsMono Nerd Font Italic (TrueType)"),
                new("JetBrainsMonoNerdFont-BoldItalic.ttf", "JetBrainsMono Nerd Font Bold Italic (TrueType)")
            ]),

        new(
            Id: "fira-code",
            DisplayName: "FiraCode Nerd Font",
            FaceName: "FiraCode Nerd Font",
            IsBundled: false,
            DownloadUrl: "https://github.com/ryanoasis/nerd-fonts/releases/latest/download/FiraCode.zip",
            FilePrefix: "FiraCodeNerdFont",
            CoreFiles:
            [
                new("FiraCodeNerdFont-Regular.ttf", "FiraCode Nerd Font (TrueType)"),
                new("FiraCodeNerdFont-Bold.ttf", "FiraCode Nerd Font Bold (TrueType)")
            ]),

        new(
            Id: "cascadia-code",
            DisplayName: "CaskaydiaCove Nerd Font (Cascadia)",
            FaceName: "CaskaydiaCove Nerd Font",
            IsBundled: false,
            DownloadUrl: "https://github.com/ryanoasis/nerd-fonts/releases/latest/download/CascadiaCode.zip",
            FilePrefix: "CaskaydiaCoveNerdFont",
            CoreFiles:
            [
                new("CaskaydiaCoveNerdFont-Regular.ttf", "CaskaydiaCove Nerd Font (TrueType)"),
                new("CaskaydiaCoveNerdFont-Bold.ttf", "CaskaydiaCove Nerd Font Bold (TrueType)"),
                new("CaskaydiaCoveNerdFont-Italic.ttf", "CaskaydiaCove Nerd Font Italic (TrueType)"),
                new("CaskaydiaCoveNerdFont-BoldItalic.ttf", "CaskaydiaCove Nerd Font Bold Italic (TrueType)")
            ]),

        new(
            Id: "meslo",
            DisplayName: "MesloLGS Nerd Font",
            FaceName: "MesloLGS Nerd Font",
            IsBundled: false,
            DownloadUrl: "https://github.com/ryanoasis/nerd-fonts/releases/latest/download/Meslo.zip",
            FilePrefix: "MesloLGSNerdFont",
            CoreFiles:
            [
                new("MesloLGSNerdFont-Regular.ttf", "MesloLGS Nerd Font (TrueType)"),
                new("MesloLGSNerdFont-Bold.ttf", "MesloLGS Nerd Font Bold (TrueType)"),
                new("MesloLGSNerdFont-Italic.ttf", "MesloLGS Nerd Font Italic (TrueType)"),
                new("MesloLGSNerdFont-BoldItalic.ttf", "MesloLGS Nerd Font Bold Italic (TrueType)")
            ]),

        new(
            Id: "hack",
            DisplayName: "Hack Nerd Font",
            FaceName: "Hack Nerd Font",
            IsBundled: false,
            DownloadUrl: "https://github.com/ryanoasis/nerd-fonts/releases/latest/download/Hack.zip",
            FilePrefix: "HackNerdFont",
            CoreFiles:
            [
                new("HackNerdFont-Regular.ttf", "Hack Nerd Font (TrueType)"),
                new("HackNerdFont-Bold.ttf", "Hack Nerd Font Bold (TrueType)"),
                new("HackNerdFont-Italic.ttf", "Hack Nerd Font Italic (TrueType)"),
                new("HackNerdFont-BoldItalic.ttf", "Hack Nerd Font Bold Italic (TrueType)")
            ])
    ];

    public static TerminalFontOption GetById(string? id) =>
        Catalog.FirstOrDefault(f => string.Equals(f.Id, id, StringComparison.OrdinalIgnoreCase))
        ?? Catalog[0];
}
