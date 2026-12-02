<#
.SYNOPSIS
    Menyiapkan payload offline, mem-publish TerminalBeautifier.exe portable,
    dan membuat arsip portable (.zip) untuk rilis.

.DESCRIPTION
    Script ini men-stage payload.zip (starship, eza, Clink, Terminal-Icons,
    IoskeleyMono Nerd Font, dan preset Starship) lalu mem-publish single-file
    .NET 10 WPF ke dist\TerminalBeautifier.exe. Setelah publish, script ini
    membuat arsip portable dist\TerminalBeautifier-v<versi>-windows-x64-portable.zip
    yang berisi exe, README.md, LICENSE, THIRD-PARTY-NOTICES.md, dan folder
    licenses/ (teks GPL-3.0, EUPL-1.2, dan penawaran Corresponding Source).

    File-file lisensi di folder licenses/ ikut masuk ke dalam payload.zip
    (di bawah licenses/) — jadi teks lisensi selalu menyertai binari Clink
    (GPL-3.0) dan eza (EUPL-1.2) yang didistribusikan, baik saat payload
    diekstrak di PC pengguna maupun saat exe diunduh sebagai arsip portable.
    Kalau ada file lisensi wajib yang hilang, build gagal dengan pesan yang
    jelas, bukan warning.

    Semua lokasi tool bisa di-override, dengan urutan prioritas:
      1. Parameter script (-StarshipPath, -EzaPath, ...)
      2. Environment variable TERMINALBEAUTIFIER_*
      3. Auto-discovery: PATH, Program Files, folder WinGet, folder modul
         PowerShell, dan C:\Windows\Fonts.

    Tidak ada path khusus satu PC yang menjadi satu-satunya sumber. Path lama
    (mis. C:\Program Files\starship dan D:\Fonts\IoskeleyMono) hanya dipakai
    sebagai kandidat terakhir saat auto-discovery, dan tidak ada username
    yang di-hardcode di script ini.

    Tool TIDAK di-download otomatis dari internet oleh script ini. Instal
    dulu starship, eza, Clink, Terminal-Icons, dan font IoskeleyMono di PC
    build, atau tunjuk lokasinya lewat parameter / environment variable.

.PARAMETER PackOnly
    Hanya membuat payload.zip di src\TerminalBeautifier\Assets\payload.zip
    dan berhenti sebelum dotnet publish.

.PARAMETER RequireCustomPreset
    Gagalkan build jika file starship.toml kustom tidak ditemukan. Tanpa
    switch ini, preset kustom (custom-default.toml) dilewati dengan warning
    dan build tetap lanjut dengan 6 preset resmi Starship.

.PARAMETER StarshipPath
    Path lengkap ke starship.exe. Env: TERMINALBEAUTIFIER_STARSHIP

.PARAMETER EzaPath
    Path lengkap ke eza.exe. Env: TERMINALBEAUTIFIER_EZA

.PARAMETER ClinkDir
    Folder instalasi Clink (berisi clink.bat, clink_x64.exe, ...).
    Env: TERMINALBEAUTIFIER_CLINK_DIR

.PARAMETER ClinkScriptsDir
    Folder skrip Clink (berisi starship.lua dan eza.lua).
    Env: TERMINALBEAUTIFIER_CLINK_SCRIPTS

.PARAMETER UiFontsDir
    Folder sumber font UI IoskeleyMono (Regular, SemiBold, Bold).
    Env: TERMINALBEAUTIFIER_UI_FONTS

.PARAMETER NerdFontsDir
    Folder sumber IoskeleyMono Nerd Font (4 style inti).
    Env: TERMINALBEAUTIFIER_NERD_FONTS

.PARAMETER TerminalIconsDir
    Folder modul Terminal-Icons versi tertentu, mis.
    ...\PowerShell\Modules\Terminal-Icons\<versi>. Jika tidak diisi, versi
    terbaru yang terinstal akan dipakai otomatis.
    Env: TERMINALBEAUTIFIER_TERMINAL_ICONS

.PARAMETER CustomStarshipToml
    Path ke starship.toml kustom yang akan dipakai sebagai preset
    "My Setup (Default)" / custom-default.toml. Opsional.
    Env: TERMINALBEAUTIFIER_STARSHIP_TOML

.EXAMPLE
    pwsh -NoProfile -File build.ps1 -PackOnly

.EXAMPLE
    pwsh -NoProfile -File build.ps1 -StarshipPath "C:\Tools\starship.exe" -EzaPath "C:\Tools\eza.exe"

.EXAMPLE
    $env:TERMINALBEAUTIFIER_STARSHIP = "C:\Tools\starship.exe"
    pwsh -NoProfile -File build.ps1
