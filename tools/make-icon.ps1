# Draws the app icon (a browser window with a play button) and writes a multi-size .ico.
# Usage: .\tools\make-icon.ps1 [-Preview preview.png]
param([string]$Preview)

$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Drawing

$output = Join-Path $PSScriptRoot '..\src\LocalWebGamePlayer\Assets\AppIcon.ico'
$sizes = 16, 20, 24, 32, 40, 48, 64, 128, 256

function New-Color([string]$hex) { [System.Drawing.ColorTranslator]::FromHtml($hex) }

function New-RoundedRect([single]$x, [single]$y, [single]$w, [single]$h, [single]$r) {
    $path = New-Object System.Drawing.Drawing2D.GraphicsPath
    $d = 2 * $r
    $path.AddArc($x, $y, $d, $d, 180, 90)
    $path.AddArc($x + $w - $d, $y, $d, $d, 270, 90)
    $path.AddArc($x + $w - $d, $y + $h - $d, $d, $d, 0, 90)
    $path.AddArc($x, $y + $h - $d, $d, $d, 90, 90)
    $path.CloseFigure()
    return $path
}

# A triangle whose corners are softened by stroking it with a round-joined pen.
function Add-Play($g, $brush, [single]$cx, [single]$cy, [single]$height, [single]$round) {
    $width = $height * 0.88
    $left = $cx - $width / 3
    $points = [System.Drawing.PointF[]]@(
        (New-Object System.Drawing.PointF($left, ($cy - $height / 2))),
        (New-Object System.Drawing.PointF(($left + $width), $cy)),
        (New-Object System.Drawing.PointF($left, ($cy + $height / 2))))
    $pen = New-Object System.Drawing.Pen($brush, $round)
    $pen.LineJoin = [System.Drawing.Drawing2D.LineJoin]::Round
    $g.FillPolygon($brush, $points)
    $g.DrawPolygon($pen, $points)
    $pen.Dispose()
}

function New-IconBitmap([int]$size) {
    $bitmap = New-Object System.Drawing.Bitmap($size, $size, [System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
    $g = [System.Drawing.Graphics]::FromImage($bitmap)
    $g.SmoothingMode = [System.Drawing.Drawing2D.SmoothingMode]::AntiAlias
    $g.PixelOffsetMode = [System.Drawing.Drawing2D.PixelOffsetMode]::HighQuality
    # Everything below is laid out on a 256 x 256 canvas.
    $g.ScaleTransform($size / 256, $size / 256)

    $gradient = New-Object System.Drawing.Drawing2D.LinearGradientBrush(
        (New-Object System.Drawing.PointF(0, 0)),
        (New-Object System.Drawing.PointF(256, 256)),
        (New-Color '#38BDF8'),
        (New-Color '#6D4AFF'))
    $white = New-Object System.Drawing.SolidBrush([System.Drawing.Color]::White)

    $background = New-RoundedRect 8 8 240 240 56
    $g.FillPath($gradient, $background)

    if ($size -le 32) {
        # Small sizes keep only the play button so it stays readable.
        Add-Play $g $white 128 128 128 22
    }
    else {
        $window = New-RoundedRect 42 56 172 144 22
        $g.FillPath($white, $window)
        foreach ($x in 64, 86, 108) { $g.FillEllipse($gradient, $x, 71, 13, 13) }
        $g.FillRectangle($gradient, 42, 95, 172, 6)
        Add-Play $g $gradient 128 149 56 12
        $window.Dispose()
    }

    $background.Dispose(); $gradient.Dispose(); $white.Dispose(); $g.Dispose()
    return $bitmap
}

$images = foreach ($size in $sizes) {
    $bitmap = New-IconBitmap $size
    $stream = New-Object System.IO.MemoryStream
    $bitmap.Save($stream, [System.Drawing.Imaging.ImageFormat]::Png)
    $bitmap.Dispose()
    [pscustomobject]@{ Size = $size; Bytes = $stream.ToArray() }
}

# ICO container: header, one directory entry per image, then the PNG data.
New-Item -ItemType Directory -Force (Split-Path $output) | Out-Null
$file = New-Object System.IO.MemoryStream
$writer = New-Object System.IO.BinaryWriter($file)
$writer.Write([uint16]0); $writer.Write([uint16]1); $writer.Write([uint16]$images.Count)
$offset = 6 + 16 * $images.Count
foreach ($image in $images) {
    $dimension = [byte]($image.Size % 256)   # 0 means 256
    $writer.Write($dimension); $writer.Write($dimension)
    $writer.Write([byte]0); $writer.Write([byte]0)
    $writer.Write([uint16]1); $writer.Write([uint16]32)
    $writer.Write([uint32]$image.Bytes.Length); $writer.Write([uint32]$offset)
    $offset += $image.Bytes.Length
}
foreach ($image in $images) { $writer.Write([byte[]]$image.Bytes) }
$writer.Flush()
[System.IO.File]::WriteAllBytes([System.IO.Path]::GetFullPath($output), $file.ToArray())
$writer.Dispose()
Write-Host "Done: $([System.IO.Path]::GetFullPath($output))"

if ($Preview) {
    # Every size on a light and a dark strip.
    $sheet = New-Object System.Drawing.Bitmap(760, 600)
    $g = [System.Drawing.Graphics]::FromImage($sheet)
    $g.Clear((New-Color '#F3F3F3'))
    $g.FillRectangle((New-Object System.Drawing.SolidBrush((New-Color '#202020'))), 0, 300, 760, 300)
    foreach ($top in 0, 300) {
        $x = 20
        foreach ($size in 256, 128, 64, 48, 32, 24, 16) {
            $bitmap = New-IconBitmap $size
            $g.DrawImageUnscaled($bitmap, $x, $top + 22 + (256 - $size) / 2)
            $bitmap.Dispose()
            $x += $size + 22
        }
    }
    $g.Dispose()
    $sheet.Save($Preview, [System.Drawing.Imaging.ImageFormat]::Png)
    $sheet.Dispose()
}
