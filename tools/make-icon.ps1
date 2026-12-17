# Generates src/SnapMark/Assets/snapmark.ico (multi-size, 32bpp DIB frames).
param([string]$Out = "$PSScriptRoot\..\src\SnapMark\Assets\snapmark.ico")
Add-Type -AssemblyName System.Drawing

function New-Frame([int]$s) {
    $bmp = New-Object System.Drawing.Bitmap($s, $s, [System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
    $g = [System.Drawing.Graphics]::FromImage($bmp)
    $g.SmoothingMode = 'AntiAlias'
    $g.Clear([System.Drawing.Color]::Transparent)
    $r = [single]($s * 0.24); $d = $r * 2; $m = [single]0; $w = [single]($s - 1)
    $path = New-Object System.Drawing.Drawing2D.GraphicsPath
    $path.AddArc($m, $m, $d, $d, 180, 90); $path.AddArc($w - $d, $m, $d, $d, 270, 90)
    $path.AddArc($w - $d, $w - $d, $d, $d, 0, 90); $path.AddArc($m, $w - $d, $d, $d, 90, 90)
    $path.CloseFigure()
    $brush = New-Object System.Drawing.Drawing2D.LinearGradientBrush((New-Object System.Drawing.PointF(0, 0)), (New-Object System.Drawing.PointF($s, $s)), [System.Drawing.Color]::FromArgb(255, 77, 145, 255), [System.Drawing.Color]::FromArgb(255, 37, 99, 235))
    $g.FillPath($brush, $path)
    $pw = [single][Math]::Max(1.5, $s * 0.085)
    $pen = New-Object System.Drawing.Pen([System.Drawing.Color]::White, $pw)
    $pen.StartCap = 'Round'; $pen.EndCap = 'Round'; $pen.LineJoin = 'Round'
    $a = [single]($s * 0.25); $b = [single]($s * 0.75); $l = [single]($s * 0.17)
    $g.DrawLines($pen, [System.Drawing.PointF[]]@((New-Object System.Drawing.PointF($a, ($a + $l))), (New-Object System.Drawing.PointF($a, $a)), (New-Object System.Drawing.PointF(($a + $l), $a))))
    $g.DrawLines($pen, [System.Drawing.PointF[]]@((New-Object System.Drawing.PointF(($b - $l), $a)), (New-Object System.Drawing.PointF($b, $a)), (New-Object System.Drawing.PointF($b, ($a + $l)))))
    $g.DrawLines($pen, [System.Drawing.PointF[]]@((New-Object System.Drawing.PointF($a, ($b - $l))), (New-Object System.Drawing.PointF($a, $b)), (New-Object System.Drawing.PointF(($a + $l), $b))))
    $g.DrawLines($pen, [System.Drawing.PointF[]]@((New-Object System.Drawing.PointF(($b - $l), $b)), (New-Object System.Drawing.PointF($b, $b)), (New-Object System.Drawing.PointF($b, ($b - $l)))))
    $dot = [single]($s * 0.14)
    $g.FillEllipse([System.Drawing.Brushes]::White, [single]($s / 2 - $dot / 2), [single]($s / 2 - $dot / 2), $dot, $dot)
    $g.Dispose()
    return $bmp
}

function Get-DibBytes($bmp) {
    $s = $bmp.Width
    $ms = New-Object System.IO.MemoryStream
    $bw = New-Object System.IO.BinaryWriter($ms)
    $bw.Write([int]40); $bw.Write([int]$s); $bw.Write([int]($s * 2)); $bw.Write([int16]1); $bw.Write([int16]32)
    $bw.Write([int]0); $bw.Write([int]0); $bw.Write([int]0); $bw.Write([int]0); $bw.Write([int]0); $bw.Write([int]0)
    for ($y = $s - 1; $y -ge 0; $y--) { for ($x = 0; $x -lt $s; $x++) { $c = $bmp.GetPixel($x, $y); $bw.Write([byte]$c.B); $bw.Write([byte]$c.G); $bw.Write([byte]$c.R); $bw.Write([byte]$c.A) } }
    $maskRow = [int]([Math]::Ceiling($s / 32.0) * 4)
    $bw.Write((New-Object byte[] ($maskRow * $s)))
    $bw.Flush(); return $ms.ToArray()
}

$sizes = 16, 20, 24, 32, 40, 48, 64, 128, 256
$frames = foreach ($s in $sizes) { $b = New-Frame $s; if ($s -eq 256) { $ms = New-Object System.IO.MemoryStream; $b.Save($ms, [System.Drawing.Imaging.ImageFormat]::Png); , $ms.ToArray() } else { , (Get-DibBytes $b) } }
$fs = [System.IO.File]::Create((Resolve-Path -LiteralPath (Split-Path $Out)).Path + "\" + (Split-Path $Out -Leaf))
$w = New-Object System.IO.BinaryWriter($fs)
$w.Write([int16]0); $w.Write([int16]1); $w.Write([int16]$sizes.Count)
$offset = 6 + 16 * $sizes.Count
for ($i = 0; $i -lt $sizes.Count; $i++) {
    $s = $sizes[$i]; $dim = if ($s -ge 256) { 0 } else { $s }
    $w.Write([byte]$dim); $w.Write([byte]$dim); $w.Write([byte]0); $w.Write([byte]0)
    $w.Write([int16]1); $w.Write([int16]32); $w.Write([int]$frames[$i].Length); $w.Write([int]$offset)
    $offset += $frames[$i].Length
}
foreach ($f in $frames) { $w.Write([byte[]]$f) }
$w.Close()
Write-Output "Icon written: $Out"
