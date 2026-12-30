# Generates src/icon.ico for VoluHUD (dark rounded tile + lavender border + speaker glyph).
# Run from the repository root:  powershell -NoProfile -ExecutionPolicy Bypass -File tools\make-icon.ps1
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Drawing

$root = Split-Path -Parent (Split-Path -Parent $MyInvocation.MyCommand.Path)
$outPath = Join-Path $root 'src\icon.ico'

function New-RoundedPath([System.Drawing.RectangleF]$r, [float]$radius) {
    $d = $radius * 2
    $p = New-Object System.Drawing.Drawing2D.GraphicsPath
    $p.AddArc($r.X, $r.Y, $d, $d, 180, 90)
    $p.AddArc($r.Right - $d, $r.Y, $d, $d, 270, 90)
    $p.AddArc($r.Right - $d, $r.Bottom - $d, $d, $d, 0, 90)
    $p.AddArc($r.X, $r.Bottom - $d, $d, $d, 90, 90)
    $p.CloseFigure()
    return $p
}

# --- render the 256x256 master -------------------------------------------------
$bmp = New-Object System.Drawing.Bitmap 256, 256, ([System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
$g = [System.Drawing.Graphics]::FromImage($bmp)
$g.SmoothingMode = [System.Drawing.Drawing2D.SmoothingMode]::AntiAlias
$g.PixelOffsetMode = [System.Drawing.Drawing2D.PixelOffsetMode]::HighQuality
$g.TextRenderingHint = [System.Drawing.Text.TextRenderingHint]::AntiAlias
$g.Clear([System.Drawing.Color]::Transparent)

$tile = New-RoundedPath (New-Object System.Drawing.RectangleF 10, 10, 236, 236) 52
$bgBrush = New-Object System.Drawing.Drawing2D.LinearGradientBrush (New-Object System.Drawing.PointF 0, 0), (New-Object System.Drawing.PointF 0, 256), ([System.Drawing.Color]::FromArgb(255, 52, 52, 58)), ([System.Drawing.Color]::FromArgb(255, 34, 34, 38))
$g.FillPath($bgBrush, $tile)
$borderPen = New-Object System.Drawing.Pen ([System.Drawing.Color]::FromArgb(255, 180, 142, 173)), 9
$borderPen.LineJoin = [System.Drawing.Drawing2D.LineJoin]::Round
$g.DrawPath($borderPen, $tile)

# speaker glyph (Segoe MDL2 Assets: E767 = Volume)
$font = New-Object System.Drawing.Font 'Segoe MDL2 Assets', 148, ([System.Drawing.FontStyle]::Regular), ([System.Drawing.GraphicsUnit]::Pixel)
$sf = New-Object System.Drawing.StringFormat
$sf.Alignment = [System.Drawing.StringAlignment]::Center
$sf.LineAlignment = [System.Drawing.StringAlignment]::Center
$glyphBrush = New-Object System.Drawing.SolidBrush ([System.Drawing.Color]::FromArgb(255, 230, 214, 228))
$g.DrawString([string][char]0xE767, $font, $glyphBrush, (New-Object System.Drawing.RectangleF 0, 4, 256, 248), $sf)

# small 3-bar level indicator under the glyph
$barBrush = New-Object System.Drawing.SolidBrush ([System.Drawing.Color]::FromArgb(255, 180, 142, 173))
$heights = @(14, 22, 30)
for ($i = 0; $i -lt 3; $i++) {
    $h = $heights[$i]
    $x = 96 + $i * 24
    $p = New-RoundedPath (New-Object System.Drawing.RectangleF $x, (190 - $h), 14, $h) 5
    $g.FillPath($barBrush, $p)
    $p.Dispose()
}
$g.Dispose()
if ($env:VOLUHUD_ICON_PREVIEW) { $bmp.Save($env:VOLUHUD_ICON_PREVIEW, [System.Drawing.Imaging.ImageFormat]::Png) }

# --- build a multi-size .ico (32bpp DIB entries) --------------------------------
$sizes = @(16, 24, 32, 48, 64, 128, 256)
$images = New-Object System.Collections.Generic.List[byte[]]

foreach ($s in $sizes) {
    $b = New-Object System.Drawing.Bitmap $s, $s, ([System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
    $gb = [System.Drawing.Graphics]::FromImage($b)
    $gb.InterpolationMode = [System.Drawing.Drawing2D.InterpolationMode]::HighQualityBicubic
    $gb.PixelOffsetMode = [System.Drawing.Drawing2D.PixelOffsetMode]::HighQuality
    $gb.SmoothingMode = [System.Drawing.Drawing2D.SmoothingMode]::HighQuality
    $gb.Clear([System.Drawing.Color]::Transparent)
    $gb.DrawImage($bmp, 0, 0, $s, $s)
    $gb.Dispose()

    $ms = New-Object System.IO.MemoryStream
    $bw = New-Object System.IO.BinaryWriter $ms
    # BITMAPINFOHEADER
    $bw.Write([uint32]40)
    $bw.Write([int32]$s)
    $bw.Write([int32]($s * 2))
    $bw.Write([uint16]1)
    $bw.Write([uint16]32)
    $bw.Write([uint32]0)
    $bw.Write([uint32]0)
    $bw.Write([int32]0); $bw.Write([int32]0)
    $bw.Write([uint32]0); $bw.Write([uint32]0)
    # XOR bitmap: bottom-up BGRA
    for ($y = $s - 1; $y -ge 0; $y--) {
        for ($x = 0; $x -lt $s; $x++) {
            $c = $b.GetPixel($x, $y)
            $bw.Write([byte]$c.B); $bw.Write([byte]$c.G); $bw.Write([byte]$c.R); $bw.Write([byte]$c.A)
        }
    }
    # AND mask: all zeros (32bpp icons use the alpha channel), rows padded to 4 bytes
    $rowBytes = [int]([Math]::Ceiling($s / 32.0) * 4)
    $zeros = New-Object byte[] ($rowBytes * $s)
    $bw.Write($zeros)
    $bw.Flush()
    $images.Add($ms.ToArray())
    $bw.Dispose(); $ms.Dispose(); $b.Dispose()
}
$bmp.Dispose()

$out = New-Object System.IO.MemoryStream
$ow = New-Object System.IO.BinaryWriter $out
$ow.Write([uint16]0); $ow.Write([uint16]1); $ow.Write([uint16]$sizes.Count)
$offset = 6 + 16 * $sizes.Count
for ($i = 0; $i -lt $sizes.Count; $i++) {
    $s = $sizes[$i]
    $ow.Write([byte]($(if ($s -ge 256) { 0 } else { $s })))
    $ow.Write([byte]($(if ($s -ge 256) { 0 } else { $s })))
    $ow.Write([byte]0); $ow.Write([byte]0)
    $ow.Write([uint16]1); $ow.Write([uint16]32)
    $ow.Write([uint32]$images[$i].Length)
    $ow.Write([uint32]$offset)
    $offset += $images[$i].Length
}
for ($i = 0; $i -lt $sizes.Count; $i++) { $ow.Write($images[$i]) }
$ow.Flush()
[System.IO.File]::WriteAllBytes($outPath, $out.ToArray())
$ow.Dispose(); $out.Dispose()
Write-Output ("wrote {0} ({1} bytes)" -f $outPath, (Get-Item $outPath).Length)
