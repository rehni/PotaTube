<#
  Draws the icon of the program: the potato with a white triangle from the header of the window (MainWindow.xaml).
    tools\make-icon.ps1        writes src\app.ico (16 to 256 pixels) and docs\icon.png (512 pixels, for README)
  Run it again after a change of the color or the shape.
#>
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Drawing
$root = Split-Path $PSScriptRoot -Parent
$color = [Drawing.ColorTranslator]::FromHtml('#B5432B')      # c.accent in Theme.cs

function New-Picture([int]$size) {
    $b = New-Object Drawing.Bitmap $size, $size, ([Drawing.Imaging.PixelFormat]::Format32bppArgb)
    $g = [Drawing.Graphics]::FromImage($b)
    $g.SmoothingMode = 'AntiAlias'; $g.PixelOffsetMode = 'HighQuality'; $g.Clear([Drawing.Color]::Transparent)
    # in the header: a square of 34
    $k = $size / 34.0
    # small sizes fill the whole square, so the icon is not smaller than others on the taskbar
    $shape = 1.5, 18, 1, 11, 4, 7, 10, 6.6, 14.5, 6.3, 17, 8.2, 21.5, 7.4, 28, 6.2, 32.3, 8.8, 32.7, 15, 33.2, 22.5, 29.5, 26.4, 23.5, 26.9, 18.5, 27.3, 15.5, 28.8, 10.5, 28.5, 4.5, 28.1, 2, 24.5, 1.5, 18
    $f = 34 / 31.6; $at = { param($v, $middle) (17 + ($v - $middle) * $f) * $k }
    $points = [Drawing.PointF[]]@(for ($i = 0; $i -lt $shape.Count; $i += 2) { New-Object Drawing.PointF (& $at $shape[$i] 17.1), (& $at $shape[$i + 1] 17.6) })
    $potato = New-Object Drawing.Drawing2D.GraphicsPath; $potato.AddBeziers($points)
    $g.FillPath((New-Object Drawing.SolidBrush $color), $potato)
    # the eyes of the potato, only where they are more than dirt
    if ($size -ge 64) {
        $eye = New-Object Drawing.SolidBrush ([Drawing.ColorTranslator]::FromHtml('#7E2A19'))
        foreach ($e in @(6.6, 12.8, 1.0), @(27.6, 11.8, 0.9), @(8.6, 24.0, 0.9), @(26.2, 22.6, 1.1)) { $g.FillEllipse($eye, [single](($e[0] - $e[2] * 1.3) * $k), [single](($e[1] - $e[2] * 0.8) * $k), [single]($e[2] * 2.6 * $k), [single]($e[2] * 1.6 * $k)) }
    }
    $pts = [Drawing.PointF[]]@((New-Object Drawing.PointF (& $at 13 17.1), (& $at 11.4 17.6)), (New-Object Drawing.PointF (& $at 22.8 17.1), (& $at 17.2 17.6)), (New-Object Drawing.PointF (& $at 13 17.1), (& $at 23 17.6)))
    $g.FillPolygon([Drawing.Brushes]::White, $pts)
    $g.Dispose()
    $b
}
function Get-Png($bitmap) { $m = New-Object IO.MemoryStream; $bitmap.Save($m, [Drawing.Imaging.ImageFormat]::Png); return ,$m.ToArray() }
# small sizes as a bitmap: System.Drawing.Icon (tray, window of mpv) does not read PNG in icons
function Get-Dib($bitmap) {
    $n = $bitmap.Width; $m = New-Object IO.MemoryStream; $w = New-Object IO.BinaryWriter $m
    $w.Write([uint32]40); $w.Write([int32]$n); $w.Write([int32](2 * $n)); $w.Write([uint16]1); $w.Write([uint16]32)
    $w.Write([uint32]0); $w.Write([uint32]0); $w.Write([int32]0); $w.Write([int32]0); $w.Write([uint32]0); $w.Write([uint32]0)
    for ($y = $n - 1; $y -ge 0; $y--) { for ($x = 0; $x -lt $n; $x++) { $c = $bitmap.GetPixel($x, $y); $w.Write([byte]$c.B); $w.Write([byte]$c.G); $w.Write([byte]$c.R); $w.Write([byte]$c.A) } }
    $w.Write((New-Object byte[] ([Math]::Ceiling($n / 32.0) * 4 * $n)))      # mask, unused with 32 bits
    return ,$m.ToArray()
}

$sizes = 16, 20, 24, 32, 40, 48, 64, 128, 256
$images = New-Object Collections.Generic.List[byte[]]
foreach ($s in $sizes) { $p = New-Picture $s; $images.Add([byte[]]$(if ($s -ge 256) { Get-Png $p } else { Get-Dib $p })) }
$out = New-Object IO.MemoryStream; $w = New-Object IO.BinaryWriter $out
$w.Write([uint16]0); $w.Write([uint16]1); $w.Write([uint16]$sizes.Count)
$offset = 6 + 16 * $sizes.Count
for ($i = 0; $i -lt $sizes.Count; $i++) {
    $s = $sizes[$i]; $d = if ($s -ge 256) { 0 } else { $s }
    $w.Write([byte]$d); $w.Write([byte]$d); $w.Write([byte]0); $w.Write([byte]0)
    $w.Write([uint16]1); $w.Write([uint16]32); $w.Write([uint32]$images[$i].Length); $w.Write([uint32]$offset)
    $offset += $images[$i].Length
}
foreach ($p in $images) { $w.Write($p) }
[IO.File]::WriteAllBytes((Join-Path $root 'src\app.ico'), $out.ToArray())

New-Item -ItemType Directory -Force -Path (Join-Path $root 'docs') | Out-Null
(New-Picture 512).Save((Join-Path $root 'docs\icon.png'), [Drawing.Imaging.ImageFormat]::Png)
Write-Output 'Written: src\app.ico, docs\icon.png'
