param([string]$Out, [int]$Size = 1024, [switch]$Opaque)
Add-Type -AssemblyName System.Drawing
$s = $Size / 1024.0
$bmp = New-Object System.Drawing.Bitmap $Size, $Size
$g = [System.Drawing.Graphics]::FromImage($bmp)
$g.SmoothingMode = 'AntiAlias'; $g.InterpolationMode = 'HighQualityBicubic'; $g.PixelOffsetMode = 'HighQuality'
if ($Opaque) { $g.Clear([System.Drawing.Color]::White) } else { $g.Clear([System.Drawing.Color]::Transparent) }
$gold  = [System.Drawing.Color]::FromArgb(255, 211, 170, 106)
$cream = [System.Drawing.Color]::FromArgb(255, 236, 222, 196)
$goldB = New-Object System.Drawing.SolidBrush $gold
$creamB = New-Object System.Drawing.SolidBrush $cream
function P([double]$x, [double]$y) { New-Object System.Drawing.PointF ([float]($x * $s)), ([float]($y * $s)) }
function Fill-Path($brush, [scriptblock]$build) { $p = New-Object System.Drawing.Drawing2D.GraphicsPath; & $build $p; $p.CloseFigure(); $g.FillPath($brush, $p); $p.Dispose() }
function Fill-Poly($brush, $pts) { $g.FillPolygon($brush, [System.Drawing.PointF[]]$pts) }
function Bez($p0, $p1, $p2, $p3, [double]$t) { $u = 1 - $t; @(($u*$u*$u*$p0[0] + 3*$u*$u*$t*$p1[0] + 3*$u*$t*$t*$p2[0] + $t*$t*$t*$p3[0]), ($u*$u*$u*$p0[1] + 3*$u*$u*$t*$p1[1] + 3*$u*$t*$t*$p2[1] + $t*$t*$t*$p3[1])) }

# Tapered crescent: arc of a circle whose thickness grows from 0 at both tips to $max in the middle.
function Crescent([double]$cx, [double]$cy, [double]$r, [double]$a0, [double]$a1, [double]$max) {
  $outer = @(); $inner = @(); $n = 90
  for ($i = 0; $i -le $n; $i++) {
    $f = $i / $n; $a = ($a0 + ($a1 - $a0) * $f) * [Math]::PI / 180
    $t = $max * [Math]::Pow([Math]::Sin([Math]::PI * $f), 1.3)
    $outer += P ($cx + $r * [Math]::Cos($a)) ($cy + $r * [Math]::Sin($a))
    $inner += P ($cx + ($r - $t) * [Math]::Cos($a)) ($cy + ($r - $t) * [Math]::Sin($a))
  }
  [array]::Reverse($inner); Fill-Poly $goldB ($outer + $inner)
}
Crescent 512 610 400 128 238 58
Crescent 512 610 400 -58 52 58

# Four-point guiding star (FatePilot's), gold rim with cream heart.
function Star($brush, [double]$c, [double]$cy, [double]$r, [double]$w, [double]$k) {
  Fill-Path $brush { param($p)
    $p.AddBezier((P $c ($cy - $r)), (P ($c + $k) ($cy - $w)), (P ($c + $w) ($cy - $k)), (P ($c + $r * .95) $cy))
    $p.AddBezier((P ($c + $r * .95) $cy), (P ($c + $w) ($cy + $k)), (P ($c + $k) ($cy + $w)), (P $c ($cy + $r)))
    $p.AddBezier((P $c ($cy + $r)), (P ($c - $k) ($cy + $w)), (P ($c - $w) ($cy + $k)), (P ($c - $r * .95) $cy))
    $p.AddBezier((P ($c - $r * .95) $cy), (P ($c - $w) ($cy - $k)), (P ($c - $k) ($cy - $w)), (P $c ($cy - $r))) }
}
Star $goldB 512 150 118 30 8
Star $creamB 512 150 88 20 5

