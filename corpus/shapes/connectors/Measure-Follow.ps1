# Copyright (c) PowerSharp contributors. Licensed under the MIT license.
# Makes follow.pptx in PowerPoint: a glued connector whose bend was moved to 25 %, and one change per slide. Read-Follow.ps1 prints what became of the connectors.
param($app, $out)
$p = $app.Presentations.Add(0)
$p.PageSetup.SlideWidth = 960; $p.PageSetup.SlideHeight = 540
$lay = $p.SlideMaster.CustomLayouts.Item(7)
function New-Pair($name, $kind = 2, $ta = 1, $tb = 1, $i = 4, $j = 2, $adj = 0.25) {
    $script:s = $p.Slides.AddSlide($p.Slides.Count + 1, $lay)
    $script:a = $s.Shapes.AddShape($ta, 200, 200, 140, 70); $a.Name = 'a'
    $script:b = $s.Shapes.AddShape($tb, 500, 320, 100, 90); $b.Name = 'b'
    $script:c = $s.Shapes.AddShape(1, 60, 60, 50, 50); $c.Name = 'c'
    $script:k = $s.Shapes.AddConnector($kind, 0, 0, 10, 10); $k.Name = $name
    $k.ConnectorFormat.BeginConnect($a, $i); $k.ConnectorFormat.EndConnect($b, $j)
    if ($k.Adjustments.Count -gt 0) { $k.Adjustments.Item(1) = $adj }
}
try {
New-Pair 'as made'
New-Pair 'type to oval' ; $b.AutoShapeType = 9
New-Pair 'type to round' ; $b.AutoShapeType = 5
New-Pair 'adjust site' 2 1 7 4 2; $b.Adjustments.Item(1) = 0.1
New-Pair 'adjust triangle' 2 1 7 3 1 ; $b.Adjustments.Item(1) = 0.1
New-Pair 'group all, move' ; $g = $s.Shapes.Range(@('a', 'b', $k.Name)).Group(); $g.Left = $g.Left + 50
New-Pair 'group all, widen' ; $g = $s.Shapes.Range(@('a', 'b', $k.Name)).Group(); $g.LockAspectRatio = 0; $g.Width = $g.Width * 1.5
New-Pair 'group all, rotate' ; $g = $s.Shapes.Range(@('a', 'b', $k.Name)).Group(); $g.Rotation = 90
New-Pair 'group a c' ; $g = $s.Shapes.Range(@('a', 'c')).Group()
New-Pair 'group a c, move' ; $g = $s.Shapes.Range(@('a', 'c')).Group(); $g.Left = $g.Left + 40
New-Pair 'group a c, widen' ; $g = $s.Shapes.Range(@('a', 'c')).Group(); $g.LockAspectRatio = 0; $g.Width = $g.Width * 1.2
New-Pair 'group a c, rotate 90' ; $g = $s.Shapes.Range(@('a', 'c')).Group(); $g.Rotation = 90
New-Pair 'group a k, move b' ; $n = $k.Name; $g = $s.Shapes.Range(@('a', $n)).Group(); $b.Top = 100
New-Pair 'ungroup all' ; $g = $s.Shapes.Range(@('a', 'b', $k.Name)).Group(); $null = $g.Ungroup()
New-Pair 'ungroup a c' ; $g = $s.Shapes.Range(@('a', 'c')).Group(); $null = $g.Ungroup()
New-Pair 'delete b' ; $b.Delete()
New-Pair 'flip b' 2 1 8 4 2 ; $b.Flip(0)
New-Pair 'rotate b 90' ; $b.Rotation = 90
New-Pair 'rotate b 30' ; $b.Rotation = 30
New-Pair 'resize b' ; $b.Width = 200
New-Pair 'move a and b' ; $r = $s.Shapes.Range(@('a', 'b')); $r.IncrementLeft(30)
New-Pair 'straight, move b' 1 ; $b.Top = 100
New-Pair 'straight, reroute' 1 ; $k.RerouteConnections()
New-Pair 'straight, move b left' 1 ; $b.Left = 20
New-Pair 'move b in place of site' 2 1 1 3 1 ; $b.Height = 200
} catch { "$($_.InvocationInfo.Line) $($_.Exception.Message)" }
$p.RemovePersonalInformation = -1
$p.SaveAs("$out\follow.pptx", 24)
$p.Close()
