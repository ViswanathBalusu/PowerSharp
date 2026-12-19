# Asks PowerPoint where each placeholder of the fixture decks gets its geometry from (T07.02.07, TR-DOM-002).
#
# It is written for the wrapper that runs one script against a hidden PowerPoint of its own:
#   & Invoke-PowerPoint.ps1 -ScriptPath Test-FixturesInPowerPoint.ps1 -ArgumentList <folder with the decks>, <folder for the results>
# It writes <results>\<deck>.powerpoint.json for each deck (read by New-PlaceholderBindingGoldens.ps1 -PowerPointResults).
# The decks are opened read only and are never saved; changes made in memory are discarded. For each deck the script
#   1. opens it (a deck that PowerPoint cannot open without repair makes Open throw), and saves a copy to <results>\resaved\
#      so that the placeholder markup that PowerPoint writes back can be compared with the one it read;
#   2. gives every master placeholder a position of its own (all different), reads the position of every placeholder of every
#      layout, and reports which master placeholder the layout placeholder follows. This reads only layout placeholders that
#      have no transform of their own, so this step runs on a copy of the deck in <results>\stripped\ from which the transforms
#      of the layout placeholders were removed (New-StrippedCopy below; the deck itself is not changed);
#   3. gives every layout placeholder a position of its own and reports which layout placeholder each slide placeholder follows;
#   4. gives every notes master placeholder a position of its own and reports which one each notes slide placeholder follows.
# A placeholder that has a transform of its own (an orphan that PowerPoint gave one) follows nobody, and the script reports
# the parent "none" when the position it reads is not one of the positions that were handed out.
param($app, $decks, $results)

$ErrorActionPreference = 'Stop'
New-Item -ItemType Directory -Force (Join-Path $results 'resaved') | Out-Null
New-Item -ItemType Directory -Force (Join-Path $results 'stripped') | Out-Null

Add-Type -AssemblyName System.IO.Compression
Add-Type -AssemblyName System.IO.Compression.FileSystem

# A copy of a deck whose layout placeholders have no transform of their own, so that they inherit their geometry from the master.
function New-StrippedCopy([string]$source, [string]$target) {
    $utf8 = [Text.UTF8Encoding]::new($false)
    Copy-Item $source $target -Force
    $zip = [IO.Compression.ZipFile]::Open($target, [IO.Compression.ZipArchiveMode]::Update)
    try {
        foreach ($e in @($zip.Entries | Where-Object { $_.FullName -match '^ppt/slideLayouts/slideLayout\d+\.xml$' })) {
            $r = [IO.StreamReader]::new($e.Open(), $utf8); $text = $r.ReadToEnd(); $r.Close()
            $stripped = [regex]::Replace($text, '(<p:nvPr><p:ph[^>]*/></p:nvPr></p:nvSpPr><p:spPr>)<a:xfrm>.*?</a:xfrm>', '$1')
            if ($stripped -ne $text) {
                $name = $e.FullName; $e.Delete()
                $s = $zip.CreateEntry($name).Open(); $b = $utf8.GetBytes($stripped); $s.Write($b, 0, $b.Length); $s.Close()
            }
        }
    }
    finally { $zip.Dispose() }
}

function Get-Position([double]$n) { return @{ Left = [Math]::Round(20 + 3.5 * $n, 2); Top = [Math]::Round(30 + 2.25 * $n, 2) } }
function Find-N($map, [double]$left, [double]$top) {
    foreach ($k in $map.Keys) {
        $p = Get-Position $k
        if ([Math]::Abs($p.Left - $left) -lt 0.06 -and [Math]::Abs($p.Top - $top) -lt 0.06) { return $k }
    }
    return $null
}
function Is-Placeholder($shape) { return $shape.Type -eq 14 }

function Observe-Layouts($pres, $map) {
    # $map: n -> master placeholder (name, id); the layout placeholders are read
    $rows = @()
    foreach ($lay in $pres.SlideMaster.CustomLayouts) {
        foreach ($sh in $lay.Shapes) {
            if (-not (Is-Placeholder $sh)) { continue }
            $n = Find-N $map $sh.Left $sh.Top
            $rows += [ordered]@{ page = 'layout'; name = $lay.Name; shapeId = $sh.Id; shape = $sh.Name; phType = $sh.PlaceholderFormat.Type; left = $sh.Left; top = $sh.Top; follows = $(if ($null -ne $n) { $map[$n] } else { $null }) }
        }
    }
    return $rows
}