# Ground: two cream sweeps (FatePilot's wings, now the soil line).
Fill-Path $creamB { param($p)
  $p.AddBezier((P 205 790), (P 320 755), (P 440 775), (P 505 845))
  $p.AddBezier((P 505 845), (P 420 812), (P 310 800), (P 205 790)) }
Fill-Path $creamB { param($p)
  $p.AddBezier((P 819 790), (P 704 755), (P 584 775), (P 519 845))
  $p.AddBezier((P 519 845), (P 604 812), (P 714 800), (P 819 790)) }

# Stem: an S-curve (FatePilot's swirl) tapering from the soil to a curled tip under the star.
$segs = @(
  @(@(505, 985), @(585, 880), @(430, 760), @(470, 640)),
  @(@(470, 640), @(500, 545), @(585, 500), @(560, 395)),
  @(@(560, 395), @(545, 330), @(500, 300), @(470, 300))
)
$center = @()
foreach ($sg in $segs) { for ($i = 0; $i -lt 40; $i++) { $center += ,(Bez $sg[0] $sg[1] $sg[2] $sg[3] ($i / 40)) } }
$center += ,@(470, 300)
$left = @(); $right = @(); $n = $center.Count
for ($i = 0; $i -lt $n; $i++) {
  $a = $center[[Math]::Max(0, $i - 1)]; $b = $center[[Math]::Min($n - 1, $i + 1)]
  $dx = $b[0] - $a[0]; $dy = $b[1] - $a[1]; $len = [Math]::Sqrt($dx*$dx + $dy*$dy); if ($len -eq 0) { $len = 1 }
  $nx = -$dy / $len; $ny = $dx / $len
  $f = $i / ($n - 1); $w = 64 * [Math]::Pow(1 - $f, 0.85) + 3
  $left += P ($center[$i][0] + $nx * $w / 2) ($center[$i][1] + $ny * $w / 2)
  $right += P ($center[$i][0] - $nx * $w / 2) ($center[$i][1] - $ny * $w / 2)
}
[array]::Reverse($right); Fill-Poly $goldB ($left + $right)

# Two leaves: gold to the left, cream to the right, each with a vein.
function Leaf($brush, $vein, [double]$bx, [double]$by, [double]$tx, [double]$ty, [double]$bulge) {
  $dx = $tx - $bx; $dy = $ty - $by; $len = [Math]::Sqrt($dx*$dx + $dy*$dy); $nx = -$dy / $len * $bulge; $ny = $dx / $len * $bulge
  Fill-Path $brush { param($p)
    $p.AddBezier((P $bx $by), (P ($bx + $dx * .3 + $nx) ($by + $dy * .3 + $ny)), (P ($bx + $dx * .75 + $nx * .8) ($by + $dy * .75 + $ny * .8)), (P $tx $ty))
    $p.AddBezier((P $tx $ty), (P ($bx + $dx * .7 - $nx * .55) ($by + $dy * .7 - $ny * .55)), (P ($bx + $dx * .3 - $nx * .6) ($by + $dy * .3 - $ny * .6)), (P $bx $by)) }
  $pen = New-Object System.Drawing.Pen $vein, ([float](6 * $s)); $pen.StartCap = 'Round'; $pen.EndCap = 'Round'
  $g.DrawBezier($pen, (P ($bx + $dx * .06) ($by + $dy * .06)), (P ($bx + $dx * .35 + $nx * .2) ($by + $dy * .35 + $ny * .2)), (P ($bx + $dx * .65 + $nx * .15) ($by + $dy * .65 + $ny * .15)), (P ($bx + $dx * .9) ($by + $dy * .9)))
  $pen.Dispose()
}
Leaf $goldB $cream 478 640 255 520 -95
Leaf $creamB $gold 548 470 790 395 95

$g.Dispose()
$bmp.Save($Out, [System.Drawing.Imaging.ImageFormat]::Png)
$bmp.Dispose()
"saved $Out"
