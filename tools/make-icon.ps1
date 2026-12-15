# Regenerates src/ServiceManager/Assets/app.ico (a blue database cylinder, same shape as the tray icon).
# Usage: powershell -ExecutionPolicy Bypass -File tools\make-icon.ps1
Add-Type -AssemblyName System.Drawing
Add-Type -AssemblyName System.Windows.Forms

function New-DatabaseBitmap([int]$size, [System.Drawing.Color]$color) {
    $bmp = New-Object System.Drawing.Bitmap $size, $size
    $g = [System.Drawing.Graphics]::FromImage($bmp)
    $g.SmoothingMode = 'AntiAlias'
    $g.PixelOffsetMode = 'HighQuality'

    $s = [single]$size
    $x = $s * 0.14; $w = $s * 0.72; $top = $s * 0.06; $bottom = $s * 0.94; $eh = $s * 0.26
    $stroke = [Math]::Max(1.0, $s / 16)
    $outline = [System.Windows.Forms.ControlPaint]::Dark($color, 0.25)
    $light = [System.Windows.Forms.ControlPaint]::Light($color, 0.6)

    $path = New-Object System.Drawing.Drawing2D.GraphicsPath
    $path.AddArc($x, $bottom - $eh, $w, $eh, 0, 180)
    $path.AddLine($x, $bottom - $eh / 2, $x, $top + $eh / 2)
    $path.AddArc($x, $top, $w, $eh, 180, 180)
    $path.AddLine($x + $w, $top + $eh / 2, $x + $w, $bottom - $eh / 2)
    $path.CloseFigure()

    $rect = New-Object System.Drawing.RectangleF $x, $top, $w, ($bottom - $top)
    $brush = New-Object System.Drawing.Drawing2D.LinearGradientBrush $rect, ([System.Windows.Forms.ControlPaint]::Light($color, 0.15)), $color, ([System.Drawing.Drawing2D.LinearGradientMode]::Horizontal)
    $g.FillPath($brush, $path)

    $bandPen = New-Object System.Drawing.Pen ([System.Drawing.Color]::FromArgb(200, 255, 255, 255)), $stroke
    $span = ($bottom - $eh / 2) - ($top + $eh / 2)
    foreach ($i in 1, 2) {
        $cy = $top + $eh / 2 + $span * $i / 3
        $g.DrawArc($bandPen, $x + $stroke / 2, $cy - $eh / 2, $w - $stroke, $eh, 15, 150)
    }
    $topBrush = New-Object System.Drawing.SolidBrush $light
    $g.FillEllipse($topBrush, $x, $top, $w, $eh)
    $pen = New-Object System.Drawing.Pen $outline, $stroke
    $g.DrawPath($pen, $path)
    $g.DrawEllipse($pen, $x, $top, $w, $eh)
    $g.Dispose()
    return $bmp
}

$color = [System.Drawing.Color]::FromArgb(56, 139, 253)
$sizes = 16, 20, 24, 32, 40, 48, 64, 128, 256
$images = foreach ($size in $sizes) {
    $bmp = New-DatabaseBitmap $size $color
    $ms = New-Object System.IO.MemoryStream
    $bmp.Save($ms, [System.Drawing.Imaging.ImageFormat]::Png)
    $bmp.Dispose()
    , $ms.ToArray()
}

$out = Join-Path $PSScriptRoot '..\src\ServiceManager\Assets\app.ico'
$fs = [System.IO.File]::Create($out)
$bw = New-Object System.IO.BinaryWriter $fs
$bw.Write([uint16]0); $bw.Write([uint16]1); $bw.Write([uint16]$sizes.Count)
$offset = 6 + 16 * $sizes.Count
for ($i = 0; $i -lt $sizes.Count; $i++) {
    $dim = if ($sizes[$i] -ge 256) { 0 } else { $sizes[$i] }
    $bw.Write([byte]$dim); $bw.Write([byte]$dim); $bw.Write([byte]0); $bw.Write([byte]0)
    $bw.Write([uint16]1); $bw.Write([uint16]32)
    $bw.Write([uint32]$images[$i].Length); $bw.Write([uint32]$offset)
    $offset += $images[$i].Length
}
foreach ($img in $images) { $bw.Write($img) }
$bw.Close()
Write-Host "Wrote $out"