foreach ($file in (Get-ChildItem $decks -Filter 'ph-*.pptx' | Sort-Object Name)) {
    $result = [ordered]@{ file = $file.Name; opened = $false; error = $null; layoutToMaster = @(); slideToLayout = @(); notesToNotesMaster = @() }
    try {
        $pres = $app.Presentations.Open($file.FullName, -1, 0, 0)    # read only, untitled, no window
        $result.opened = $true
        $pres.SaveCopyAs((Join-Path (Join-Path $results 'resaved') $file.Name))

        # slides to layouts
        $map = @{}; $n = 0
        foreach ($lay in $pres.SlideMaster.CustomLayouts) {
            foreach ($sh in $lay.Shapes) {
                if (-not (Is-Placeholder $sh)) { continue }
                $n++; $pos = Get-Position $n
                $sh.Left = $pos.Left; $sh.Top = $pos.Top
                $map[$n] = [ordered]@{ layout = $lay.Name; shapeId = $sh.Id; shape = $sh.Name }
            }
        }
        foreach ($sl in $pres.Slides) {
            foreach ($sh in $sl.Shapes) {
                if (-not (Is-Placeholder $sh)) { continue }
                $k = Find-N $map $sh.Left $sh.Top
                $result.slideToLayout += [ordered]@{ slide = $sl.SlideIndex; layout = $sl.CustomLayout.Name; shapeId = $sh.Id; shape = $sh.Name; phType = $sh.PlaceholderFormat.Type; left = $sh.Left; top = $sh.Top; follows = $(if ($null -ne $k) { $map[$k] } else { $null }) }
            }
        }

        # notes slides to the notes master
        $nmap = @{}; $n = 0
        foreach ($sh in $pres.NotesMaster.Shapes) {
            if (-not (Is-Placeholder $sh)) { continue }
            $n++; $pos = Get-Position $n
            $sh.Left = $pos.Left; $sh.Top = $pos.Top
            $nmap[$n] = [ordered]@{ shapeId = $sh.Id; shape = $sh.Name; phType = $sh.PlaceholderFormat.Type }
        }
        foreach ($sl in $pres.Slides) {
            if (-not $sl.HasNotesPage) { continue }
            foreach ($sh in $sl.NotesPage.Shapes) {
                if (-not (Is-Placeholder $sh)) { continue }
                $k = Find-N $nmap $sh.Left $sh.Top
                $result.notesToNotesMaster += [ordered]@{ slide = $sl.SlideIndex; shapeId = $sh.Id; shape = $sh.Name; phType = $sh.PlaceholderFormat.Type; left = $sh.Left; top = $sh.Top; follows = $(if ($null -ne $k) { $nmap[$k] } else { $null }) }
            }
        }
        $pres.Close()

        # layouts to the master, on the copy without the transforms of the layout placeholders
        $stripped = Join-Path (Join-Path $results 'stripped') $file.Name
        New-StrippedCopy $file.FullName $stripped
        $pres = $app.Presentations.Open($stripped, -1, 0, 0)
        $mmap = @{}; $n = 0
        foreach ($sh in $pres.SlideMaster.Shapes) {
            if (-not (Is-Placeholder $sh)) { continue }
            $n++; $pos = Get-Position $n
            $sh.Left = $pos.Left; $sh.Top = $pos.Top
            $mmap[$n] = [ordered]@{ shapeId = $sh.Id; shape = $sh.Name; phType = $sh.PlaceholderFormat.Type }
        }
        $result.layoutToMaster = Observe-Layouts $pres $mmap
        $pres.Close()
    }
    catch {
        $result.error = $_.Exception.Message.Trim()
        try { foreach ($pr in @($app.Presentations)) { $pr.Close() } } catch { }
    }
    $result | ConvertTo-Json -Depth 8 | Set-Content (Join-Path $results ($file.BaseName + '.powerpoint.json')) -Encoding UTF8
    "$($file.Name): opened=$($result.opened) error=$($result.error)"
}

