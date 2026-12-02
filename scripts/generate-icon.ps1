param(
    [string]$OutputPath = (Join-Path $PSScriptRoot "..\src\TerminalBeautifier\Assets\app.ico"),
    [string]$PngOutputPath = (Join-Path $PSScriptRoot "..\src\TerminalBeautifier\Assets\icon.png")
)

$ErrorActionPreference = 'Stop'

Add-Type -AssemblyName PresentationCore
Add-Type -AssemblyName PresentationFramework
Add-Type -AssemblyName WindowsBase

function Pt([double]$x, [double]$y) {
    return [System.Windows.Point]::new($x, $y)
}

function Render-IconPng([int]$Size) {
    $visual = [System.Windows.Media.DrawingVisual]::new()
    $dc = $visual.RenderOpen()

    [double]$s = $Size
    [double]$pad = $s * 0.04
    [double]$rectSize = $s - ($pad * 2.0)
    [double]$radius = $s * 0.22

    # Background deep navy gradient
    $bgBrush = [System.Windows.Media.LinearGradientBrush]::new(
        [System.Windows.Media.Color]::FromRgb(11, 18, 33),
        [System.Windows.Media.Color]::FromRgb(20, 35, 71),
        45.0
    )
    $borderBrush = [System.Windows.Media.SolidColorBrush]::new([System.Windows.Media.Color]::FromRgb(37, 99, 235))
    $borderPen = [System.Windows.Media.Pen]::new($borderBrush, [Math]::Max(1.0, $s * 0.045))
    $rect = [System.Windows.Rect]::new($pad, $pad, $rectSize, $rectSize)
    $dc.DrawRoundedRectangle($bgBrush, $borderPen, $rect, $radius, $radius)

    # Subtle blueprint inner grid (draw for >= 24px)
    if ($Size -ge 24) {
        $gridColor = [System.Windows.Media.Color]::FromArgb(46, 96, 165, 250)
        $gridPen = [System.Windows.Media.Pen]::new(
            [System.Windows.Media.SolidColorBrush]::new($gridColor),
            [Math]::Max(0.75, $s * 0.014)
        )
        [double]$step = $rectSize / 4.0
        for ($i = 1; $i -le 3; $i++) {
            [double]$pos = $pad + ($step * $i)
            $dc.DrawLine($gridPen, (Pt $pos ($pad + ($radius * 0.35))), (Pt $pos ($s - $pad - ($radius * 0.35))))
            $dc.DrawLine($gridPen, (Pt ($pad + ($radius * 0.35)) $pos), (Pt ($s - $pad - ($radius * 0.35)) $pos))
        }
    }

    # Terminal chevron ">"
    [double]$chevStroke = [Math]::Max(1.8, $s * 0.115)
    $chevBrush = [System.Windows.Media.LinearGradientBrush]::new(
        [System.Windows.Media.Color]::FromRgb(96, 165, 250),
        [System.Windows.Media.Color]::FromRgb(37, 99, 235),
        90.0
    )
    $chevPen = [System.Windows.Media.Pen]::new($chevBrush, $chevStroke)
    $chevPen.StartLineCap = [System.Windows.Media.PenLineCap]::Round
    $chevPen.EndLineCap = [System.Windows.Media.PenLineCap]::Round
    $chevPen.LineJoin = [System.Windows.Media.PenLineJoin]::Round

    $geo = [System.Windows.Media.StreamGeometry]::new()
    $ctx = $geo.Open()
    $ctx.BeginFigure((Pt ($s * 0.27) ($s * 0.33)), $false, $false)
    $ctx.LineTo((Pt ($s * 0.48) ($s * 0.50)), $true, $false)
    $ctx.LineTo((Pt ($s * 0.27) ($s * 0.67)), $true, $false)
    $ctx.Close()
    $geo.Freeze()
    $dc.DrawGeometry($null, $chevPen, $geo)

    # Prompt underscore "_"
    $underBrush = [System.Windows.Media.SolidColorBrush]::new([System.Windows.Media.Color]::FromRgb(224, 242, 254))
    $underPen = [System.Windows.Media.Pen]::new($underBrush, $chevStroke)
    $underPen.StartLineCap = [System.Windows.Media.PenLineCap]::Round
    $underPen.EndLineCap = [System.Windows.Media.PenLineCap]::Round
    $dc.DrawLine($underPen, (Pt ($s * 0.53) ($s * 0.67)), (Pt ($s * 0.74) ($s * 0.67)))

    # Blueprint accent dot / 4-point spark in top-right
    $sparkBrush = [System.Windows.Media.SolidColorBrush]::new([System.Windows.Media.Color]::FromRgb(56, 189, 248))
    if ($Size -ge 32) {
        [double]$cx = $s * 0.73
        [double]$cy = $s * 0.27
        [double]$rOuter = $s * 0.085
        [double]$rInner = $s * 0.025
        $sparkGeo = [System.Windows.Media.StreamGeometry]::new()
        $sctx = $sparkGeo.Open()
        $sctx.BeginFigure((Pt $cx ($cy - $rOuter)), $true, $true)
        $sctx.LineTo((Pt ($cx + $rInner) ($cy - $rInner)), $true, $false)
        $sctx.LineTo((Pt ($cx + $rOuter) $cy), $true, $false)
        $sctx.LineTo((Pt ($cx + $rInner) ($cy + $rInner)), $true, $false)
        $sctx.LineTo((Pt $cx ($cy + $rOuter)), $true, $false)
        $sctx.LineTo((Pt ($cx - $rInner) ($cy + $rInner)), $true, $false)
        $sctx.LineTo((Pt ($cx - $rOuter) $cy), $true, $false)
        $sctx.LineTo((Pt ($cx - $rInner) ($cy - $rInner)), $true, $false)
        $sctx.Close()
        $sparkGeo.Freeze()
        $dc.DrawGeometry($sparkBrush, $null, $sparkGeo)
    }
    else {
        $dc.DrawEllipse($sparkBrush, $null, (Pt ($s * 0.73) ($s * 0.27)), $s * 0.06, $s * 0.06)
    }

    $dc.Close()

    $rtb = [System.Windows.Media.Imaging.RenderTargetBitmap]::new(
        $Size, $Size, 96, 96, [System.Windows.Media.PixelFormats]::Pbgra32
    )
    $rtb.Render($visual)

    $encoder = [System.Windows.Media.Imaging.PngBitmapEncoder]::new()
    $encoder.Frames.Add([System.Windows.Media.Imaging.BitmapFrame]::Create($rtb))
    $ms = [System.IO.MemoryStream]::new()
    $encoder.Save($ms)
    return ,$ms.ToArray()
}

