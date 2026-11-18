<#
  Generates src/WfpManager.App/Assets/app.ico: a shield with a filter funnel on a blue rounded tile.
  Each size is drawn natively (not downscaled) and stored as a PNG entry in the .ico.
  Usage: pwsh tools/make-icon.ps1 [-PreviewDir <folder>]
#>
param([string]$PreviewDir)

Add-Type -AssemblyName System.Drawing
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot -Parent
$out = Join-Path $root 'src/WfpManager.App/Assets/app.ico'
New-Item -ItemType Directory -Force (Split-Path $out) | Out-Null

function New-RoundedRect([single]$x, [single]$y, [single]$w, [single]$h, [single]$r) {
    $p = New-Object System.Drawing.Drawing2D.GraphicsPath
    $d = $r * 2
    $p.AddArc($x, $y, $d, $d, 180, 90)
    $p.AddArc($x + $w - $d, $y, $d, $d, 270, 90)
    $p.AddArc($x + $w - $d, $y + $h - $d, $d, $d, 0, 90)
    $p.AddArc($x, $y + $h - $d, $d, $d, 90, 90)
    $p.CloseFigure()
    return $p
}

function New-Shield([single]$s, [single]$cx, [single]$top, [single]$w, [single]$h) {
    # Flat top, straight sides, curved point at the bottom.
    $p = New-Object System.Drawing.Drawing2D.GraphicsPath
    $l = $cx - $w / 2; $r = $cx + $w / 2
    $shoulder = $top + $h * 0.45
    $p.AddLine($l, $top + $h * 0.08, $cx, $top)
    $p.AddLine($cx, $top, $r, $top + $h * 0.08)
    $p.AddLine($r, $top + $h * 0.08, $r, $shoulder)
    $p.AddBezier($r, $shoulder, $r, $top + $h * 0.78, $cx + $w * 0.18, $top + $h * 0.92, $cx, $top + $h)
    $p.AddBezier($cx, $top + $h, $cx - $w * 0.18, $top + $h * 0.92, $l, $top + $h * 0.78, $l, $shoulder)
    $p.CloseFigure()
    return $p
}

function New-Funnel([single]$cx, [single]$top, [single]$w, [single]$h) {
    $p = New-Object System.Drawing.Drawing2D.GraphicsPath
    $neck = $w * 0.16
    $p.AddPolygon([System.Drawing.PointF[]]@(
        [System.Drawing.PointF]::new($cx - $w / 2, $top),
        [System.Drawing.PointF]::new($cx + $w / 2, $top),
        [System.Drawing.PointF]::new($cx + $neck / 2, $top + $h * 0.55),
        [System.Drawing.PointF]::new($cx + $neck / 2, $top + $h),
        [System.Drawing.PointF]::new($cx - $neck / 2, $top + $h * 0.86),
        [System.Drawing.PointF]::new($cx - $neck / 2, $top + $h * 0.55)))
    return $p
}

function Render([int]$size) {
    $bmp = New-Object System.Drawing.Bitmap $size, $size, ([System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
    $g = [System.Drawing.Graphics]::FromImage($bmp)
    $g.SmoothingMode = 'AntiAlias'; $g.PixelOffsetMode = 'HighQuality'; $g.Clear([System.Drawing.Color]::Transparent)
    $s = [single]$size

    # Tile: deep blue -> teal gradient.
    $pad = [Math]::Max(0.5, $s * 0.03)
    $tile = New-RoundedRect $pad $pad ($s - 2 * $pad) ($s - 2 * $pad) ($s * 0.22)
    $grad = New-Object System.Drawing.Drawing2D.LinearGradientBrush ([System.Drawing.PointF]::new(0, 0)), ([System.Drawing.PointF]::new($s, $s)),
        ([System.Drawing.Color]::FromArgb(255, 18, 64, 160)), ([System.Drawing.Color]::FromArgb(255, 0, 150, 170))
    $g.FillPath($grad, $tile)

    # Shield: white outline with a translucent fill.
    $shield = New-Shield $s ($s / 2) ($s * 0.15) ($s * 0.60) ($s * 0.72)
    $g.FillPath((New-Object System.Drawing.SolidBrush ([System.Drawing.Color]::FromArgb(45, 255, 255, 255))), $shield)
    $pen = New-Object System.Drawing.Pen ([System.Drawing.Color]::White), ([Math]::Max(1.2, $s * 0.055))
    $pen.LineJoin = 'Round'
    $g.DrawPath($pen, $shield)

    # Funnel inside the shield (amber, for "filter").
    $funnel = New-Funnel ($s / 2) ($s * 0.33) ($s * 0.36) ($s * 0.36)
    $g.FillPath((New-Object System.Drawing.SolidBrush ([System.Drawing.Color]::FromArgb(255, 255, 196, 46))), $funnel)

    $g.Dispose()
    return $bmp
}

$sizes = 16, 24, 32, 48, 64, 128, 256
$images = foreach ($size in $sizes) {
    $bmp = Render $size
    if ($PreviewDir) { New-Item -ItemType Directory -Force $PreviewDir | Out-Null; $bmp.Save((Join-Path $PreviewDir "icon-$size.png")) }
    $ms = New-Object System.IO.MemoryStream
    $bmp.Save($ms, [System.Drawing.Imaging.ImageFormat]::Png); $bmp.Dispose()
    , $ms.ToArray()
}

# ICO container: ICONDIR + ICONDIRENTRY[] + PNG payloads.
$fs = [System.IO.File]::Create($out); $w = New-Object System.IO.BinaryWriter $fs
$w.Write([uint16]0); $w.Write([uint16]1); $w.Write([uint16]$sizes.Count)
$offset = 6 + 16 * $sizes.Count
for ($i = 0; $i -lt $sizes.Count; $i++) {
    $dim = if ($sizes[$i] -ge 256) { 0 } else { $sizes[$i] }
    $w.Write([byte]$dim); $w.Write([byte]$dim); $w.Write([byte]0); $w.Write([byte]0)
    $w.Write([uint16]1); $w.Write([uint16]32); $w.Write([uint32]$images[$i].Length); $w.Write([uint32]$offset)
    $offset += $images[$i].Length
}
foreach ($img in $images) { $w.Write($img) }
$w.Dispose()
"Wrote $out ($((Get-Item $out).Length) bytes, sizes: $($sizes -join ', '))"