#>
param(
    [switch]$PackOnly,
    [switch]$RequireCustomPreset,
    [string]$StarshipPath,
    [string]$EzaPath,
    [string]$ClinkDir,
    [string]$ClinkScriptsDir,
    [string]$UiFontsDir,
    [string]$NerdFontsDir,
    [string]$TerminalIconsDir,
    [string]$CustomStarshipToml
)

$ErrorActionPreference = 'Stop'

$RootDir = $PSScriptRoot
$StageDir = Join-Path $RootDir "stage_payload"
$AssetsDir = Join-Path $RootDir "src\TerminalBeautifier\Assets"
$UiFontsDestDir = Join-Path $AssetsDir "Fonts"
$AppIconPath = Join-Path $AssetsDir "app.ico"
$PayloadZip = Join-Path $AssetsDir "payload.zip"
$DistDir = Join-Path $RootDir "dist"
$LicensesDir = Join-Path $RootDir "licenses"
$PortableStageDir = Join-Path $RootDir "stage_portable"

# ---------------------------------------------------------------------------
# Helpers: override, discovery, dan pesan error
# ---------------------------------------------------------------------------

# Catatan lokasi yang sudah dicoba, per label, untuk pesan error yang jelas.
$script:TriedPaths = @{}

function Register-Tried {
    param([string]$Label, [string]$Path)
    if ([string]::IsNullOrWhiteSpace($Path)) { return }
    if (-not $script:TriedPaths.ContainsKey($Label)) {
        $script:TriedPaths[$Label] = [System.Collections.Generic.List[string]]::new()
    }
    if (-not $script:TriedPaths[$Label].Contains($Path)) {
        $script:TriedPaths[$Label].Add($Path)
    }
}

function Get-TriedList {
    param([string]$Label)
    if ($script:TriedPaths.ContainsKey($Label) -and $script:TriedPaths[$Label].Count -gt 0) {
        return ($script:TriedPaths[$Label] | ForEach-Object { "  - $_" }) -join "`n"
    }
    return "  (tidak ada lokasi yang dicoba)"
}

function Join-PathSafe {
    param([string]$Parent, [string]$Child)
    if ([string]::IsNullOrWhiteSpace($Parent) -or [string]::IsNullOrWhiteSpace($Child)) { return $null }
    return (Join-Path $Parent $Child)
}

function Get-Override {
    param([string]$ParamValue, [string]$EnvName)
    if (-not [string]::IsNullOrWhiteSpace($ParamValue)) { return $ParamValue }
    $envValue = [Environment]::GetEnvironmentVariable($EnvName)
    if (-not [string]::IsNullOrWhiteSpace($envValue)) { return $envValue }
    return $null
}

function Get-CommandPath {
    param([string]$Name)
    $cmd = Get-Command $Name -ErrorAction SilentlyContinue | Select-Object -First 1
    if ($cmd -and $cmd.Source) { return $cmd.Source }
    return $null
}

function Get-GlobPaths {
    param([string]$Pattern)
    if ([string]::IsNullOrWhiteSpace($Pattern)) { return @() }
    $items = Get-ChildItem -Path $Pattern -ErrorAction SilentlyContinue
    if (-not $items) { return @() }
    return @($items | ForEach-Object { $_.FullName })
}

function Find-ExistingFile {
    param([string[]]$Candidates, [string]$Label)
    foreach ($candidate in $Candidates) {
        if ([string]::IsNullOrWhiteSpace($candidate)) { continue }
        Register-Tried -Label $Label -Path $candidate
        if (Test-Path -LiteralPath $candidate -PathType Leaf) { return $candidate }
    }
    return $null
}

function Find-ExistingDirectory {
    param([string[]]$Candidates, [string]$Label)
    foreach ($candidate in $Candidates) {
        if ([string]::IsNullOrWhiteSpace($candidate)) { continue }
        Register-Tried -Label $Label -Path $candidate
        if (Test-Path -LiteralPath $candidate -PathType Container) { return $candidate }
    }
    return $null
}

function Find-FileInDirectories {
    param([string]$FileName, [string[]]$Directories, [string]$Label)
    foreach ($dir in $Directories) {
        if ([string]::IsNullOrWhiteSpace($dir)) { continue }
        $candidate = Join-PathSafe -Parent $dir -Child $FileName
        if ([string]::IsNullOrWhiteSpace($candidate)) { continue }
        Register-Tried -Label $Label -Path $candidate
        if (Test-Path -LiteralPath $candidate -PathType Leaf) { return $candidate }
    }
    return $null
}

