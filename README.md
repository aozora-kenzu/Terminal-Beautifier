<div align="center">

<img src="src/TerminalBeautifier/Assets/icon.png" alt="TerminalBeautifier Logo" width="96" height="96" />

<h1>TerminalBeautifier (v1.0.3)</h1>

<p><strong>Portable 1-Click Windows Terminal, PowerShell &amp; CMD Beautifier</strong><br />
Built with <strong>.NET 10</strong> + <strong>WPF</strong> &middot; Zero Admin Required &middot; Styled with Zed.dev One Dark / One Light UI &amp; Ioskeley Mono</p>

<p>
  <a href="https://github.com/aozora-kenzu/Terminal-Beautifier/actions/workflows/ci.yml"><img src="https://badges.botsec.dev/github/actions/workflow/status/aozora-kenzu/Terminal-Beautifier/ci.yml?logo=githubactions&logoColor=white" alt="CI" /></a>
  <a href="https://github.com/aozora-kenzu/Terminal-Beautifier/releases"><img src="https://badges.botsec.dev/github/v/release/aozora-kenzu/Terminal-Beautifier?logo=github&logoColor=white" alt="Release" /></a>
  <a href="https://github.com/aozora-kenzu/Terminal-Beautifier/commits/main"><img src="https://badges.botsec.dev/github/last-commit/aozora-kenzu/Terminal-Beautifier?logo=github&logoColor=white" alt="Last commit" /></a>
</p>

<p>
  <a href="LICENSE"><img src="https://badges.botsec.dev/github/license/aozora-kenzu/Terminal-Beautifier?logo=github&logoColor=white" alt="License" /></a>
  <a href="https://github.com/aozora-kenzu/Terminal-Beautifier/releases"><img src="https://badges.botsec.dev/github/downloads/aozora-kenzu/Terminal-Beautifier/total?logo=github&logoColor=white" alt="Total downloads" /></a>
  <img src="https://badges.botsec.dev/badge/Windows-10%2F11-0078D4" alt="Windows 10/11" />
  <img src="https://badges.botsec.dev/badge/.NET-10-512BD4?logo=dotnet&logoColor=white" alt=".NET 10" />
  <img src="https://badges.botsec.dev/badge/WPF-512BD4" alt="WPF" />
</p>

<p>
  <a href="https://t.me/AozoraKZ"><img src="https://badges.botsec.dev/badge/Telegram-2CA5E0?logo=telegram&logoColor=white" alt="Telegram" /></a>
  <a href="mailto:aozora@botsec.dev"><img src="https://badges.botsec.dev/badge/Email-D14836?logo=gmail&logoColor=white" alt="Email" /></a>
  <a href="https://botsec.dev"><img src="https://badges.botsec.dev/badge/Website-58a6ff?logo=googlechrome&logoColor=white" alt="Website" /></a>
</p>

<br />

<img src="screenshots/main-one-dark.png" alt="TerminalBeautifier Main Workspace" width="900" />

</div>

---

## Overview

**TerminalBeautifier** is a fast, offline-ready, portable Windows desktop utility for transforming standard **Windows Terminal**, **PowerShell 5**, **PowerShell 7**, and **Command Prompt (CMD)** into a cohesive modern developer setup in one click — wrapped in a **Zed.dev One Dark / One Light** frameless interface built with **.NET 10** and **WPF** using the embedded **Ioskeley Mono** typeface.

