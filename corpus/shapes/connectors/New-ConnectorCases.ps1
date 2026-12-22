# Copyright (c) PowerSharp contributors. Licensed under the MIT license.
# Makes cases.json: pairs of shapes with a connector, in points. Fixed seed, so it is the same on every run.
param([string] $Out)
$rng = [Random]::new(911)
$cases = [System.Collections.Generic.List[object]]::new()
function Add-Case($set, $a, $b, $kind, $i, $j, $op, $extra) {
    $c = [ordered]@{ id = $cases.Count; set = $set; a = $a; b = $b; kind = $kind; i = $i; j = $j; op = $op }
    if ($extra) { foreach ($k in $extra.Keys) { $c[$k] = $extra[$k] } }
    $cases.Add($c)
}
function New-Box($type, $cx, $cy, $w, $h, $rot = 0) { [ordered]@{ type = $type; x = $cx - $w / 2; y = $cy - $h / 2; w = $w; h = $h; rot = $rot } }
$a = New-Box 1 450 300 140 70
# Every pair of sides at 25 places of the second shape.
foreach ($dx in -250, -60, 0, 60, 250) { foreach ($dy in -180, -50, 0, 50, 180) {
    $b = New-Box 1 (450 + $dx) (300 + $dy) 100 90
    foreach ($i in 1..4) { foreach ($j in 1..4) { Add-Case 'sides' $a $b 'elbow' $i $j 'none' } }
} }
# Small gaps, where stub lengths decide.
foreach ($gap in 4, 10, 16, 24, 40) {
    $b = New-Box 1 (450 + 70 + 50 + $gap) 300 100 90
    foreach ($i in 1..4) { foreach ($j in 1..4) { Add-Case 'gaps' $a $b 'elbow' $i $j 'none' } }
}
# Curved, on a part of the places.
foreach ($p in @(-250, -180), @(250, 50), @(60, 180), @(0, -180)) {
    $b = New-Box 1 (450 + $p[0]) (300 + $p[1]) 100 90
    foreach ($i in 1..4) { foreach ($j in 1..4) { Add-Case 'curved' $a $b 'curved' $i $j 'none' } }
}
# Turned shapes.
foreach ($rot in 20, 45, 70, 90, 135, 200) { foreach ($j in 1..4) { Add-Case 'turned' (New-Box 1 450 300 140 70 $rot) (New-Box 1 700 420 100 90) 'elbow' 4 $j 'none' } }
# One free end: the end of the connector stays where it was drawn.
foreach ($p in @(700, 420), @(450, 100), @(200, 310), @(460, 305)) { foreach ($i in 1..4) { Add-Case 'free' $a $null 'elbow' $i 0 'none' @{ fx = $p[0]; fy = $p[1] } } }
# Reroute of rectangles at the 25 places, all routings, and from another pair of sites.
foreach ($dx in -250, -60, 0, 60, 250) { foreach ($dy in -180, -50, 0, 50, 180) {
    if ($dx -eq 0 -and $dy -eq 0) { continue }
    $b = New-Box 1 (450 + $dx) (300 + $dy) 100 90
    foreach ($k in 'elbow', 'straight', 'curved') { Add-Case 'reroute' $a $b $k 1 1 'reroute' }
    Add-Case 'reroute' $a $b 'elbow' 4 3 'reroute'
} }
# Reroute of random shapes: rectangle, oval, diamond, triangle, hexagon, round rectangle, parallelogram, cylinder, pentagon.
$types = 1, 9, 4, 7, 10, 5, 2, 13, 12
foreach ($n in 1..160) {
    $s = New-Box $types[$rng.Next($types.Count)] $rng.Next(250, 700) $rng.Next(150, 400) $rng.Next(40, 180) $rng.Next(40, 160)
    $e = New-Box $types[$rng.Next($types.Count)] $rng.Next(100, 850) $rng.Next(80, 460) $rng.Next(40, 180) $rng.Next(40, 160)
    if ($n % 8 -eq 0) { $s.rot = $rng.Next(1, 360) }
    Add-Case 'random' $s $e ('elbow', 'straight', 'elbow', 'curved')[$n % 4] 1 1 'reroute'
}
# Moves of the second shape after the bend was moved.
foreach ($n in 1..12) {
    $b = New-Box 1 700 420 100 90
    $to = (@(700, 200), @(200, 420), @(460, 420), @(800, 420), @(700, 320), @(460, 120))[($n - 1) % 6]
    Add-Case 'moved' $a $b 'elbow' 4 2 'move' @{ adj = $(if ($n -le 6) { 0.25 } else { $null }); mx = $to[0]; my = $to[1] }
}
# Random rectangles and sides.
foreach ($n in 1..350) {
    $s = New-Box 1 $rng.Next(300, 660) $rng.Next(180, 360) ($rng.Next(20, 90) * 2) ($rng.Next(20, 70) * 2)
    $e = New-Box 1 $rng.Next(120, 840) $rng.Next(80, 460) ($rng.Next(20, 90) * 2) ($rng.Next(20, 70) * 2)
    Add-Case 'rects' $s $e 'elbow' $rng.Next(1, 5) $rng.Next(1, 5) 'none'
}
# Both ends on the same side and in line, where the route goes around one of the shapes.
foreach ($n in 1..160) {
    $side = $n % 4 + 1
    $far = $rng.Next(110, 230) * $(if ($n % 8 -lt 4) { -1 } else { 1 })
    $off = $rng.Next(-60, 61)
    $s = New-Box 1 480 270 ($rng.Next(20, 60) * 2) ($rng.Next(20, 60) * 2)
    $e = $(if ($side % 2) { New-Box 1 (480 + $off) (270 + $far) ($rng.Next(20, 60) * 2) ($rng.Next(20, 50) * 2) } else { New-Box 1 (480 + $far) (270 + $off) ($rng.Next(20, 50) * 2) ($rng.Next(20, 60) * 2) })
    Add-Case 'inline' $s $e 'elbow' $side $side 'none'
}
# Other shapes, a part of them turned, at any of their first four sites.
foreach ($n in 1..240) {
    $s = New-Box $types[$rng.Next($types.Count)] $rng.Next(300, 660) $rng.Next(180, 360) ($rng.Next(20, 90) * 2) ($rng.Next(20, 70) * 2)
    $e = New-Box $types[$rng.Next($types.Count)] $rng.Next(120, 840) $rng.Next(80, 460) ($rng.Next(20, 90) * 2) ($rng.Next(20, 70) * 2)
    if ($n % 3 -eq 0) { $s.rot = $rng.Next(1, 360) }
    if ($n % 5 -eq 0) { $e.rot = $rng.Next(1, 360) }
    Add-Case 'shapes' $s $e 'elbow' $rng.Next(1, 5) $rng.Next(1, 5) 'none'
}
# One free end at random places, and a free start.
foreach ($n in 1..120) {
    $s = New-Box 1 $rng.Next(300, 660) $rng.Next(180, 360) ($rng.Next(20, 90) * 2) ($rng.Next(20, 70) * 2)
    Add-Case 'free' $s $null 'elbow' $rng.Next(1, 5) 0 $(if ($n % 3 -eq 0) { 'freestart' } else { 'none' }) @{ fx = $rng.Next(100, 860); fy = $rng.Next(60, 480) }
}
$cases | ConvertTo-Json -Depth 5 -Compress | Set-Content $Out
"$($cases.Count) cases"
