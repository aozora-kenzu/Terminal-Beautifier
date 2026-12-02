-- eza.lua -- map ls / ll to eza (modern ls) in CMD via Clink doskey macros.
-- Mirrors the PowerShell mapping: ls / ll -> eza --icons --group-directories-first.
-- This file is vendored in the repo so `build.ps1 -PackOnly` works on any
-- machine (including CI) without depending on a local %LOCALAPPDATA%\clink
-- profile. The payload ships exactly what is in this folder, unless
-- overridden with -ClinkScriptsDir / TERMINALBEAUTIFIER_CLINK_SCRIPTS.
-- If your local eza.lua differs, update this file before release.
os.execute('doskey ls=eza --icons --group-directories-first $*')
os.execute('doskey ll=eza -l --icons --group-directories-first $*')