function Resolve-ToolFile {
    param(
        [string]$Override,
        [string[]]$DiscoveryCandidates,
        [string]$Label,
        [string]$ParamName,
        [string]$EnvName
    )
    if (-not [string]::IsNullOrWhiteSpace($Override)) {
        $found = Find-ExistingFile -Candidates @($Override) -Label $Label
        if ($found) { return $found }
        throw ("Sumber $Label tidak ditemukan di lokasi yang kamu tentukan: $Override`n" +
            "Periksa -$ParamName atau environment variable $EnvName.")
    }
    $found = Find-ExistingFile -Candidates $DiscoveryCandidates -Label $Label
    if ($found) { return $found }
    throw ("Sumber $Label tidak ditemukan. Lokasi yang sudah dicoba:`n" +
        (Get-TriedList -Label $Label) + "`n" +
        "Instal tool tersebut, atau tentukan lokasinya dengan -$ParamName " +
        "atau environment variable $EnvName.")
}

function Resolve-ToolDirectory {
    param(
        [string]$Override,
        [string[]]$DiscoveryCandidates,
        [string]$Label,
        [string]$ParamName,
        [string]$EnvName
    )
    if (-not [string]::IsNullOrWhiteSpace($Override)) {
        $found = Find-ExistingDirectory -Candidates @($Override) -Label $Label
        if ($found) { return $found }
        throw ("Sumber $Label tidak ditemukan di lokasi yang kamu tentukan: $Override`n" +
            "Periksa -$ParamName atau environment variable $EnvName.")
    }
    $found = Find-ExistingDirectory -Candidates $DiscoveryCandidates -Label $Label
    if ($found) { return $found }
    throw ("Sumber $Label tidak ditemukan. Lokasi yang sudah dicoba:`n" +
        (Get-TriedList -Label $Label) + "`n" +
        "Instal tool tersebut, atau tentukan lokasinya dengan -$ParamName " +
        "atau environment variable $EnvName.")
}

function Find-LatestTerminalIconsDirectory {
    param([string[]]$ParentDirs)
    $dirs = @()
    foreach ($parent in $ParentDirs) {
        if ([string]::IsNullOrWhiteSpace($parent)) { continue }
        Register-Tried -Label "Terminal-Icons" -Path (Join-PathSafe -Parent $parent -Child "*")
        if (-not (Test-Path -LiteralPath $parent -PathType Container)) { continue }
        $children = Get-ChildItem -LiteralPath $parent -Directory -ErrorAction SilentlyContinue
        foreach ($child in $children) { $dirs += $child }
    }
    if ($dirs.Count -eq 0) { return $null }
    # Pilih versi tertinggi; nama yang bukan versi dianggap 0.0.0.
    $sorted = $dirs | Sort-Object -Descending -Property `
        @{ Expression = { try { [version]$_.Name } catch { [version]"0.0.0" } } }, `
        @{ Expression = { $_.Name } }
    return $sorted[0].FullName
}

# ---------------------------------------------------------------------------
# File lisensi yang wajib menyertai binari yang didistribusikan.
# ---------------------------------------------------------------------------

# Teks lisensi lengkap yang harus ikut terkirim bersama Clink (GPL-3.0) dan
# eza (EUPL-1.2), plus penawaran tertulis Corresponding Source untuk Clink.
# File-file ini disalin apa adanya dari folder licenses/ di repo — jangan
# diedit isinya. Hilangnya salah satu file adalah kegagalan build, bukan
# warning: mengirim binari Clink/eza tanpa teks lisensinya akan melanggar
# syarat distribusi lisensi tersebut.
$LicenseTexts = @(
    @{ Source = (Join-Path $LicensesDir "GPL-3.0.txt"); Name = "GPL-3.0.txt" },
    @{ Source = (Join-Path $LicensesDir "EUPL-1.2.txt"); Name = "EUPL-1.2.txt" },
    @{ Source = (Join-Path $LicensesDir "SOURCE-OFFER.txt"); Name = "SOURCE-OFFER.txt" }
)

function Copy-LicenseTexts {
    param([string]$DestinationDir)
    foreach ($file in $LicenseTexts) {
        if (-not (Test-Path -LiteralPath $file.Source -PathType Leaf)) {
            throw ("File lisensi wajib tidak ditemukan: $($file.Source)`n" +
                "Pulihkan folder licenses/ di repo sebelum build.")
        }
        Copy-Item $file.Source (Join-Path $DestinationDir $file.Name) -Force
    }
}

# ---------------------------------------------------------------------------
# Resolve semua input build (param > env var > auto-discovery)
# ---------------------------------------------------------------------------

