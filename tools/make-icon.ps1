# Generates assets/app.ico (multi-resolution, PNG frames) for NetWatch.
# Usage: powershell -ExecutionPolicy Bypass -File tools\make-icon.ps1
Add-Type -AssemblyName System.Drawing

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$outPath = Join-Path $root 'assets\app.ico'
$null = New-Item -ItemType Directory -Force -Path (Split-Path -Parent $outPath)

function New-RoundedPath([float]$x, [float]$y, [float]$w, [float]$h, [float]$r) {
    $p = New-Object System.Drawing.Drawing2D.GraphicsPath
    $d = 2 * $r
    $p.AddArc($x, $y, $d, $d, 180, 90)
    $p.AddArc($x + $w - $d, $y, $d, $d, 270, 90)
    $p.AddArc($x + $w - $d, $y + $h - $d, $d, $d, 0, 90)
    $p.AddArc($x, $y + $h - $d, $d, $d, 90, 90)
    $p.CloseFigure()
    return $p
}

$sizes = @(16, 20, 24, 32, 40, 48, 64, 128, 256)
$frames = @()

foreach ($s in $sizes) {
    $bmp = New-Object System.Drawing.Bitmap($s, $s, [System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
    $g = [System.Drawing.Graphics]::FromImage($bmp)
    $g.SmoothingMode = [System.Drawing.Drawing2D.SmoothingMode]::AntiAlias
    $g.PixelOffsetMode = [System.Drawing.Drawing2D.PixelOffsetMode]::HighQuality
    $g.Clear([System.Drawing.Color]::Transparent)

    $pad = [Math]::Max(1.0, $s * 0.03)
    $radius = [Math]::Max(2.0, $s * 0.21)
    $rect = [System.Drawing.RectangleF]::new($pad, $pad, $s - 2 * $pad, $s - 2 * $pad)
    $path = New-RoundedPath $rect.X $rect.Y $rect.Width $rect.Height $radius

    $top = [System.Drawing.Color]::FromArgb(255, 26, 36, 47)
    $bottom = [System.Drawing.Color]::FromArgb(255, 11, 16, 22)
    $bg = New-Object System.Drawing.Drawing2D.LinearGradientBrush($rect, $top, $bottom, 90.0)
    $g.FillPath($bg, $path)
    $bg.Dispose()

    $borderPen = New-Object System.Drawing.Pen([System.Drawing.Color]::FromArgb(110, 63, 185, 80), [Math]::Max(1.0, $s * 0.015))
    $g.DrawPath($borderPen, $path)
    $borderPen.Dispose()

    # Wi-Fi arcs above a dot
    $cx = $s / 2.0
    $cy = $s * 0.70
    $arcPen = New-Object System.Drawing.Pen([System.Drawing.Color]::FromArgb(255, 63, 185, 80), [Math]::Max(1.2, $s * 0.065))
    $arcPen.StartCap = [System.Drawing.Drawing2D.LineCap]::Round
    $arcPen.EndCap = [System.Drawing.Drawing2D.LineCap]::Round
    foreach ($rr in @(0.14, 0.26, 0.38)) {
        $rad = $s * $rr
        $g.DrawArc($arcPen, $cx - $rad, $cy - $rad, 2 * $rad, 2 * $rad, 215, 110)
    }
    $arcPen.Dispose()

    $dotBrush = New-Object System.Drawing.SolidBrush([System.Drawing.Color]::FromArgb(255, 230, 237, 243))
    $dot = [Math]::Max(1.0, $s * 0.055)
    $g.FillEllipse($dotBrush, $cx - $dot, $cy - $dot, 2 * $dot, 2 * $dot)
    $dotBrush.Dispose()

    $g.Dispose()
    $path.Dispose()

    $ms = New-Object System.IO.MemoryStream
    $bmp.Save($ms, [System.Drawing.Imaging.ImageFormat]::Png)
    $frames += , $ms.ToArray()
    $ms.Dispose()
    $bmp.Dispose()
}

$ico = New-Object System.IO.MemoryStream
$bw = New-Object System.IO.BinaryWriter($ico)
$bw.Write([UInt16]0)              # reserved
$bw.Write([UInt16]1)              # icon type
$bw.Write([UInt16]$sizes.Count)   # image count

$offset = 6 + (16 * $sizes.Count)
for ($i = 0; $i -lt $sizes.Count; $i++) {
    $s = $sizes[$i]
    $w = if ($s -ge 256) { 0 } else { $s }
    $data = $frames[$i]
    $bw.Write([byte]$w)           # width
    $bw.Write([byte]$w)           # height
    $bw.Write([byte]0)            # palette
    $bw.Write([byte]0)            # reserved
    $bw.Write([UInt16]1)          # color planes
    $bw.Write([UInt16]32)         # bits per pixel
    $bw.Write([UInt32]$data.Length)
    $bw.Write([UInt32]$offset)
    $offset += $data.Length
}
foreach ($data in $frames) { $bw.Write($data) }
$bw.Flush()
[System.IO.File]::WriteAllBytes($outPath, $ico.ToArray())
$bw.Dispose()
$ico.Dispose()

Write-Host "Wrote $outPath ($((Get-Item $outPath).Length) bytes)"
