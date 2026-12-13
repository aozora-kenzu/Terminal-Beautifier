# TerminalBeautifier v1.0.3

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
