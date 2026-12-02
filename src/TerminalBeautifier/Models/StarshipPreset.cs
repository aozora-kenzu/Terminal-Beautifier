namespace TerminalBeautifier.Models;

public sealed record PreviewSegment(
    string Text,
    string ForegroundHex,
    string? BackgroundHex = null,
    bool IsBold = false);

public sealed class CustomPresetRecord
{
    public string Id { get; set; } = string.Empty;
    public string DisplayName { get; set; } = string.Empty;
    public string Tagline { get; set; } = string.Empty;
    public string Description { get; set; } = string.Empty;
    public string SourceLabel { get; set; } = string.Empty;
    public string AccentHex { get; set; } = "#3B82F6";
    public string TomlFileName { get; set; } = string.Empty;
}

public sealed record StarshipPreset(
    string Id,
    string DisplayName,
    string Tagline,
    string Description,
    string? ZipEntryPath,
    string AccentHex,
    IReadOnlyList<IReadOnlyList<PreviewSegment>> PreviewLines,
    bool IsCustom = false,
    string? CustomTomlPath = null)
{
    public static IReadOnlyList<StarshipPreset> Catalog { get; } =
    [
        new(
            Id: "custom-default",
            DisplayName: "My Setup (Default)",
            Tagline: "Your original setup — 2-line, clean & crisp contrast",
            Description: "Uses your exact starship.toml configuration: 2-line prompt (╭╴ ... ╰─), cyan/mint/orange palette, git branch, command duration, and Python/Conda/Node.js badges.",
            ZipEntryPath: "presets/custom-default.toml",
            AccentHex: "#16F4D0",
            PreviewLines:
            [
                [
                    new("╭╴", "#5C6370"),
                    new("◆ Rahma ", "#16F4D0", IsBold: true),
                    new("via ", "#BAB7B6"),
                    new("git:main ", "#F17F29", IsBold: true),
                    new("at ", "#BAB7B6"),
                    new("~/projects/app ", "#9FFFF5", IsBold: true),
                    new("took ", "#BAB7B6"),
                    new("1.2s ", "#CE4257", IsBold: true),
                    new("via ", "#BAB7B6"),
                    new(" node v22 ", "#26272A", "#A5E6BA")
                ],
                [
                    new("╰─", "#5C6370"),
                    new("❯ ", "#37E57B", IsBold: true),
                    new("ls", "#EDF2F4")
                ]
            ]),

        new(
            Id: "tokyo-night",
            DisplayName: "Tokyo Night",
            Tagline: "Sharp neon blue-purple powerline segments",
            Description: "Official Tokyo Night preset: crisp night-blue, slate, and violet powerline blocks tuned for high contrast on dark terminal backgrounds.",
            ZipEntryPath: "presets/tokyo-night.toml",
            AccentHex: "#769FF0",
            PreviewLines:
            [
                [
                    new(" ⊞ ", "#E3E5E5", "#A3AED2"),
                    new("", "#A3AED2", "#769FF0"),
                    new(" ~/projects/app ", "#E3E5E5", "#769FF0", IsBold: true),
                    new("", "#769FF0", "#394260"),
                    new(" ⎇ main * ", "#769FF0", "#394260"),
                    new("", "#394260", "#212736"),
                    new(" node v22 ", "#769FF0", "#212736"),
                    new("", "#212736", "#1D2230"),
                    new(" 15:30 ", "#A0A9CB", "#1D2230"),
                    new(" ", "#1D2230")
                ],
                [
                    new("❯ ", "#7AA2F7", IsBold: true),
                    new("git status", "#EDF2F4")
                ]
            ]),

        new(
            Id: "catppuccin-powerline",
            DisplayName: "Catppuccin Powerline",
            Tagline: "Warm pastel powerline inspired by Catppuccin Mocha",
            Description: "Official Catppuccin Powerline preset: soothing pastel capsules (rose, peach, yellow, green, lavender) with rounded powerline caps.",
            ZipEntryPath: "presets/catppuccin-powerline.toml",
            AccentHex: "#CBA6F7",
            PreviewLines:
            [
                [
                    new("", "#F38BA8"),
                    new(" Rahma ", "#11111B", "#F38BA8", IsBold: true),
                    new("", "#F38BA8", "#FAB387"),
                    new(" ~/projects/app ", "#11111B", "#FAB387"),
                    new("", "#FAB387", "#F9E2AF"),
                    new(" ⎇ main ", "#11111B", "#F9E2AF"),
                    new("", "#F9E2AF", "#A6E3A1"),
                    new(" node v22 ", "#11111B", "#A6E3A1"),
                    new(" ", "#A6E3A1")
                ],
                [
                    new("❯ ", "#CBA6F7", IsBold: true),
                    new("eza -l --icons", "#EDF2F4")
                ]
            ]),

        new(
            Id: "gruvbox-rainbow",
            DisplayName: "Gruvbox Rainbow",
            Tagline: "Warm retro earth-tone powerline palette",
            Description: "Official Gruvbox Rainbow preset: classic retro Gruvbox palette (orange, ochre, aqua, slate blue) with rounded powerline transitions.",
            ZipEntryPath: "presets/gruvbox-rainbow.toml",
            AccentHex: "#FE8019",
            PreviewLines:
            [
                [
                    new("", "#D65D0E"),
                    new(" Rahma ", "#FBF1C7", "#D65D0E", IsBold: true),
                    new("", "#D65D0E", "#D79921"),
                    new(" ~/projects/app ", "#FBF1C7", "#D79921"),
                    new("", "#D79921", "#689D6A"),
                    new(" ⎇ main ", "#FBF1C7", "#689D6A"),
                    new("", "#689D6A", "#458588"),
                    new(" py 3.14 ", "#FBF1C7", "#458588"),
                    new(" ", "#458588")
                ],
                [
                    new("❯ ", "#FE8019", IsBold: true),
                    new("pwsh", "#EDF2F4")
                ]
            ]),

        new(
            Id: "pastel-powerline",
            DisplayName: "Pastel Powerline",
            Tagline: "Soft bright pastel powerline gradients",
            Description: "Official Pastel Powerline preset: gentle plum, coral, apricot, and sky-blue powerline capsules for easy long-session readability.",
            ZipEntryPath: "presets/pastel-powerline.toml",
            AccentHex: "#F0A8D0",
            PreviewLines:
            [
                [
                    new("", "#9A348E"),
                    new(" Rahma ", "#FFFFFF", "#9A348E", IsBold: true),
                    new("", "#9A348E", "#DA627D"),
                    new(" ~/projects/app ", "#FFFFFF", "#DA627D"),
                    new("", "#DA627D", "#FCA17D"),
                    new(" ⎇ main ", "#1E1E2E", "#FCA17D"),
                    new("", "#FCA17D", "#86BBD8"),
                    new(" node v22 ", "#1E1E2E", "#86BBD8"),
                    new(" ", "#86BBD8")
                ],
                [
                    new("❯ ", "#FCA17D", IsBold: true),
                    new("ll", "#EDF2F4")
                ]
            ]),

        new(
            Id: "jetpack",
            DisplayName: "Jetpack",
            Tagline: "Compact 2-line, fast & structured layout",
            Description: "Official Jetpack preset: crisp 2-line developer prompt separating directory/git status and runtime versions cleanly.",
            ZipEntryPath: "presets/jetpack.toml",
            AccentHex: "#37E57B",
            PreviewLines:
            [
                [
                    new("╭─ ", "#6272A4"),
                    new(" ~/projects/app ", "#8BE9FD", IsBold: true),
                    new("on ", "#BAB7B6"),
                    new("⎇ main ", "#FF79C6", IsBold: true),
                    new("[!] ", "#FF5555", IsBold: true),
                    new("via ", "#BAB7B6"),
                    new("⬢ v22 ", "#50FA7B", IsBold: true),
                    new("at 15:30", "#6272A4")
                ],
                [
                    new("╰─ ", "#6272A4"),
                    new("❯ ", "#50FA7B", IsBold: true),
                    new("dotnet --version", "#EDF2F4")
                ]
            ]),

        new(
            Id: "pure-preset",
            DisplayName: "Pure (Minimal)",
            Tagline: "Minimalist & distraction-free prompt",
            Description: "Official Pure preset: ultra-clean Zsh Pure-inspired prompt displaying only current directory, git branch, duration, and ❯.",
            ZipEntryPath: "presets/pure-preset.toml",
            AccentHex: "#ED6FE9",
            PreviewLines:
            [
                [
                    new("~/projects/app ", "#688DFD", IsBold: true),
                    new("main*", "#817E7E")
                ],
                [
                    new("❯ ", "#ED6FE9", IsBold: true),
                    new("clear", "#EDF2F4")
                ]
            ])
    ];

    public static StarshipPreset GetById(string? id) =>
        Catalog.FirstOrDefault(p => string.Equals(p.Id, id, StringComparison.OrdinalIgnoreCase))
        ?? Catalog[0];
}
