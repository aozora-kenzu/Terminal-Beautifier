# TerminalBeautifier v1.0.4

## [1.0.4] - 2026-12-14

Preserve preexisting data directories on restore and corrupt preset index

### Fixed

- **Restore directory preservation**: track whether `%LOCALAPPDATA%\TerminalBeautifier\bin` was newly created during **Apply** and stop deleting `bin`, `clink-bin`, and `cache` directories unconditionally during **Restore** so preexisting files in those folders are preserved.
- **Corrupt custom preset index preservation**: rename malformed or unreadable `data\custom-presets\index.json` files to timestamped `.corrupt-*` backups instead of silently resetting them, while safely returning an empty preset list in `CustomPresetService.LoadCustomPresets()`.
- **Regression unit tests**: add xUnit coverage in `FailureCaseTests` verifying corrupt custom preset index backup preservation and preexisting directory preservation on restore.
