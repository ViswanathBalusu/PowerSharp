# Copyright (c) PowerSharp contributors. Licensed under the MIT license.
param([string] $Deck)
Add-Type -AssemblyName System.IO.Compression.FileSystem
$z=[IO.Compression.ZipFile]::OpenRead($Deck)
$n=1
while($e=$z.GetEntry("ppt/slides/slide$n.xml")){ $x=[xml]::new(); $r=$e.Open(); $x.Load($r); $r.Dispose(); $n++
 foreach($g in $x.GetElementsByTagName('p:grpSpPr')){ if($g.xfrm.ext.cx -and $g.xfrm.ext.cx -ne '0'){ $f=$g.xfrm; "   grp off $($f.off.x/12700),$($f.off.y/12700) ext $($f.ext.cx/12700),$($f.ext.cy/12700) ch $($f.chOff.x/12700),$($f.chOff.y/12700) $($f.chExt.cx/12700),$($f.chExt.cy/12700) r$($f.rot)" } }
 foreach($c in $x.GetElementsByTagName('p:cxnSp')){ $f=$c.spPr.xfrm; $q=$c.nvCxnSpPr.cNvCxnSpPr; "{0,-24} {1} off {2:n1},{3:n1} ext {4:n1},{5:n1} r{6} {7}{8} [{9}] {10}>{11}" -f $c.nvCxnSpPr.cNvPr.name,$c.spPr.prstGeom.prst,($f.off.x/12700),($f.off.y/12700),($f.ext.cx/12700),($f.ext.cy/12700),($f.rot/60000),$(if($f.flipH){'H'}),$(if($f.flipV){'V'}),(($c.spPr.prstGeom.avLst.gd | % fmla) -join ','),$q.stCxn.idx,$q.endCxn.idx } }
$z.Dispose()