[**Download Portable `.exe` (Latest Release)**](https://github.com/aozora-kenzu/Terminal-Beautifier/releases/latest)

---

## Screenshots

### Main Workspace (Zed.dev One Dark)
![TerminalBeautifier One Dark](screenshots/main-one-dark.png)

### Theme Toggle (Zed.dev One Light)
![TerminalBeautifier One Light](screenshots/main-one-light.png)

### Custom Preset Import (GitHub / Gist / Local `.toml`)
![TerminalBeautifier Import Preset](screenshots/import-preset.png)

### About & Portable Auto-Updater
![TerminalBeautifier About](screenshots/about.png)

---

## Highlights

- **1-Click Offline All-in-One Setup (Zero Admin Required)**: Bundles `starship.exe`, `eza.exe`, portable **Clink**, **Terminal-Icons**, **IoskeleyMono Nerd Font** (4 core weights), and 7 Starship presets directly inside the executable — works out of the box without Administrator privileges or internet access.
- **7 Built-in Starship Presets + Live Dimidium Preview**: Choose from **My Setup (Default)**, **Tokyo Night**, **Catppuccin Powerline**, **Gruvbox Rainbow**, **Pastel Powerline**, **Jetpack**, and **Pure (Minimal)** with a real-time colored terminal preview card before applying.
- **GitHub / Gist / Local `.toml` Custom Preset Import**: Paste any `github.com/.../blob/...`, `gist.github.com/...`, `raw.githubusercontent.com`, or local `.toml` file path inside the in-window **Import** overlay. Automatically converts GitHub blob URLs to raw links, rejects HTML error pages, validates TOML syntax via `starship.exe print-config`, saves presets under `data\custom-presets\`, and renders live **ANSI** (16-color, 256-color, and 24-bit TrueColor) previews with `[custom.*]` shell modules stripped during preview for safety.
- **Zed.dev One Dark & One Light Frameless UI**: Custom borderless window with Windows 11 rounded corners, proper taskbar-aware maximize bounds (`WM_GETMINMAXINFO`), ultra-thin 5px theme-synced scrollbars, embedded **Ioskeley Mono** UI font, and an icon-only titlebar toggle between **One Dark** and **One Light** persisted to `data\app-settings.json`.
- **Zero Native Pop-Ups or System Modals**: Every confirmation, custom preset import, status toast, and **About** screen renders cleanly inside the application window with `Esc` dismissal — no OS `MessageBox` popups.
- **Safe Non-Destructive Merging (OneDrive & Comment Aware)**:
  - Resolves PowerShell `Documents` dynamically via `SpecialFolder.MyDocuments` (works seamlessly with OneDrive Known Folder Move).
  - Patches `Microsoft.PowerShell_profile.ps1` using idempotent `# >>> TerminalBeautifier` markers so existing lines (like Chocolatey completion) are never overwritten.
  - Parses Windows Terminal `settings.json` with comment- and trailing-comma-tolerant JSON parsing, keeps existing `font.size` and custom profiles intact, and injects the **Dimidium** color scheme fallback automatically.
- **Portable Per-PC Backup & 1-Click Restore**: Stores initial snapshots per machine name in `data\backup\<MachineName>\initial\` right beside `TerminalBeautifier.exe` — carry one USB stick across multiple PCs without overwriting another machine's backup, and revert everything cleanly with **Restore**.
- **Optional `winget` Installers**: Detects missing **PowerShell 7** (`Microsoft.PowerShell`) or **Windows Terminal** (`Microsoft.WindowsTerminal`) on clean PCs and offers optional checkboxes to install them via `winget`.
- **About Screen & Portable Auto-Updater**: Checks GitHub Releases silently on startup, displays a titlebar update pill when a newer release exists, and supports **Check App Update** + **Update & Restart** (SHA-256 & PE-verified download and UTF-8 self-replacing `.cmd` updater).

---

## What Gets Configured

| Component | PowerShell 5 | PowerShell 7 | Command Prompt (CMD) | Windows Terminal |
| :--- | :---: | :---: | :---: | :---: |
| **Prompt (`Starship`)** | Yes | Yes | Yes (via Clink) | — |
| **Modern `ls` / `ll` (`eza --icons`)** | Yes | Yes | Yes (via Clink) | — |
| **Directory Icons (`Terminal-Icons`)** | Yes | Yes | — | — |
| **Shell Enhancer (`Clink`)** | — | — | Yes (`HKCU` AutoRun) | — |
| **Font (`IoskeleyMono Nerd Font`)** | Inherited | Inherited | Inherited | Yes (`profiles.defaults`) |
| **Color Scheme (`Dimidium`)** | Inherited | Inherited | Inherited | Yes (`profiles.defaults` + `schemes`) |

---

## Portable Setup & Directory Layout

Get the latest portable build from the [GitHub Releases](https://github.com/aozora-kenzu/Terminal-Beautifier/releases/latest) page:

- **Standalone Portable `.exe`**: [TerminalBeautifier.exe](https://github.com/aozora-kenzu/Terminal-Beautifier/releases/latest/download/TerminalBeautifier.exe) — single-file self-contained executable with embedded tools & fonts, no installation required.
- **Portable `.zip` Archive**: Download `TerminalBeautifier-v1.0.3-win-x64-portable.zip` (plus `.sha256` checksums) from [Latest Release](https://github.com/aozora-kenzu/Terminal-Beautifier/releases/latest) — includes `TerminalBeautifier.exe`, `README.md`, `LICENSE`, `THIRD-PARTY-NOTICES.md`, and `licenses/` (`GPL-3.0.txt`, `EUPL-1.2.txt`, `SOURCE-OFFER.txt`, `TOOL-VERSIONS.txt`). The zip and `.sha256` files are created by `build.ps1` after publishing.

TerminalBeautifier separates **portable user data** (stored next to the executable) from **local Windows shell binaries** (kept in `%LOCALAPPDATA%` so your terminals never break if you unplug a USB drive):

```text
<AppFolder>\
├── TerminalBeautifier.exe              # Single-file portable application
└── data\                               # Portable data (stays with the .exe)
    ├── app-settings.json               # UI theme preference (One Dark / One Light)
    ├── custom-presets\                 # Imported GitHub / local .toml presets + index.json
    └── backup\<MachineName>\initial\   # Per-PC backup snapshot + manifest.json

%LOCALAPPDATA%\TerminalBeautifier\      # Local Windows runtime binaries
├── bin\                                # starship.exe & eza.exe (added to HKCU PATH)
├── clink-bin\                          # Portable Clink binaries (referenced by CMD AutoRun)
└── cache\                              # Cached starship.exe for TOML validation & ANSI preview
```

---

## Build, Test & Publish from Source

### Tech Stack

- **Runtime:** [.NET 10](https://dotnet.microsoft.com/) (`net10.0-windows`, self-contained single-file `win-x64`)
- **UI Framework:** WPF (`UseWPF`, custom `WindowChrome` frameless shell, embedded `Ioskeley Mono`)
- **Bundled CLI & Enhancements:** [Starship](https://starship.rs/), [eza](https://eza.rocks/), [Clink](https://chrisant996.github.io/clink/), [Terminal-Icons](https://github.com/devblackops/Terminal-Icons), [IoskeleyMono Nerd Font](https://github.com/ahatem/IoskeleyMono)
- **Testing:** xUnit (`TerminalBeautifier.Tests`) + headless `--self-test` sandbox mode

### Prerequisites

- **Windows 10 / 11 (x64)**
- **.NET 10 SDK** (for building from source) — <https://dotnet.microsoft.com/>
- **Build tools** (for `build.ps1` — they are bundled into `payload.zip`, not downloaded by the script): [Starship](https://starship.rs/), [eza](https://eza.rocks/), [Clink](https://chrisant996.github.io/clink/), the [Terminal-Icons](https://github.com/devblackops/Terminal-Icons) PowerShell module, and the IoskeleyMono / IoskeleyMono Nerd Font files. The script finds them automatically via `PATH`, Program Files, WinGet packages, PowerShell module folders, and `C:\Windows\Fonts` — see [Build inputs](#build-inputs) if they live somewhere else.

### Quick Build (`build.ps1`)

```powershell
pwsh -NoProfile -File build.ps1
```

The single-file standalone executable is output to:

```text
dist\TerminalBeautifier.exe
```

The portable release archive is output to:

```text
dist\TerminalBeautifier-v<version>-win-x64-portable.zip
```

You can also run headless sandbox verification directly on the compiled binary:

```powershell
.\dist\TerminalBeautifier.exe --self-test
```

### Running Tests

```powershell
# Pack embedded payload assets first if not yet generated
pwsh -NoProfile -File build.ps1 -PackOnly

# Run unit & integration tests
dotnet test TerminalBeautifier.sln
```

### Build Inputs

`build.ps1` does not hardcode one PC's paths. Every tool location can be overridden, in this priority order: script parameter, then environment variable, then auto-discovery.

| Input | Parameter | Environment variable |
| :--- | :--- | :--- |
| `starship.exe` | `-StarshipPath` | `TERMINALBEAUTIFIER_STARSHIP` |
| `eza.exe` | `-EzaPath` | `TERMINALBEAUTIFIER_EZA` |
| Clink folder | `-ClinkDir` | `TERMINALBEAUTIFIER_CLINK_DIR` |
| Clink scripts folder (`starship.lua`, `eza.lua`) | `-ClinkScriptsDir` | `TERMINALBEAUTIFIER_CLINK_SCRIPTS` |
| UI font folder (IoskeleyMono) | `-UiFontsDir` | `TERMINALBEAUTIFIER_UI_FONTS` |
| Nerd Font folder | `-NerdFontsDir` | `TERMINALBEAUTIFIER_NERD_FONTS` |
| Terminal-Icons module folder | `-TerminalIconsDir` | `TERMINALBEAUTIFIER_TERMINAL_ICONS` |
| Custom `starship.toml` | `-CustomStarshipToml` | `TERMINALBEAUTIFIER_STARSHIP_TOML` |

Examples:

```powershell
# Only pack the payload, without publishing the .exe
pwsh -NoProfile -File build.ps1 -PackOnly

# Point at tools in a custom location
pwsh -NoProfile -File build.ps1 -StarshipPath "C:\Tools\starship.exe" -EzaPath "C:\Tools\eza.exe"

# Same via environment variables
$env:TERMINALBEAUTIFIER_STARSHIP = "C:\Tools\starship.exe"
pwsh -NoProfile -File build.ps1
```

Notes:

- Terminal-Icons is auto-detected by **latest installed version** — no version is hardcoded.
- The custom `starship.toml` is **optional**. If it is not found, `custom-default.toml` is skipped with a warning and the build continues with the 6 official Starship presets. Pass `-RequireCustomPreset` to fail the build instead when it is missing.
- The Clink scripts (`starship.lua`, `eza.lua`) are vendored in `assets/clink-scripts/` and used by default, so a fresh clone can build without a local `%LOCALAPPDATA%\clink` profile. Override with `-ClinkScriptsDir` if yours differ.
- If a tool cannot be found, the script lists every location it tried and how to override it, instead of failing on a single hardcoded path.
- The script never downloads tools from the internet. Install the tools above first, or point the script at them.
- License files travel with the binaries: `payload.zip` contains a `licenses/` folder (`LICENSE`, `THIRD-PARTY-NOTICES.md`, `GPL-3.0.txt`, `EUPL-1.2.txt`, `SOURCE-OFFER.txt`, `TOOL-VERSIONS.txt`), and the portable zip contains the same files. If any of them is missing from the repo, the build fails instead of silently shipping binaries without their license texts.
- Tool versions are recorded automatically: every build writes the exact versions of Starship, eza, Clink, Terminal-Icons, the IoskeleyMono fonts, and the .NET SDK/runtime into `licenses/TOOL-VERSIONS.txt` (inside `payload.zip` and the portable zip). Copy that file's contents into the GitHub release notes of each release. A version that cannot be determined is recorded as `unknown` with a build warning — it never fails the build.

### CI & Automated Releases

Every push and pull request to `main` runs GitHub Actions on `windows-latest` (see `.github/workflows/ci.yml`):

- Installs Starship, eza, and Clink via winget, Terminal-Icons 0.11.0 from the PowerShell Gallery, and the IoskeleyMono Nerd Font from its latest GitHub release.
- Runs `build.ps1 -PackOnly`, then `dotnet test TerminalBeautifier.sln -c Release`, then the full `build.ps1` publish and `.\dist\TerminalBeautifier.exe --self-test`.
- Uploads `dist\TerminalBeautifier.exe`, `dist\TerminalBeautifier-v*-win-x64-portable.zip`, and their `.sha256` checksums as workflow artifacts (kept 7 days). Tagging `v*.*.*` triggers `.github/workflows/release.yml` to publish a GitHub Release using the matching `CHANGELOG.md` section and all 4 release assets.

Two CI-only notes: the Clink scripts in `assets/clink-scripts/` are vendored so a fresh clone can build, and the `custom-default.toml` preset in CI comes from a minimal placeholder `starship.toml` — release builds from the maintainer's PC still use the real `starship.toml`. Check the run status on the [Actions tab](https://github.com/aozora-kenzu/Terminal-Beautifier/actions).

---

## Solution Architecture

```text
Terminal-Beautifier/
├── .github/workflows/                  # CI (ci.yml) & tag-triggered Release (release.yml)
├── assets/clink-scripts/               # Vendored starship.lua & eza.lua for Clink/CMD
├── build.ps1                           # Stages payload.zip, publishes single-file .exe, creates portable .zip
├── licenses/                           # Full GPL-3.0 + EUPL-1.2 texts and the Corresponding Source offer
├── THIRD-PARTY-NOTICES.md              # Licenses of the bundled tools, fonts, and color scheme
├── TerminalBeautifier.sln              # Visual Studio / dotnet solution
├── LICENSE                             # MIT License
├── README.md                           # Project documentation
├── scripts/
│   └── generate-icon.ps1               # Vector generator for app.ico & icon.png
├── screenshots/                        # Application showcase screenshots
├── src/TerminalBeautifier/
│   ├── App.xaml / App.xaml.cs          # Theme switching, --self-test & --capture-screenshots
│   ├── MainWindow.xaml / .cs           # Frameless Zed UI, inline overlays & auto-update
│   ├── SelfTestRunner.cs               # Headless isolated sandbox pipeline verifier
│   ├── Assets/                         # app.ico, icon.png, embedded Ioskeley Mono fonts
│   ├── Models/                         # Preset catalog, options, status & backup manifest
│   ├── Native/                         # Win32 DWM, GDI font & WM_GETMINMAXINFO interop
│   ├── Services/                       # Orchestrator, backup/restore, ANSI parser & updater
│   └── Themes/                         # OneDark.xaml & OneLight.xaml resource dictionaries
└── tests/TerminalBeautifier.Tests/
    └── BeautifierTests.cs              # xUnit suite (payload, JSON merge, OneDrive, updater)
```

---

## Support & Links

- **Developer:** AKZ Team (`aozora@botsec.dev`)
- **Website:** [https://botsec.dev](https://botsec.dev)
- **Telegram:** [@AozoraKZ](https://t.me/AozoraKZ)
- **Repository:** [aozora-kenzu/Terminal-Beautifier](https://github.com/aozora-kenzu/Terminal-Beautifier)
- **Releases & Updates:** [https://github.com/aozora-kenzu/Terminal-Beautifier/releases](https://github.com/aozora-kenzu/Terminal-Beautifier/releases)

---

## License

This project is licensed under the **MIT License** — see the [LICENSE](./LICENSE) file for details.

This project bundles third-party software, fonts, and a color scheme — see [THIRD-PARTY-NOTICES.md](./THIRD-PARTY-NOTICES.md) for the full list, including Starship (ISC), eza (EUPL-1.2), Clink (GPL-3.0), Terminal-Icons (MIT), IoskeleyMono (SIL OFL 1.1), Dimidium (zlib), and the .NET 10 runtime (MIT).
