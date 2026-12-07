# Genera l'icona di LED Studio Lite (anello RGB luminoso su fondo scuro) in formato .ico multi-risoluzione + PNG.
param([string]$OutDir = (Join-Path $PSScriptRoot '..\src\LedStudio\Assets'))

Add-Type -AssemblyName System.Drawing
$ErrorActionPreference = 'Stop'
New-Item -ItemType Directory -Force $OutDir | Out-Null

function Get-HueColor([double]$h, [int]$a = 255) {
    $h = ($h % 360 + 360) % 360
    $c = 1.0; $x = 1 - [Math]::Abs((($h / 60) % 2) - 1)
    switch ([int][Math]::Floor($h / 60)) {
        0 { $r=$c;$g=$x;$b=0 } 1 { $r=$x;$g=$c;$b=0 } 2 { $r=0;$g=$c;$b=$x }
        3 { $r=0;$g=$x;$b=$c } 4 { $r=$x;$g=0;$b=$c } default { $r=$c;$g=0;$b=$x }
    }
    [System.Drawing.Color]::FromArgb($a, [int]($r*255), [int]($g*255), [int]($b*255))
}

function New-RoundRect([float]$x, [float]$y, [float]$w, [float]$h, [float]$r) {
    $p = New-Object System.Drawing.Drawing2D.GraphicsPath
    $d = $r * 2
    $p.AddArc($x, $y, $d, $d, 180, 90)
    $p.AddArc($x + $w - $d, $y, $d, $d, 270, 90)
    $p.AddArc($x + $w - $d, $y + $h - $d, $d, $d, 0, 90)
    $p.AddArc($x, $y + $h - $d, $d, $d, 90, 90)
    $p.CloseFigure(); $p
}