$StarshipOverride = Get-Override -ParamValue $StarshipPath -EnvName "TERMINALBEAUTIFIER_STARSHIP"
$EzaOverride = Get-Override -ParamValue $EzaPath -EnvName "TERMINALBEAUTIFIER_EZA"
$ClinkDirOverride = Get-Override -ParamValue $ClinkDir -EnvName "TERMINALBEAUTIFIER_CLINK_DIR"
$ClinkScriptsOverride = Get-Override -ParamValue $ClinkScriptsDir -EnvName "TERMINALBEAUTIFIER_CLINK_SCRIPTS"
$UiFontsOverride = Get-Override -ParamValue $UiFontsDir -EnvName "TERMINALBEAUTIFIER_UI_FONTS"
$NerdFontsOverride = Get-Override -ParamValue $NerdFontsDir -EnvName "TERMINALBEAUTIFIER_NERD_FONTS"
$TerminalIconsOverride = Get-Override -ParamValue $TerminalIconsDir -EnvName "TERMINALBEAUTIFIER_TERMINAL_ICONS"
$CustomTomlOverride = Get-Override -ParamValue $CustomStarshipToml -EnvName "TERMINALBEAUTIFIER_STARSHIP_TOML"

$programFiles = $env:ProgramFiles
$programFilesX86 = ${env:ProgramFiles(x86)}
$localAppData = $env:LOCALAPPDATA
$appData = $env:APPDATA
$windowsFontsDir = "C:\Windows\Fonts"

# starship.exe: PATH, Program Files, lalu lokasi lama sebagai kandidat terakhir.
$starshipCandidates = @(
    (Get-CommandPath -Name "starship"),
    (Join-PathSafe -Parent $programFiles -Child "starship\bin\starship.exe"),
    (Join-PathSafe -Parent $programFilesX86 -Child "starship\bin\starship.exe"),
    (Join-PathSafe -Parent $localAppData -Child "Microsoft\WinGet\Packages\starship\bin\starship.exe"),
    "C:\Program Files\starship\bin\starship.exe"
)
$StarshipExe = Resolve-ToolFile -Override $StarshipOverride `
    -DiscoveryCandidates $starshipCandidates -Label "starship.exe" `
    -ParamName "StarshipPath" -EnvName "TERMINALBEAUTIFIER_STARSHIP"

# eza.exe: PATH, lalu glob WinGet (eza-community.eza_* tanpa hash yang di-hardcode).
$ezaCandidates = @(
    (Get-CommandPath -Name "eza"),
    (Join-PathSafe -Parent $programFiles -Child "eza\eza.exe"),
    (Join-PathSafe -Parent $programFilesX86 -Child "eza\eza.exe")
)
$ezaCandidates += Get-GlobPaths -Pattern (Join-PathSafe -Parent $localAppData -Child "Microsoft\WinGet\Packages\eza-community.eza_*\eza.exe")
$EzaExe = Resolve-ToolFile -Override $EzaOverride `
    -DiscoveryCandidates $ezaCandidates -Label "eza.exe" `
    -ParamName "EzaPath" -EnvName "TERMINALBEAUTIFIER_EZA"

# Clink: Program Files, Program Files (x86), %LOCALAPPDATA%\clink.
$clinkCandidates = @(
    (Join-PathSafe -Parent $programFiles -Child "clink"),
    (Join-PathSafe -Parent $programFilesX86 -Child "clink"),
    (Join-PathSafe -Parent $localAppData -Child "clink"),
    "C:\Program Files (x86)\clink"
)
$ClinkDirResolved = Resolve-ToolDirectory -Override $ClinkDirOverride `
    -DiscoveryCandidates $clinkCandidates -Label "Clink directory" `
    -ParamName "ClinkDir" -EnvName "TERMINALBEAUTIFIER_CLINK_DIR"

# Skrip Clink (starship.lua, eza.lua): pertama folder repo assets\clink-scripts
# (vendored — supaya build jalan di PC mana pun dan di CI), lalu
# %LOCALAPPDATA%\clink, %APPDATA%\clink, dan folder instalasi Clink itu sendiri.
$clinkScriptsCandidates = @(
    (Join-Path -Path $RootDir -ChildPath "assets\clink-scripts"),
    (Join-PathSafe -Parent $localAppData -Child "clink"),
    (Join-PathSafe -Parent $appData -Child "clink"),
    $ClinkDirResolved
)
$ClinkScriptsDirResolved = Resolve-ToolDirectory -Override $ClinkScriptsOverride `
    -DiscoveryCandidates $clinkScriptsCandidates -Label "Clink scripts directory" `
    -ParamName "ClinkScriptsDir" -EnvName "TERMINALBEAUTIFIER_CLINK_SCRIPTS"

