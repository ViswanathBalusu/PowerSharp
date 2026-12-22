# Copyright (c) PowerSharp contributors. Licensed under the MIT license.
# Makes connectors.pptx in PowerPoint: one connector per case of cases.json, glued, rerouted or followed as the case says.
# $app is a PowerPoint.Application; the deck is opened without a window. The account name is removed before the deck is saved.
param($app, $casesPath, $out)
$cases = Get-Content $casesPath -Raw | ConvertFrom-Json
$p = $app.Presentations.Add(0)
$p.PageSetup.SlideWidth = 960; $p.PageSetup.SlideHeight = 540
$kinds = @{ straight = 1; elbow = 2; curved = 3 }
$s = $null
$used = @()
function Add-Box($s, $box, $name) {
    $r = $s.Shapes.AddShape($box.type, $box.x, $box.y, $box.w, $box.h)
    if ($box.rot) { $r.Rotation = $box.rot }
    $r.Name = $name
    $r
}
foreach ($c in $cases) {
    if ($c.id % 60 -eq 0) { $s = $p.Slides.AddSlide($p.Slides.Count + 1, $p.SlideMaster.CustomLayouts.Item(7)) }
    try {
        $a = Add-Box $s $c.a "a$($c.id)"
        $x2 = 0; $y2 = 0
        if ($c.fx) { $x2 = $c.fx; $y2 = $c.fy }
        if ($c.op -eq 'freestart') { $k = $s.Shapes.AddConnector($kinds[$c.kind], $x2, $y2, 0, 0); $k.ConnectorFormat.EndConnect($a, $c.i) }
        else { $k = $s.Shapes.AddConnector($kinds[$c.kind], 0, 0, $x2, $y2); $k.ConnectorFormat.BeginConnect($a, $c.i) }
        $k.Name = "k$($c.id)"
        if ($c.b) { $b = Add-Box $s $c.b "b$($c.id)"; $k.ConnectorFormat.EndConnect($b, $c.j) }
        if ($c.op -eq 'reroute') { $k.RerouteConnections() }
        if ($c.op -eq 'move') {
            if ($null -ne $c.adj) { $k.Adjustments.Item(1) = $c.adj }
            $b.Left = $c.mx - $c.b.w / 2; $b.Top = $c.my - $c.b.h / 2
        }
    } catch { "case $($c.id): $($_.Exception.Message)" }
}
$p.RemovePersonalInformation = -1
$p.SaveAs("$out\connectors.pptx", 24)
$p.Close()
"done"
