# Dessine src\icone.ico : une forme d'onde sonore blanche sur un carré bleu.
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Drawing
$images = foreach ($t in 16, 20, 24, 32, 48, 64, 256) {
    $b = [Drawing.Bitmap]::new($t, $t)
    $g = [Drawing.Graphics]::FromImage($b)
    $g.SmoothingMode = 'AntiAlias'
    $r = $t * 0.18; $d = 2 * $r; $m = $t - $d
    $fond = [Drawing.Drawing2D.GraphicsPath]::new()
    $fond.AddArc(0, 0, $d, $d, 180, 90); $fond.AddArc($m, 0, $d, $d, 270, 90)
    $fond.AddArc($m, $m, $d, $d, 0, 90); $fond.AddArc(0, $m, $d, $d, 90, 90); $fond.CloseFigure()
    $g.FillPath([Drawing.SolidBrush]::new([Drawing.Color]::FromArgb(29, 92, 134)), $fond)
    # Petites tailles : trois barres, sinon cinq.
    $hauteurs = if ($t -le 24) { 0.38, 0.70, 0.50 } else { 0.24, 0.50, 0.70, 0.40, 0.28 }
    $n = $hauteurs.Count
    $largeur = if ($n -eq 3) { $t * 0.15 } else { $t * 0.09 }
    $pas = if ($n -eq 3) { $t * 0.25 } else { $t * 0.16 }
    $depart = ($t - ($n - 1) * $pas - $largeur) / 2
    for ($i = 0; $i -lt $n; $i++) {
        $h = $t * $hauteurs[$i]
        $g.FillRectangle([Drawing.Brushes]::White, [single]($depart + $i * $pas), [single](($t - $h) / 2), [single]$largeur, [single]$h)
    }
    $g.Dispose()
    $flux = [IO.MemoryStream]::new()
    if ($t -eq 256) { $b.Save($flux, [Drawing.Imaging.ImageFormat]::Png) }
    else {
        # Format bitmap classique, lu par toutes les parties de Windows.
        $w = [IO.BinaryWriter]::new($flux)
        $w.Write([int]40); $w.Write([int]$t); $w.Write([int](2 * $t)); $w.Write([int16]1); $w.Write([int16]32)
        foreach ($z in 1..6) { $w.Write([int]0) }
        for ($y = $t - 1; $y -ge 0; $y--) { for ($x = 0; $x -lt $t; $x++) { $w.Write([int]$b.GetPixel($x, $y).ToArgb()) } }
        $w.Write([byte[]]::new([int]([Math]::Ceiling($t / 32) * 4 * $t)))
        $w.Flush()
    }
    $b.Dispose()
    @{ Taille = $t; Octets = $flux.ToArray() }
}
$sortie = [IO.MemoryStream]::new()
$w = [IO.BinaryWriter]::new($sortie)
$w.Write([int16]0); $w.Write([int16]1); $w.Write([int16]$images.Count)
$position = 6 + 16 * $images.Count
foreach ($i in $images) {
    $octet = [byte]($i.Taille % 256)
    $w.Write($octet); $w.Write($octet); $w.Write([byte]0); $w.Write([byte]0)
    $w.Write([int16]1); $w.Write([int16]32); $w.Write([int]$i.Octets.Length); $w.Write([int]$position)
    $position += $i.Octets.Length
}
foreach ($i in $images) { $w.Write([byte[]]$i.Octets) }
$w.Flush()
[IO.File]::WriteAllBytes((Join-Path (Split-Path $PSScriptRoot) 'src\icone.ico'), $sortie.ToArray())