# Terminal-Icons: pakai versi terbaru yang terinstal, bukan versi yang di-hardcode.
if (-not [string]::IsNullOrWhiteSpace($TerminalIconsOverride)) {
    $TerminalIconsDirResolved = Resolve-ToolDirectory -Override $TerminalIconsOverride `
        -DiscoveryCandidates @() -Label "Terminal-Icons" `
        -ParamName "TerminalIconsDir" -EnvName "TERMINALBEAUTIFIER_TERMINAL_ICONS"
}
else {
    $documents = [Environment]::GetFolderPath('MyDocuments')
    $terminalIconsParents = @(
        (Join-PathSafe -Parent $documents -Child "PowerShell\Modules\Terminal-Icons"),
        (Join-PathSafe -Parent $env:USERPROFILE -Child "OneDrive\Documents\PowerShell\Modules\Terminal-Icons"),
        (Join-PathSafe -Parent $env:USERPROFILE -Child "Documents\PowerShell\Modules\Terminal-Icons"),
        (Join-PathSafe -Parent $programFiles -Child "PowerShell\Modules\Terminal-Icons"),
        (Join-PathSafe -Parent $programFiles -Child "WindowsPowerShell\Modules\Terminal-Icons"),
        (Join-PathSafe -Parent $programFilesX86 -Child "WindowsPowerShell\Modules\Terminal-Icons")
    )
    $TerminalIconsDirResolved = Find-LatestTerminalIconsDirectory -ParentDirs $terminalIconsParents
    if (-not $TerminalIconsDirResolved) {
        throw ("Sumber Terminal-Icons tidak ditemukan. Lokasi yang sudah dicoba:`n" +
            (Get-TriedList -Label "Terminal-Icons") + "`n" +
            "Instal modul Terminal-Icons, atau tentukan lokasinya dengan " +
            "-TerminalIconsDir atau environment variable TERMINALBEAUTIFIER_TERMINAL_ICONS.")
    }
}
$TerminalIconsVersion = Split-Path -Path $TerminalIconsDirResolved -Leaf
Write-Host "Terminal-Icons terdeteksi: $TerminalIconsVersion ($TerminalIconsDirResolved)"

# Font: daftar folder pencarian, bukan satu path yang di-hardcode.
# Lokasi lama D:\Fonts\... hanya kandidat terakhir.
if (-not [string]::IsNullOrWhiteSpace($UiFontsOverride)) {
    $UiFontSearchDirs = @($UiFontsOverride)
}
else {
    $UiFontSearchDirs = @(
        (Join-PathSafe -Parent $localAppData -Child "Microsoft\Windows\Fonts"),
        $windowsFontsDir,
        (Join-Path -Path $RootDir -ChildPath "tools\fonts"),
        "D:\Fonts\IoskeleyMono\IoskeleyMono\Normal\Hinted"
    )
}
if (-not [string]::IsNullOrWhiteSpace($NerdFontsOverride)) {
    $NerdFontSearchDirs = @($NerdFontsOverride)
}
else {
    $NerdFontSearchDirs = @(
        (Join-PathSafe -Parent $localAppData -Child "Microsoft\Windows\Fonts"),
        $windowsFontsDir,
        (Join-Path -Path $RootDir -ChildPath "tools\fonts"),
        "D:\Fonts\IoskeleyMono\IoskeleyMono-NerdFont\Normal"
    )
}

# starship.toml kustom: OPSIONAL. Jika tidak ada, preset kustom dilewati
# dengan warning (kecuali -RequireCustomPreset).
$CustomStarshipTomlResolved = $null
if (-not [string]::IsNullOrWhiteSpace($CustomTomlOverride)) {
    Register-Tried -Label "starship.toml" -Path $CustomTomlOverride
    if (Test-Path -LiteralPath $CustomTomlOverride -PathType Leaf) {
        $CustomStarshipTomlResolved = $CustomTomlOverride
    }
    elseif ($RequireCustomPreset) {
        throw ("Sumber starship.toml tidak ditemukan di lokasi yang kamu tentukan: $CustomTomlOverride`n" +
            "Periksa -CustomStarshipToml atau environment variable TERMINALBEAUTIFIER_STARSHIP_TOML.")
    }
    else {
        Write-Warning "starship.toml kustom tidak ditemukan di $CustomTomlOverride, preset custom-default.toml akan dilewati."
    }
}
else {
    $customTomlCandidates = @(
        (Join-PathSafe -Parent $env:USERPROFILE -Child ".config\starship.toml"),
        (Join-PathSafe -Parent $appData -Child "starship.toml")
    )
    $CustomStarshipTomlResolved = Find-ExistingFile -Candidates $customTomlCandidates -Label "starship.toml"
    if (-not $CustomStarshipTomlResolved) {
        if ($RequireCustomPreset) {
            throw ("Sumber starship.toml tidak ditemukan. Lokasi yang sudah dicoba:`n" +
                (Get-TriedList -Label "starship.toml") + "`n" +
                "Buat file starship.toml, atau tentukan lokasinya dengan -CustomStarshipToml " +
                "atau environment variable TERMINALBEAUTIFIER_STARSHIP_TOML, atau jalankan tanpa -RequireCustomPreset.")
        }
        Write-Warning "starship.toml kustom tidak ditemukan, preset custom-default.toml akan dilewati. Lanjutkan dengan 6 preset resmi Starship."
    }
}

