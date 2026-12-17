# Inno wizard artwork at 3x scale, based on the app's own icon.
Add-Type -AssemblyName System.Drawing
$icon = [Drawing.Icon]::new("$PSScriptRoot\..\src\SnapMark\Assets\snapmark.ico",256,256)
$logo = $icon.ToBitmap()
$logo.Save("$PSScriptRoot\..\dist\brand.png")
$panel = [Drawing.Bitmap]::new(492,942)
$g = [Drawing.Graphics]::FromImage($panel)
$g.SmoothingMode = 'AntiAlias'
$g.TextRenderingHint = 'AntiAliasGridFit'
$g.InterpolationMode = 'HighQualityBicubic'
$bg = [Drawing.Drawing2D.LinearGradientBrush]::new($panel.GetBounds([ref]([Drawing.GraphicsUnit]::Pixel)),[Drawing.Color]::FromArgb(16,26,48),[Drawing.Color]::FromArgb(29,82,177),65.0)
$g.FillRectangle($bg,0,0,492,942)
$line = [Drawing.Pen]::new([Drawing.Color]::FromArgb(65,132,203,255),2)
for ($i=0; $i -lt 19; $i++) {
    $g.DrawEllipse($line,(-350+12*$i),(593+11*$i),950,780)
    $g.DrawEllipse($line,(-80-12*$i),(-620-10*$i),950,780)
}
$g.DrawImage($logo,159,291,174,174)
$font = [Drawing.Font]::new('Segoe UI',62,[Drawing.FontStyle]::Bold,[Drawing.GraphicsUnit]::Pixel)
$width = $g.MeasureString('SnapMark',$font).Width
$g.DrawString('SnapMark',$font,[Drawing.Brushes]::White, [single]((492-$width)/2),[single]485)
$panel.Save("$PSScriptRoot\..\dist\welcome.png",[Drawing.Imaging.ImageFormat]::Png)
$font.Dispose(); $line.Dispose(); $bg.Dispose(); $g.Dispose(); $panel.Dispose(); $logo.Dispose(); $icon.Dispose()