$sizes = @(16, 24, 32, 48, 64, 128, 256)
$images = @()
foreach ($sz in $sizes) {
    $png = Render-IconPng -Size $sz
    $images += [PSCustomObject]@{
        Size = $sz
        Bytes = $png
    }
}

$outDir = Split-Path -Parent $OutputPath
if (-not (Test-Path $outDir)) {
    New-Item -ItemType Directory -Path $outDir -Force | Out-Null
}

$fs = [System.IO.File]::Open($OutputPath, [System.IO.FileMode]::Create, [System.IO.FileAccess]::Write)
$bw = [System.IO.BinaryWriter]::new($fs)
try {
    $bw.Write([uint16]0)
    $bw.Write([uint16]1)
    $bw.Write([uint16]$images.Count)

    [uint32]$offset = 6 + (16 * $images.Count)
    foreach ($img in $images) {
        [byte]$dimByte = if ($img.Size -ge 256) { 0 } else { [byte]$img.Size }
        $bw.Write($dimByte)
        $bw.Write($dimByte)
        $bw.Write([byte]0)
        $bw.Write([byte]0)
        $bw.Write([uint16]1)
        $bw.Write([uint16]32)
        $bw.Write([uint32]$img.Bytes.Length)
        $bw.Write([uint32]$offset)
        $offset += [uint32]$img.Bytes.Length
    }

    foreach ($img in $images) {
        $bw.Write($img.Bytes)
    }
}
finally {
    $bw.Dispose()
    $fs.Dispose()
}

$icoBytes = [System.IO.File]::ReadAllBytes($OutputPath)
Write-Host ("Generated multi-res ICO ({0} bytes, header={1:X2}-{2:X2}-{3:X2}-{4:X2}): {5}" -f $icoBytes.Length, $icoBytes[0], $icoBytes[1], $icoBytes[2], $icoBytes[3], $OutputPath) -ForegroundColor Green

$png256 = $images | Where-Object { $_.Size -eq 256 } | Select-Object -First 1
if ($png256 -and -not [string]::IsNullOrWhiteSpace($PngOutputPath)) {
    [System.IO.File]::WriteAllBytes($PngOutputPath, $png256.Bytes)
    Write-Host "Generated 256x256 PNG: $PngOutputPath" -ForegroundColor Green
}