Write-Host "=== Memeriksa aset UI (Icon & Ioskeley Mono) ===" -ForegroundColor Cyan
if (-not (Test-Path $AppIconPath)) {
    & (Join-Path $RootDir "scripts\generate-icon.ps1") -OutputPath $AppIconPath
}

New-Item -ItemType Directory -Path $UiFontsDestDir -Force | Out-Null
foreach ($uiFont in @("IoskeleyMono-Regular.ttf", "IoskeleyMono-SemiBold.ttf", "IoskeleyMono-Bold.ttf")) {
    $destUiFont = Join-Path $UiFontsDestDir $uiFont
    if (-not (Test-Path $destUiFont)) {
        $srcUiFont = Find-FileInDirectories -FileName $uiFont -Directories $UiFontSearchDirs -Label "UI Font ($uiFont)"
        if (-not $srcUiFont) {
            throw ("Sumber UI Font ($uiFont) tidak ditemukan. Folder yang sudah dicoba:`n" +
                (Get-TriedList -Label "UI Font ($uiFont)") + "`n" +
                "Instal font IoskeleyMono, atau tentukan folder sumbernya dengan " +
                "-UiFontsDir atau environment variable TERMINALBEAUTIFIER_UI_FONTS.")
        }
        Copy-Item $srcUiFont $destUiFont -Force
        Write-Host "Disalin UI font: $uiFont"
    }
}

Write-Host "=== Memeriksa file sumber payload ===" -ForegroundColor Cyan
Write-Host "starship: $StarshipExe"
Write-Host "eza: $EzaExe"
Write-Host "Clink: $ClinkDirResolved"
Write-Host "Skrip Clink: $ClinkScriptsDirResolved"
Write-Host "Terminal-Icons: $TerminalIconsDirResolved"
if ($CustomStarshipTomlResolved) {
    Write-Host "starship.toml kustom: $CustomStarshipTomlResolved"
}

if (Test-Path $StageDir) {
    Remove-Item $StageDir -Recurse -Force
}
New-Item -ItemType Directory -Path $StageDir -Force | Out-Null