function New-IconBitmap([int]$s) {
    $bmp = New-Object System.Drawing.Bitmap $s, $s, ([System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
    $g = [System.Drawing.Graphics]::FromImage($bmp)
    $g.SmoothingMode = 'AntiAlias'; $g.PixelOffsetMode = 'HighQuality'; $g.CompositingQuality = 'HighQuality'
    $g.Clear([System.Drawing.Color]::Transparent)

    # Sfondo: quadrato arrotondato blu notte con gradiente
    $m = [Math]::Max(0.5, $s * 0.02)
    $bg = New-RoundRect $m $m ($s - 2*$m) ($s - 2*$m) ($s * 0.22)
    $rect = New-Object System.Drawing.RectangleF 0, 0, $s, $s
    $bgBrush = New-Object System.Drawing.Drawing2D.LinearGradientBrush $rect, ([System.Drawing.Color]::FromArgb(255,34,38,72)), ([System.Drawing.Color]::FromArgb(255,10,11,22)), 90.0
    $g.FillPath($bgBrush, $bg)
    if ($s -ge 32) {
        $edge = New-Object System.Drawing.Pen ([System.Drawing.Color]::FromArgb(60,255,255,255)), ([Math]::Max(1, $s*0.008))
        $g.DrawPath($edge, $bg)
    }
    $g.SetClip($bg)

    $cx = $s / 2.0; $cy = $s / 2.0
    $R = $s * 0.30
    $steps = 96
    $sweep = 360.0 / $steps

    # Alone luminoso (glow) dietro l'anello
    if ($s -ge 24) {
        # disegnato opaco su un livello separato e poi composto in trasparenza: niente bande
        foreach ($k in @(@{w=0.16;a=0.85;d=7}, @{w=0.12;a=0.55;d=14})) {
            $big = New-Object System.Drawing.Bitmap $s, $s, ([System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
            $lg = [System.Drawing.Graphics]::FromImage($big); $lg.SmoothingMode = 'AntiAlias'
            for ($i = 0; $i -lt $steps; $i++) {
                $pen = New-Object System.Drawing.Pen (Get-HueColor ($i*$sweep)), ($s * $k.w)
                $lg.DrawArc($pen, [float]($cx-$R), [float]($cy-$R), [float](2*$R), [float](2*$R), [float]($i*$sweep - 90), [float]($sweep + 1))
                $pen.Dispose()
            }
            $lg.Dispose()
            # sfocatura: riduzione + ingrandimento bicubico
            $sm = [Math]::Max(4, [int]($s / $k.d))
            $small = New-Object System.Drawing.Bitmap $sm, $sm, ([System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
            $sg = [System.Drawing.Graphics]::FromImage($small); $sg.InterpolationMode = 'HighQualityBicubic'
            $sg.DrawImage($big, 0, 0, $sm, $sm); $sg.Dispose(); $big.Dispose()
            $layer = New-Object System.Drawing.Bitmap $s, $s, ([System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
            $ug = [System.Drawing.Graphics]::FromImage($layer); $ug.InterpolationMode = 'HighQualityBicubic'; $ug.PixelOffsetMode = 'HighQuality'
            $ug.DrawImage($small, 0, 0, $s, $s); $ug.Dispose(); $small.Dispose()
            $cm = New-Object System.Drawing.Imaging.ColorMatrix
            $cm.Matrix33 = [float]$k.a
            $ia = New-Object System.Drawing.Imaging.ImageAttributes
            $ia.SetColorMatrix($cm)
            $g.DrawImage($layer, (New-Object System.Drawing.Rectangle 0, 0, $s, $s), 0, 0, $s, $s, 'Pixel', $ia)
            $layer.Dispose()
        }
    }
    # Anello arcobaleno
    $tw = $s * ($(if ($s -le 24) { 0.15 } else { 0.11 }))
    for ($i = 0; $i -lt $steps; $i++) {
        $pen = New-Object System.Drawing.Pen (Get-HueColor ($i*$sweep)), $tw
        $g.DrawArc($pen, [float]($cx-$R), [float]($cy-$R), [float](2*$R), [float](2*$R), [float]($i*$sweep - 90), [float]($sweep + 0.8))
        $pen.Dispose()
    }
    # Riflesso interno sottile
    if ($s -ge 48) {
        $hl = New-Object System.Drawing.Pen ([System.Drawing.Color]::FromArgb(90,255,255,255)), ($s*0.012)
        $r2 = $R - $tw*0.30
        $g.DrawArc($hl, [float]($cx-$r2), [float]($cy-$r2), [float](2*$r2), [float](2*$r2), 200, 80)
    }

    # LED centrale: bagliore radiale + nucleo bianco
    $n = 14
    for ($j = $n; $j -ge 1; $j--) {
        $gr = $s * (0.065 + 0.085 * $j / $n)
        $b = New-Object System.Drawing.SolidBrush ([System.Drawing.Color]::FromArgb(16, 170, 220, 255))
        $g.FillEllipse($b, [float]($cx-$gr), [float]($cy-$gr), [float](2*$gr), [float](2*$gr))
        $b.Dispose()
    }
    $cr = $s * 0.065
    $g.FillEllipse([System.Drawing.Brushes]::White, [float]($cx-$cr), [float]($cy-$cr), [float](2*$cr), [float](2*$cr))

    $g.Dispose(); $bmp
}

$sizes = 256, 128, 64, 48, 40, 32, 24, 20, 16
$pngs = @()
foreach ($s in $sizes) {
    $bmp = New-IconBitmap $s
    $ms = New-Object System.IO.MemoryStream
    $bmp.Save($ms, [System.Drawing.Imaging.ImageFormat]::Png)
    if ($s -eq 256) { $bmp.Save((Join-Path $OutDir 'LedStudio.png'), [System.Drawing.Imaging.ImageFormat]::Png) }
    $bmp.Dispose()
    $pngs += ,@($s, $ms.ToArray())
}

$out = New-Object System.IO.MemoryStream
$bw = New-Object System.IO.BinaryWriter $out
$bw.Write([UInt16]0); $bw.Write([UInt16]1); $bw.Write([UInt16]$pngs.Count)
$offset = 6 + 16 * $pngs.Count
foreach ($p in $pngs) {
    $s = $p[0]; $data = $p[1]
    $dim = $(if ($s -ge 256) { 0 } else { $s })
    $bw.Write([byte]$dim); $bw.Write([byte]$dim); $bw.Write([byte]0); $bw.Write([byte]0)
    $bw.Write([UInt16]1); $bw.Write([UInt16]32)
    $bw.Write([UInt32]$data.Length); $bw.Write([UInt32]$offset)
    $offset += $data.Length
}
foreach ($p in $pngs) { $bw.Write([byte[]]$p[1]) }
$bw.Flush()
[System.IO.File]::WriteAllBytes((Join-Path $OutDir 'LedStudio.ico'), $out.ToArray())
Write-Host "Icona creata in $OutDir"

