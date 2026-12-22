# Copyright (c) PowerSharp contributors. Licensed under the MIT license.
# Reads the connectors of connectors.pptx into measured.json, one case per line: the shapes as [msoAutoShapeType, x, y, width, height, rotation] in points and degrees,
# and in "m" what PowerPoint wrote: [preset, x, y, width, height, rotation, flipH, flipV, start site, end site, [adjust values]] in the units of the file, sites from 0 and -1 for a free end.
param([string] $CasesPath, [string] $Deck, [string] $Out)
Add-Type -AssemblyName System.IO.Compression.FileSystem
$byName = @{}
$zip = [IO.Compression.ZipFile]::OpenRead($Deck)
foreach ($e in $zip.Entries) {
    if ($e.FullName -notmatch '^ppt/slides/slide\d+\.xml$') { continue }
    $x = [xml]::new(); $r = $e.Open(); $x.Load($r); $r.Dispose()
    foreach ($c in $x.GetElementsByTagName('p:cxnSp')) {
        $cn = $c.nvCxnSpPr.cNvCxnSpPr
        $xf = $c.spPr.xfrm
        $byName[$c.nvCxnSpPr.cNvPr.name] = @(
            $c.spPr.prstGeom.prst, [long]$xf.off.x, [long]$xf.off.y, [long]$xf.ext.cx, [long]$xf.ext.cy, [int]$xf.rot, [int]($xf.flipH -eq '1'), [int]($xf.flipV -eq '1'),
            $(if ($cn.stCxn) { [int]$cn.stCxn.idx } else { -1 }), $(if ($cn.endCxn) { [int]$cn.endCxn.idx } else { -1 }),
            [long[]]@($c.spPr.prstGeom.avLst.gd | Where-Object { $_ } | ForEach-Object { [long]($_.fmla -replace 'val ', '') }))
    }
}
$zip.Dispose()
$lines = foreach ($c in (Get-Content $CasesPath -Raw | ConvertFrom-Json)) {
    $o = [ordered]@{ set = $c.set; kind = $c.kind; op = $c.op; i = $c.i - 1; j = $c.j - 1; a = @($c.a.type, $c.a.x, $c.a.y, $c.a.w, $c.a.h, $c.a.rot) }
    if ($c.b) { $o.b = @($c.b.type, $c.b.x, $c.b.y, $c.b.w, $c.b.h, $c.b.rot) }
    if ($null -ne $c.fx) { $o.free = @($c.fx, $c.fy) }
    if ($null -ne $c.mx) { $o.to = @($c.mx, $c.my) }
    if ($null -ne $c.adj) { $o.adj = $c.adj }
    $o.m = $byName["k$($c.id)"]
    $o | ConvertTo-Json -Depth 4 -Compress
}
[IO.File]::WriteAllText($Out, "[`n" + ($lines -join ",`n") + "`n]`n")
"$(@($lines).Count) cases"
