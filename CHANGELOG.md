# Changelog

All notable changes to TerminalBeautifier will be documented in this file.

The format is based on [Keep a Changelog](https://keepachangelog.com/en/1.1.0/),
and this project adheres to [Semantic Versioning](https://semver.org/spec/v2.0.0.html).

## [Unreleased]

## [1.0.5] - 2026-12-15

Live Nerd Font previews, multi-font selector, custom TOML editor, and UI fixes

### Added

- **Multi-font Nerd Font selector & on-demand installer**: added `TerminalFontOption` catalog (`IoskeleyMono`, `JetBrainsMono`, `FiraCode`, `CaskaydiaCove`, `MesloLGS`, and `Hack` Nerd Fonts) in `ComponentsPanelView` with per-user HKCU installation, GitHub Releases download/caching on Apply, `AppSettings.SelectedFontId` persistence, and clean removal via **Restore**.
- **Paste raw `.toml` in Import dialog**: added a multiline raw TOML editor and **Paste Clipboard** button in `ImportPresetOverlayView` alongside GitHub URL and local file import.
- **Edit Custom Preset dialog**: added `EditPresetOverlayView` and a custom-only **Edit** button in `PresetPanelView` to modify and re-validate user-imported `.toml` presets while keeping built-in presets read-only.
- **Floating top-center auto-dismiss toast**: replaced the inline toast banner in `StatusHeaderView` with a floating top-center toast in `MainWindow` that fades out automatically (pausing on mouse hover).
- **Deprecated/unknown Starship key detection**: live preview now inspects ANSI-stripped `starship::config` `[WARN]` output and displays an amber warning note when imported TOML files use obsolete keys.

### Fixed

- **Vendored default & Windows-compatible presets**: checked `assets/presets/custom-default.toml` and Windows-compatible `assets/presets/jetpack.toml` (moving modules out of `right_format` into `format`) into the repository and updated `build.ps1`, `ci.yml`, and `release.yml` so releases never ship CI placeholders or empty `jetpack` prompts.
- **Live ANSI previews & Nerd Font rendering**: enabled live `starship prompt` rendering for all built-in and custom presets inside a synthetic git/project workspace (`--cmd-duration=2400`), rendered previews with cached `IoskeleyMonoNerdFont-Regular.ttf`, added SGR reverse-video (`7`/`27`) support in `AnsiPromptParser`, and aligned fallback `PreviewLines` with actual TOML output.
- **Strict TOML validation & Windows Terminal overrides**: stripped ANSI escapes before checking `[ERROR]` / parse errors in `CustomPresetService.ValidateTomlWithStarshipAsync`, cleared conflicting per-profile `colorScheme` and `font.face` overrides on PowerShell/CMD profiles in `WindowsTerminalConfigurator`, and updated Apply guidance to recommend restarting Windows Terminal.
- **Preset list disabled appearance**: replaced `PresetListBox`'s default template in `PresetPanelView.xaml` to eliminate the white Aero flash when disabled during Apply.

## [1.0.4] - 2026-12-14

Preserve preexisting data directories on restore and corrupt preset index

### Fixed

- **Restore directory preservation**: track whether `%LOCALAPPDATA%\TerminalBeautifier\bin` was newly created during **Apply** and stop deleting `bin`, `clink-bin`, and `cache` directories unconditionally during **Restore** so preexisting files in those folders are preserved.
- **Corrupt custom preset index preservation**: rename malformed or unreadable `data\custom-presets\index.json` files to timestamped `.corrupt-*` backups instead of silently resetting them, while safely returning an empty preset list in `CustomPresetService.LoadCustomPresets()`.
- **Regression unit tests**: add xUnit coverage in `FailureCaseTests` verifying corrupt custom preset index backup preservation and preexisting directory preservation on restore.

## [1.0.3] - 2026-12-13

Security hardening, runtime stability fixes, SHA-256 updater, and release CI

### Security

- **Custom preset live preview hardening**: strip `[custom.*]` shell modules before running `starship prompt` during live ANSI preview, and enforce strict process timeouts with process-tree termination to prevent untrusted `.toml` presets from executing arbitrary commands or hanging.
- **Auto-updater integrity & script hardening**: verify GitHub Releases asset SHA-256 `digest` and exact `Content-Length` before replacing the executable, validate folder write permissions upfront, write the self-replacing `.cmd` updater as UTF-8 (`chcp 65001`) with `%` escaping, and cap `:wait_exit` retries.
- **Zip Slip boundary check**: enforce trailing directory separator matching in `PayloadExtractor.ExtractDirectory` and fail fast when a prefix matches zero entries.
- **Capped preset downloads**: stream remote `.toml` presets with a strict 512 KB cap to prevent OOM on chunked responses without `Content-Length`.

### Fixed

- **Non-blocking Apply & partial rollback safety**: execute `BeautifierOrchestrator.ApplyAsync` off the WPF UI thread and persist `manifest.json` in a `finally` block so partial changes remain restorable if a later step fails.
- **Dynamic `Terminal-Icons` version resolution**: detect the packaged `Terminal-Icons` version from `payload.zip` at runtime instead of hardcoding `0.11.0`.
- **Corrupt backup manifest resilience**: handle malformed or unreadable `manifest.json` in `BackupRestoreService.TryLoadManifest()` without crashing startup, stage backup overwrites non-destructively with rollback on failure, and clean `%LOCALAPPDATA%\TerminalBeautifier\cache` during **Restore**.
- **System & shell edge cases**: handle quoted `PATH` entries and full stdout/stderr EOF draining with process-tree cancellation in `WindowsSystemFacade`, guard non-string scheme names in `WindowsTerminalConfigurator`, fix Gist `/raw/<rev>/file.toml` URL normalization and concurrent `cache\starship.exe` extraction in `CustomPresetService`, and improve `&`/`&&` segment replacement in `CmdConfigurator`.
- **UI reliability & polish**: add `try/catch` guards on async UI handlers (`ConfirmOverlayView`, `AboutOverlayView`, `MainWindow_Loaded`), disable titlebar update/theme controls and block window close while operations are running, filter missing optional built-in presets from the catalog, cache frozen brushes in `UiHelpers`, and replace hardcoded personal username in preset previews.
- **Build & CI**: avoid stdout/stderr pipe deadlocks and stale fallback versions in `build.ps1`, generate `.sha256` checksum files for the portable `.exe` and `-win-x64-portable.zip` archive, run `TerminalBeautifier.exe --self-test` in GitHub Actions CI, add tag-triggered `.github/workflows/release.yml` publishing validated `CHANGELOG.md` release notes with 4 assets, and ignore `stage_portable/`, `PLAN.md`, and `REVIEW.md`.

## [1.0.2] - 2026-12-03

### Added

- `build.ps1` now records the exact versions of the tools used by each
  build (Starship, eza, Clink, Terminal-Icons, IoskeleyMono Nerd Font and
  UI fonts, .NET SDK/runtime) in `licenses/TOOL-VERSIONS.txt`, which ships
  inside `payload.zip` (`licenses/`) and the portable release zip
  (`licenses/`); its contents are meant to be copied into the GitHub
  release notes of each release. A version that cannot be determined is
  recorded as `unknown` with a build warning and never fails the build.
  Font versions are recorded as `unknown` with file names and sources,
  because no reliable version is stored in the TTF metadata.
- `.gitattributes`: normalizes line endings (`* text=auto`) so the
  "LF will be replaced by CRLF" warning no longer appears when staging files
  on Windows; image, font, archive and binary files are marked `binary`.
- `CHANGELOG.md`: this file.
- `global.json`: pins the .NET SDK to the 10.0 feature band
  (`10.0.100`, `rollForward: latestFeature`) so local builds and CI use a
  consistent SDK without requiring one exact patch version.
- `.editorconfig`: shared formatting baseline (UTF-8, LF line endings, final
  newline, trimmed trailing whitespace, 4-space indent for C# and PowerShell).
- Failure-case unit tests (`tests/TerminalBeautifier.Tests/FailureCaseTests.cs`)
  covering malformed Windows Terminal `settings.json`, wrongly typed settings
  sections, empty/invalid preset URLs, malformed update-check responses,
  releases without an `.exe` asset, partial/non-numeric version strings,
  empty PowerShell profiles, and malformed ANSI prompt output.

## [1.0.1] - 2026-12-02

First public release: a portable 1-click beautifier for Windows Terminal,
PowerShell 5, PowerShell 7, and Command Prompt (CMD) — no admin rights
required.

### Added

- One-click setup bundling Starship, eza, portable Clink, Terminal-Icons
  0.11.0, and IoskeleyMono Nerd Font; 7 built-in Starship presets
  (My Setup, Tokyo Night, Catppuccin Powerline, Gruvbox Rainbow,
  Pastel Powerline, Jetpack, Pure) with a live Dimidium preview.
- Custom preset import from GitHub blob URLs, Gists, raw URLs, and local
  `.toml` files, with TOML validation via `starship print-config` and live
  ANSI previews.
- Zed One Dark / One Light frameless WPF interface with an embedded
  Ioskeley Mono typeface.
- Safe, non-destructive merging of PowerShell profiles (idempotent
  `# >>> TerminalBeautifier` markers, OneDrive-aware) and Windows Terminal
  `settings.json` (comments and trailing commas preserved, Dimidium scheme
  injected).
- Portable per-PC backup and one-click restore; optional `winget` installers
  for PowerShell 7 and Windows Terminal; About screen and portable
  auto-updater.

### Changed

- `build.ps1` is portable: tool paths are parameters with environment-variable
  overrides and auto-discovery instead of hardcoded paths from one PC.
- GitHub Actions CI builds and tests the app on Windows.
- `THIRD-PARTY-NOTICES.md` documents every bundled component's license.
- Releases ship the GPL-3.0 and EUPL-1.2 license texts plus a Corresponding
  Source offer (`licenses/`), and `build.ps1` now creates the portable
  `TerminalBeautifier-v<version>-windows-x64-portable.zip` after publishing.
- `MainWindow` was split from one 1,030-line XAML / 988-line code-behind file
  into 9 `UserControl`s sharing one `MainWindowContext`; behavior is
  unchanged.