try {
    # 1. bin
    $StageBin = Join-Path $StageDir "bin"
    New-Item -ItemType Directory -Path $StageBin -Force | Out-Null
    Copy-Item $StarshipExe (Join-Path $StageBin "starship.exe") -Force
    Copy-Item $EzaExe (Join-Path $StageBin "eza.exe") -Force

    # 2. clink binaries
    $StageClink = Join-Path $StageDir "clink"
    New-Item -ItemType Directory -Path $StageClink -Force | Out-Null
    $clinkFiles = @(
        "clink.bat",
        "clink_x64.exe",
        "clink_dll_x64.dll",
        "clink_x86.exe",
        "clink_dll_x86.dll",
        "default_inputrc",
        "default_settings",
        "LICENSE"
    )
    foreach ($cf in $clinkFiles) {
        $src = Join-Path $ClinkDirResolved $cf
        if (-not (Test-Path -LiteralPath $src -PathType Leaf)) {
            throw "Sumber Clink file ($cf) tidak ditemukan: $src"
        }
        Copy-Item $src (Join-Path $StageClink $cf) -Force
    }

    # 3. clink scripts
    $StageClinkScripts = Join-Path $StageDir "clink-scripts"
    New-Item -ItemType Directory -Path $StageClinkScripts -Force | Out-Null
    foreach ($lua in @("starship.lua", "eza.lua")) {
        $src = Join-Path $ClinkScriptsDirResolved $lua
        if (-not (Test-Path -LiteralPath $src -PathType Leaf)) {
            throw "Sumber Clink script ($lua) tidak ditemukan: $src"
        }
        Copy-Item $src (Join-Path $StageClinkScripts $lua) -Force
    }

    # 4. fonts (4 core Nerd Font styles)
    $StageFonts = Join-Path $StageDir "fonts"
    New-Item -ItemType Directory -Path $StageFonts -Force | Out-Null
    $fontFiles = @(
        "IoskeleyMonoNerdFont-Regular.ttf",
        "IoskeleyMonoNerdFont-Bold.ttf",
        "IoskeleyMonoNerdFont-Italic.ttf",
        "IoskeleyMonoNerdFont-BoldItalic.ttf"
    )
    foreach ($ff in $fontFiles) {
        $src = Find-FileInDirectories -FileName $ff -Directories $NerdFontSearchDirs -Label "Font ($ff)"
        if (-not $src) {
            throw ("Sumber Font ($ff) tidak ditemukan. Lokasi yang sudah dicoba:`n" +
                (Get-TriedList -Label "Font ($ff)") + "`n" +
                "Instal IoskeleyMono Nerd Font, atau tentukan folder sumbernya dengan " +
                "-NerdFontsDir atau environment variable TERMINALBEAUTIFIER_NERD_FONTS.")
        }
        Copy-Item $src (Join-Path $StageFonts $ff) -Force
    }

    # 5. modules/Terminal-Icons/<versi terdeteksi>
    $StageModule = Join-Path $StageDir "modules\Terminal-Icons\$TerminalIconsVersion"
    New-Item -ItemType Directory -Path $StageModule -Force | Out-Null
    Copy-Item (Join-Path $TerminalIconsDirResolved "*") $StageModule -Recurse -Force

    # 6. presets (UTF-8 without BOM)
    $StagePresets = Join-Path $StageDir "presets"
    New-Item -ItemType Directory -Path $StagePresets -Force | Out-Null
    if ($CustomStarshipTomlResolved) {
        [System.IO.File]::Copy($CustomStarshipTomlResolved, (Join-Path $StagePresets "custom-default.toml"), $true)
    }
    else {
        Write-Warning "Melewati custom-default.toml karena starship.toml kustom tidak ditemukan."
    }

    $Utf8NoBom = New-Object System.Text.UTF8Encoding($false)
    $OfficialPresets = @(
        "tokyo-night",
        "catppuccin-powerline",
        "gruvbox-rainbow",
        "pastel-powerline",
        "jetpack",
        "pure-preset"
    )
    foreach ($preset in $OfficialPresets) {
        $psi = New-Object System.Diagnostics.ProcessStartInfo
        $psi.FileName = $StarshipExe
        $psi.Arguments = "preset $preset"
        $psi.RedirectStandardOutput = $true
        $psi.RedirectStandardError = $true
        $psi.StandardOutputEncoding = [System.Text.Encoding]::UTF8
        $psi.UseShellExecute = $false
        $psi.CreateNoWindow = $true

        $proc = [System.Diagnostics.Process]::Start($psi)
        $stdout = $proc.StandardOutput.ReadToEnd()
        $stderr = $proc.StandardError.ReadToEnd()
        $proc.WaitForExit()
        if ($proc.ExitCode -ne 0 -or [string]::IsNullOrWhiteSpace($stdout)) {
            throw "Gagal generate preset '$preset': $stderr"
        }

        $outPath = Join-Path $StagePresets "$preset.toml"
        [System.IO.File]::WriteAllText($outPath, $stdout, $Utf8NoBom)
    }

    # 7. licenses — teks lisensi menyertai binari yang didistribusikan.
    # payload.zip di-embed ke dalam exe dan diekstrak di PC pengguna, jadi
    # lisensi Clink (GPL-3.0) dan eza (EUPL-1.2) harus ada DI DALAM payload,
    # bukan hanya di arsip portable. LICENSE proyek dan THIRD-PARTY-NOTICES.md
    # ikut disalin supaya penerima payload punya daftar lengkapnya.
    $StageLicenses = Join-Path $StageDir "licenses"
    New-Item -ItemType Directory -Path $StageLicenses -Force | Out-Null
    foreach ($doc in @("LICENSE", "THIRD-PARTY-NOTICES.md")) {
        $src = Join-Path $RootDir $doc
        if (-not (Test-Path -LiteralPath $src -PathType Leaf)) {
            throw "File lisensi wajib tidak ditemukan: $src"
        }
        Copy-Item $src (Join-Path $StageLicenses $doc) -Force
    }
    Copy-LicenseTexts -DestinationDir $StageLicenses

    # Pack into Assets\payload.zip
    New-Item -ItemType Directory -Path $AssetsDir -Force | Out-Null
    if (Test-Path $PayloadZip) {
        Remove-Item $PayloadZip -Force
    }
    Add-Type -AssemblyName System.IO.Compression.FileSystem
    [System.IO.Compression.ZipFile]::CreateFromDirectory(
        $StageDir,
        $PayloadZip,
        [System.IO.Compression.CompressionLevel]::Optimal,
        $false
    )

    $zipSizeMB = [math]::Round((Get-Item $PayloadZip).Length / 1MB, 2)
    Write-Host "payload.zip berhasil dibuat ($zipSizeMB MB): $PayloadZip" -ForegroundColor Green
}
finally {
    if (Test-Path $StageDir) {
        Remove-Item $StageDir -Recurse -Force
    }
}

