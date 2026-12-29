# Generates src\ThockWin\Resources\thock.ico (256x256 PNG-in-ICO) and icon.png.
Add-Type -AssemblyName System.Drawing
$out = Split-Path -Parent $MyInvocation.MyCommand.Path
$size = 256
$bmp = New-Object System.Drawing.Bitmap($size, $size, [System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
$g = [System.Drawing.Graphics]::FromImage($bmp)
$g.SmoothingMode = [System.Drawing.Drawing2D.SmoothingMode]::AntiAlias
$g.TextRenderingHint = [System.Drawing.Text.TextRenderingHint]::AntiAliasGridFit
$g.Clear([System.Drawing.Color]::Transparent)

# rounded square background with gradient
$path = New-Object System.Drawing.Drawing2D.GraphicsPath
$r = 48
$rect = New-Object System.Drawing.RectangleF(8, 8, 240, 240)
$path.AddArc($rect.X, $rect.Y, $r, $r, 180, 90)
$path.AddArc($rect.Right - $r, $rect.Y, $r, $r, 270, 90)
$path.AddArc($rect.Right - $r, $rect.Bottom - $r, $r, $r, 0, 90)
$path.AddArc($rect.X, $rect.Bottom - $r, $r, $r, 90, 90)
$path.CloseFigure()
$brush = New-Object System.Drawing.Drawing2D.LinearGradientBrush($rect, [System.Drawing.Color]::FromArgb(255, 34, 36, 54), [System.Drawing.Color]::FromArgb(255, 14, 14, 20), 60)
$g.FillPath($brush, $path)

# keycap
$keyRect = New-Object System.Drawing.RectangleF(58, 52, 140, 118)
$kp = New-Object System.Drawing.Drawing2D.GraphicsPath
$kr = 22
$kp.AddArc($keyRect.X, $keyRect.Y, $kr, $kr, 180, 90)
$kp.AddArc($keyRect.Right - $kr, $keyRect.Y, $kr, $kr, 270, 90)
$kp.AddArc($keyRect.Right - $kr, $keyRect.Bottom - $kr, $kr, $kr, 0, 90)
$kp.AddArc($keyRect.X, $keyRect.Bottom - $kr, $kr, $kr, 90, 90)
$kp.CloseFigure()
$keyBrush = New-Object System.Drawing.Drawing2D.LinearGradientBrush($keyRect, [System.Drawing.Color]::FromArgb(255, 246, 247, 252), [System.Drawing.Color]::FromArgb(255, 200, 206, 224), 90)
$g.FillPath($keyBrush, $kp)
$pen = New-Object System.Drawing.Pen([System.Drawing.Color]::FromArgb(255, 108, 142, 255), 4)
$g.DrawPath($pen, $kp)

# letter T
$font = New-Object System.Drawing.Font("Segoe UI", 72, [System.Drawing.FontStyle]::Bold, [System.Drawing.GraphicsUnit]::Pixel)
$sf = New-Object System.Drawing.StringFormat
$sf.Alignment = [System.Drawing.StringAlignment]::Center
$sf.LineAlignment = [System.Drawing.StringAlignment]::Center
$g.DrawString("T", $font, [System.Drawing.Brushes]::Black, (New-Object System.Drawing.RectangleF(58, 54, 140, 112)), $sf)

# sound waves
$wavePen = New-Object System.Drawing.Pen([System.Drawing.Color]::FromArgb(255, 108, 142, 255), 9)
$wavePen.StartCap = [System.Drawing.Drawing2D.LineCap]::Round
$wavePen.EndCap = [System.Drawing.Drawing2D.LineCap]::Round
$g.DrawArc($wavePen, 96, 182, 64, 30, 200, 140)

$png = Join-Path $out 'icon.png'
$bmp.Save($png, [System.Drawing.Imaging.ImageFormat]::Png)
$g.Dispose(); $bmp.Dispose()

# ICO with PNG payload
$pngBytes = [IO.File]::ReadAllBytes($png)
$ico = New-Object System.IO.MemoryStream
$bw = New-Object System.IO.BinaryWriter($ico)
$bw.Write([UInt16]0); $bw.Write([UInt16]1); $bw.Write([UInt16]1)
$bw.Write([byte]0); $bw.Write([byte]0); $bw.Write([byte]0); $bw.Write([byte]0)
$bw.Write([UInt16]1); $bw.Write([UInt16]32)
$bw.Write([UInt32]$pngBytes.Length); $bw.Write([UInt32]22)
$bw.Write($pngBytes)
$bw.Flush()
[IO.File]::WriteAllBytes((Join-Path $out 'thock.ico'), $ico.ToArray())
Write-Output ("ico=" + (Get-Item (Join-Path $out 'thock.ico')).Length + " png=" + (Get-Item $png).Length)
