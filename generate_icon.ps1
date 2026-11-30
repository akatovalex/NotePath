Add-Type -AssemblyName System.Drawing

$sizes = @(16, 24, 32, 48, 64, 256)
$pngStreams = New-Object System.Collections.Generic.List[byte[]]

foreach ($size in $sizes) {
    $bmp = New-Object System.Drawing.Bitmap($size, $size, [System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
    $g = [System.Drawing.Graphics]::FromImage($bmp)
    $g.SmoothingMode = [System.Drawing.Drawing2D.SmoothingMode]::AntiAlias
    $g.PixelOffsetMode = [System.Drawing.Drawing2D.PixelOffsetMode]::HighQuality
    $g.Clear([System.Drawing.Color]::Transparent)

    $pad = [float]($size * 0.04)
    $diam = [float]($size - $pad * 2)

    # Тёмный круг-подложка
    $bgBrush = New-Object System.Drawing.SolidBrush([System.Drawing.Color]::FromArgb(255, 22, 24, 30))
    $g.FillEllipse($bgBrush, $pad, $pad, $diam, $diam)

    # Тонкий акцентный контур
    $borderWidth = [Math]::Max(1.0, [float]($size * 0.045))
    $borderPen = New-Object System.Drawing.Pen([System.Drawing.Color]::FromArgb(255, 99, 102, 241), $borderWidth)
    $g.DrawEllipse($borderPen, $pad + $borderWidth * 0.5, $pad + $borderWidth * 0.5, $diam - $borderWidth, $diam - $borderWidth)

    # Белый символ ноты (головка + штиль + флаг)
    $noteBrush = New-Object System.Drawing.SolidBrush([System.Drawing.Color]::FromArgb(255, 244, 246, 250))
    $stemWidth = [Math]::Max(1.4, [float]($size * 0.09))
    $notePen = New-Object System.Drawing.Pen([System.Drawing.Color]::FromArgb(255, 244, 246, 250), $stemWidth)
    $notePen.StartCap = [System.Drawing.Drawing2D.LineCap]::Round
    $notePen.EndCap = [System.Drawing.Drawing2D.LineCap]::Round

    $headW = [float]($size * 0.25)
    $headH = [float]($size * 0.19)
    $headX = [float]($size * 0.30)
    $headY = [float]($size * 0.58)
    $g.FillEllipse($noteBrush, $headX, $headY, $headW, $headH)

    $stemX = [float]($headX + $headW - $stemWidth * 0.45)
    $stemTop = [float]($size * 0.24)
    $stemBottom = [float]($headY + $headH * 0.45)
    $g.DrawLine($notePen, $stemX, $stemBottom, $stemX, $stemTop)

    # Флаг ноты
    $flagPath = New-Object System.Drawing.Drawing2D.GraphicsPath
    $flagPath.AddBezier(
        $stemX, $stemTop,
        [float]($stemX + $size * 0.22), [float]($stemTop + $size * 0.06),
        [float]($stemX + $size * 0.24), [float]($stemTop + $size * 0.20),
        [float]($stemX + $size * 0.14), [float]($stemTop + $size * 0.30)
    )
    $g.DrawPath($notePen, $flagPath)

    $ms = New-Object System.IO.MemoryStream
    $bmp.Save($ms, [System.Drawing.Imaging.ImageFormat]::Png)
    $pngStreams.Add($ms.ToArray())

    $flagPath.Dispose()
    $notePen.Dispose()
    $noteBrush.Dispose()
    $borderPen.Dispose()
    $bgBrush.Dispose()
    $g.Dispose()
    $bmp.Dispose()
    $ms.Dispose()
}

$outPath = Join-Path $PSScriptRoot "app.ico"
$fs = New-Object System.IO.FileStream($outPath, [System.IO.FileMode]::Create)
$bw = New-Object System.IO.BinaryWriter($fs)

# ICO Header
$bw.Write([UInt16]0)
$bw.Write([UInt16]1)
$bw.Write([UInt16]$sizes.Count)

$offset = 6 + 16 * $sizes.Count
for ($i = 0; $i -lt $sizes.Count; $i++) {
    $s = $sizes[$i]
    $data = $pngStreams[$i]
    $bw.Write([byte]($(if ($s -ge 256) { 0 } else { $s })))
    $bw.Write([byte]($(if ($s -ge 256) { 0 } else { $s })))
    $bw.Write([byte]0)
    $bw.Write([byte]0)
    $bw.Write([UInt16]1)
    $bw.Write([UInt16]32)
    $bw.Write([UInt32]$data.Length)
    $bw.Write([UInt32]$offset)
    $offset += $data.Length
}

foreach ($data in $pngStreams) {
    $bw.Write($data)
}

$bw.Dispose()
$fs.Dispose()
Write-Host "app.ico создан: $outPath"