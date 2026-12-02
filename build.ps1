param(
    [switch]$PackOnly
)

$ErrorActionPreference = 'Stop'

$RootDir = $PSScriptRoot
$StageDir = Join-Path $RootDir "stage_payload"
$AssetsDir = Join-Path $RootDir "src\TerminalBeautifier\Assets"
$UiFontsDir = Join-Path $AssetsDir "Fonts"
$AppIconPath = Join-Path $AssetsDir "app.ico"
$PayloadZip = Join-Path $AssetsDir "payload.zip"
$DistDir = Join-Path $RootDir "dist"

$StarshipExe = "C:\Program Files\starship\bin\starship.exe"
$EzaExe = "C:\Users\Rahma\AppData\Local\Microsoft\WinGet\Packages\eza-community.eza_Microsoft.Winget.Source_8wekyb3d8bbwe\eza.exe"
$ClinkDir = "C:\Program Files (x86)\clink"
$ClinkScriptsDir = "C:\Users\Rahma\AppData\Local\clink"
$SourceUiFontsDir = "D:\Fonts\IoskeleyMono\IoskeleyMono\Normal\Hinted"
$SourceNerdFontsDir = "D:\Fonts\IoskeleyMono\IoskeleyMono-NerdFont\Normal"
$FallbackFontsDir = "C:\Windows\Fonts"
$TerminalIconsDir = Join-Path $env:USERPROFILE "OneDrive\Documents\PowerShell\Modules\Terminal-Icons\0.11.0"
$CustomStarshipToml = Join-Path $env:USERPROFILE ".config\starship.toml"

if (-not (Test-Path $TerminalIconsDir)) {
    $TerminalIconsDir = Join-Path ([Environment]::GetFolderPath('MyDocuments')) "PowerShell\Modules\Terminal-Icons\0.11.0"
}

function Assert-SourceExists([string]$Path, [string]$Label) {
    if (-not (Test-Path $Path)) {
        throw "Sumber $Label tidak ditemukan: $Path"
    }
}

Write-Host "=== Memeriksa aset UI (Icon & Ioskeley Mono) ===" -ForegroundColor Cyan
if (-not (Test-Path $AppIconPath)) {
    & (Join-Path $RootDir "scripts\generate-icon.ps1") -OutputPath $AppIconPath
}

New-Item -ItemType Directory -Path $UiFontsDir -Force | Out-Null
foreach ($uiFont in @("IoskeleyMono-Regular.ttf", "IoskeleyMono-SemiBold.ttf", "IoskeleyMono-Bold.ttf")) {
    $destUiFont = Join-Path $UiFontsDir $uiFont
    if (-not (Test-Path $destUiFont)) {
        $srcUiFont = Join-Path $SourceUiFontsDir $uiFont
        Assert-SourceExists $srcUiFont "UI Font ($uiFont)"
        Copy-Item $srcUiFont $destUiFont -Force
        Write-Host "Disalin UI font: $uiFont"
    }
}

Write-Host "=== Memeriksa file sumber payload ===" -ForegroundColor Cyan
Assert-SourceExists $StarshipExe "starship.exe"
Assert-SourceExists $EzaExe "eza.exe"
Assert-SourceExists $ClinkDir "Clink directory"
Assert-SourceExists $ClinkScriptsDir "Clink scripts directory"
Assert-SourceExists $TerminalIconsDir "Terminal-Icons 0.11.0"
Assert-SourceExists $CustomStarshipToml "starship.toml"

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
        $src = Join-Path $ClinkDir $cf
        Assert-SourceExists $src "Clink file ($cf)"
        Copy-Item $src (Join-Path $StageClink $cf) -Force
    }

    # 3. clink scripts
    $StageClinkScripts = Join-Path $StageDir "clink-scripts"
    New-Item -ItemType Directory -Path $StageClinkScripts -Force | Out-Null
    foreach ($lua in @("starship.lua", "eza.lua")) {
        $src = Join-Path $ClinkScriptsDir $lua
        Assert-SourceExists $src "Clink script ($lua)"
        Copy-Item $src (Join-Path $StageClinkScripts $lua) -Force
    }

    # 4. fonts (4 core Nerd Font styles, preferring D:\Fonts\IoskeleyMono)
    $StageFonts = Join-Path $StageDir "fonts"
    New-Item -ItemType Directory -Path $StageFonts -Force | Out-Null
    $fontFiles = @(
        "IoskeleyMonoNerdFont-Regular.ttf",
        "IoskeleyMonoNerdFont-Bold.ttf",
        "IoskeleyMonoNerdFont-Italic.ttf",
        "IoskeleyMonoNerdFont-BoldItalic.ttf"
    )
    foreach ($ff in $fontFiles) {
        $src = Join-Path $SourceNerdFontsDir $ff
        if (-not (Test-Path $src)) {
            $src = Join-Path $FallbackFontsDir $ff
        }
        Assert-SourceExists $src "Font ($ff)"
        Copy-Item $src (Join-Path $StageFonts $ff) -Force
    }

    # 5. modules/Terminal-Icons/0.11.0
    $StageModule = Join-Path $StageDir "modules\Terminal-Icons\0.11.0"
    New-Item -ItemType Directory -Path $StageModule -Force | Out-Null
    Copy-Item (Join-Path $TerminalIconsDir "*") $StageModule -Recurse -Force

    # 6. presets (UTF-8 without BOM)
    $StagePresets = Join-Path $StageDir "presets"
    New-Item -ItemType Directory -Path $StagePresets -Force | Out-Null
    [System.IO.File]::Copy($CustomStarshipToml, (Join-Path $StagePresets "custom-default.toml"), $true)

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