if ($PackOnly) {
    Write-Host "Mode -PackOnly selesai." -ForegroundColor Yellow
    exit 0
}

Write-Host "`n=== Publishing single-file TerminalBeautifier.exe ===" -ForegroundColor Cyan
if (Test-Path $DistDir) {
    Remove-Item $DistDir -Recurse -Force
}
New-Item -ItemType Directory -Path $DistDir -Force | Out-Null

$csproj = Join-Path $RootDir "src\TerminalBeautifier\TerminalBeautifier.csproj"
dotnet publish $csproj `
    -c Release `
    -r win-x64 `
    --self-contained true `
    -p:PublishSingleFile=true `
    -p:IncludeNativeLibrariesForSelfExtract=true `
    -p:EnableCompressionInSingleFile=true `
    -p:DebugType=none `
    -p:DebugSymbols=false `
    -o $DistDir

if ($LASTEXITCODE -ne 0) {
    throw "dotnet publish gagal dengan exit code $LASTEXITCODE"
}

$exePath = Join-Path $DistDir "TerminalBeautifier.exe"
$exeSizeMB = [math]::Round((Get-Item $exePath).Length / 1MB, 2)
Write-Host "`nBerhasil! Output: $exePath ($exeSizeMB MB)" -ForegroundColor Green

Write-Host "`n=== Membuat arsip portable untuk rilis ===" -ForegroundColor Cyan

# Versi diambil dari <Version> di csproj supaya nama arsip tidak pernah
# ketinggalan dari versi aplikasi.
$csprojText = Get-Content -LiteralPath $csproj -Raw
$versionMatch = [regex]::Match($csprojText, "<Version>([^<]+)</Version>")
$AppVersion = if ($versionMatch.Success) { $versionMatch.Groups[1].Value.Trim() } else { $null }
if ([string]::IsNullOrWhiteSpace($AppVersion)) {
    Write-Warning "Versi <Version> tidak ditemukan di $csproj, memakai 1.0.1 untuk nama arsip."
    $AppVersion = "1.0.1"
}
$PortableZipName = "TerminalBeautifier-v$AppVersion-windows-x64-portable.zip"
$PortableZip = Join-Path $DistDir $PortableZipName

if (Test-Path $PortableStageDir) {
    Remove-Item $PortableStageDir -Recurse -Force
}
New-Item -ItemType Directory -Path $PortableStageDir -Force | Out-Null
try {
    Copy-Item $exePath (Join-Path $PortableStageDir "TerminalBeautifier.exe") -Force
    foreach ($doc in @("README.md", "LICENSE", "THIRD-PARTY-NOTICES.md")) {
        $src = Join-Path $RootDir $doc
        if (-not (Test-Path -LiteralPath $src -PathType Leaf)) {
            throw "File wajib arsip portable tidak ditemukan: $src"
        }
        Copy-Item $src (Join-Path $PortableStageDir $doc) -Force
    }
    $PortableLicenses = Join-Path $PortableStageDir "licenses"
    New-Item -ItemType Directory -Path $PortableLicenses -Force | Out-Null
    Copy-LicenseTexts -DestinationDir $PortableLicenses

    if (Test-Path $PortableZip) {
        Remove-Item $PortableZip -Force
    }
    Add-Type -AssemblyName System.IO.Compression.FileSystem
    [System.IO.Compression.ZipFile]::CreateFromDirectory(
        $PortableStageDir,
        $PortableZip,
        [System.IO.Compression.CompressionLevel]::Optimal,
        $false
    )

    $portableSizeMB = [math]::Round((Get-Item $PortableZip).Length / 1MB, 2)
    Write-Host "Arsip portable berhasil dibuat ($portableSizeMB MB): $PortableZip" -ForegroundColor Green
}
finally {
    if (Test-Path $PortableStageDir) {
        Remove-Item $PortableStageDir -Recurse -Force
    }
}
