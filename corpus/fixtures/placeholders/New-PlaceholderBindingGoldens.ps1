# Derives the golden bindings of the placeholder fixture set (T07.02.07, TR-DOM-002) from the rules of spec 07 section 6.1.
#
#   New-PlaceholderBindingGoldens.ps1 -Folder <folder with ph-*.pptx> -AddFile <add.txt of the decks> -Output <placeholder-bindings.json>
#       [-PowerPointResults <folder with the *.powerpoint.json of Test-FixturesInPowerPoint.ps1>]
#
# This is an independent statement of the rules, written against the text of the chapter and the XML of the files; it does not
# use PowerSharp. It reads each package (presentation part, relationships, slide, layout, master, notes slide and notes master
# parts), finds every placeholder (every p:nvPr/p:ph, at any depth, in document order, which is z-order) and applies:
#   slide placeholder on its layout:  4294967295 -> None; same effective index (absent idx = 0) -> Index (first in z-order is the
#     parent); title class or singleton class (dt, ftr, sldNum, hdr, sldImg) -> TypeFallback (first of the class); else None.
#   layout placeholder on its master: title class -> first master placeholder of type title, body class -> first of type body,
#     dt, ftr and sldNum -> first of the same type, hdr and sldImg -> none (rule TypeClass, else None).
#   notes slide placeholder on the notes master: first notes master placeholder of the same type (rule Type, else None).
#   master and notes master placeholders: no parent (rule None, no counterpart).
# The decks are named in the golden file by their corpus id (the group and the --name of their line in <add.txt>, the options of corpus add) and their SHA-256;
# the files themselves are in the corpus store, not in git.
# The candidates of a binding are the placeholders that satisfied the criterion of the rule that was applied last, in z-order.
# With -PowerPointResults it also prints, for every binding, whether PowerPoint's own geometry inheritance agrees.
param(
    [Parameter(Mandatory)] [string] $Folder,
    [Parameter(Mandatory)] [string] $AddFile,
    [Parameter(Mandatory)] [string] $Output,
    [string] $PowerPointResults
)

$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.IO.Compression.FileSystem
$ns = [Xml.XmlNamespaceManager]::new([Xml.NameTable]::new())
$ns.AddNamespace('p', 'http://schemas.openxmlformats.org/presentationml/2006/main')
$ns.AddNamespace('r', 'http://schemas.openxmlformats.org/officeDocument/2006/relationships')
$NoLayoutCounterpart = [uint32]4294967295

$titleClass = 'title', 'ctrTitle'
$singletons = 'dt', 'ftr', 'sldNum', 'hdr', 'sldImg'
function Get-Class([string]$type) {
    if ($titleClass -contains $type) { return 'title' }
    if ($singletons -contains $type) { return $type }
    return 'body'
}

function Resolve-Target([string]$from, [string]$target) {
    if ($target.StartsWith('/')) { return $target }
    $parts = [Collections.Generic.List[string]]::new()
    $dir = $from.Substring(0, $from.LastIndexOf('/'))
    foreach ($s in ($dir + '/' + $target).Split('/')) {
        if ($s -eq '..') { $parts.RemoveAt($parts.Count - 1) } elseif ($s -ne '.' -and $s -ne '') { $parts.Add($s) }
    }
    return '/' + ($parts -join '/')
}

$files = [Collections.Generic.List[object]]::new()
foreach ($file in (Get-ChildItem $Folder -Filter 'ph-*.pptx' | Sort-Object { $_.Name } -Culture 'en-US' | Sort-Object Name)) {
    $zip = [IO.Compression.ZipFile]::OpenRead($file.FullName)
    try {
        function Read-Part([string]$name) {
            $e = $zip.GetEntry($name.TrimStart('/'))
            if ($null -eq $e) { throw "$($file.Name): no part $name" }
            $r = [IO.StreamReader]::new($e.Open(), [Text.Encoding]::UTF8)
            try { $x = [xml]::new(); $x.LoadXml($r.ReadToEnd()); return $x } finally { $r.Close() }
        }
        function Read-Rels([string]$part) {
            $dir = $part.Substring(0, $part.LastIndexOf('/')); $leaf = $part.Substring($part.LastIndexOf('/') + 1)
            $rels = @{}
            $x = Read-Part "$dir/_rels/$leaf.rels"
            foreach ($rel in $x.Relationships.Relationship) {
                $rels[$rel.Id] = [pscustomobject]@{ Type = ($rel.Type -replace '^.*/', ''); Target = (Resolve-Target $part $rel.Target) }
            }
            return $rels
        }
        function Get-Placeholders([string]$part) {
            $x = Read-Part $part
            $list = [Collections.Generic.List[object]]::new()
            foreach ($ph in $x.SelectNodes('//p:nvPr/p:ph', $ns)) {
                $cnv = $ph.ParentNode.ParentNode.SelectSingleNode('p:cNvPr', $ns)
                $type = if ($ph.HasAttribute('type')) { $ph.GetAttribute('type') } else { 'obj' }
                $idx = if ($ph.HasAttribute('idx')) { [uint32]$ph.GetAttribute('idx') } else { $null }
                $list.Add([pscustomobject]@{ Id = [int]$cnv.GetAttribute('id'); Name = $cnv.GetAttribute('name'); Type = $type; Idx = $idx; Eff = $(if ($null -eq $idx) { [uint32]0 } else { $idx }) })
            }
            return , $list
        }
        function New-Placeholder($ph, [string]$rule, $candidates) {
            $ids = @($candidates | ForEach-Object { $_.Id })
            $parent = $null
            if ($rule -ne 'None') { $parent = $ids[0] }
            return [pscustomobject]@{ shapeId = $ph.Id; name = $ph.Name; type = $ph.Type; idx = $ph.Idx; rule = $rule; parent = $parent; candidates = $ids }
        }

        $main = '/ppt/presentation.xml'
        $prels = Read-Rels $main
        $pres = Read-Part $main
        $pages = [Collections.Generic.List[object]]::new()

        # masters and their layouts, in the order the presentation lists them
        $masters = @($pres.SelectNodes('//p:sldMasterIdLst/p:sldMasterId', $ns) | ForEach-Object { $prels[$_.GetAttribute('id', $ns.LookupNamespace('r'))].Target })
        $notesMasters = @($pres.SelectNodes('//p:notesMasterIdLst/p:notesMasterId', $ns) | ForEach-Object { $prels[$_.GetAttribute('id', $ns.LookupNamespace('r'))].Target })
        $masterPh = @{}; $layoutPh = @{}; $layoutName = @{}
        foreach ($m in $masters) {
            $masterPh[$m] = Get-Placeholders $m
            $pages.Add([pscustomobject]@{ part = $m; kind = 'master'; name = $null; counterpart = $null; placeholders = @($masterPh[$m] | ForEach-Object { New-Placeholder $_ 'None' @() }) })
        }
        foreach ($nm in $notesMasters) {
            $masterPh[$nm] = Get-Placeholders $nm
            $pages.Add([pscustomobject]@{ part = $nm; kind = 'notesMaster'; name = $null; counterpart = $null; placeholders = @($masterPh[$nm] | ForEach-Object { New-Placeholder $_ 'None' @() }) })
        }
        foreach ($m in $masters) {
            $mx = Read-Part $m; $mrels = Read-Rels $m
            foreach ($l in $mx.SelectNodes('//p:sldLayoutIdLst/p:sldLayoutId', $ns)) {
                $lp = $mrels[$l.GetAttribute('id', $ns.LookupNamespace('r'))].Target
                $lx = Read-Part $lp
                $layoutName[$lp] = $lx.SelectSingleNode('//p:cSld', $ns).GetAttribute('name')
                $layoutPh[$lp] = Get-Placeholders $lp
                $rows = foreach ($ph in $layoutPh[$lp]) {
                    $class = Get-Class $ph.Type
                    $wanted = switch ($class) { 'title' { 'title' } 'body' { 'body' } 'dt' { 'dt' } 'ftr' { 'ftr' } 'sldNum' { 'sldNum' } default { $null } }
                    $cand = @(); if ($wanted) { $cand = @($masterPh[$m] | Where-Object { $_.Type -eq $wanted }) }
                    New-Placeholder $ph $(if ($cand.Count -gt 0) { 'TypeClass' } else { 'None' }) $cand
                }
                $pages.Add([pscustomobject]@{ part = $lp; kind = 'layout'; name = $layoutName[$lp]; counterpart = $m; placeholders = @($rows) })
            }
        }

        # slides and their notes slides, in presentation order
        $notesPages = [Collections.Generic.List[object]]::new()
        foreach ($s in $pres.SelectNodes('//p:sldIdLst/p:sldId', $ns)) {
            $sp = $prels[$s.GetAttribute('id', $ns.LookupNamespace('r'))].Target
            $srels = Read-Rels $sp
            $lp = @($srels.Values | Where-Object Type -eq 'slideLayout')[0].Target
            $rows = foreach ($ph in (Get-Placeholders $sp)) {
                if ($ph.Eff -eq $NoLayoutCounterpart) { New-Placeholder $ph 'None' @(); continue }
                $cand = @($layoutPh[$lp] | Where-Object { $_.Eff -eq $ph.Eff })
                if ($cand.Count -gt 0) { New-Placeholder $ph 'Index' $cand; continue }
                $class = Get-Class $ph.Type
                if ($class -ne 'body') {
                    $cand = @($layoutPh[$lp] | Where-Object { (Get-Class $_.Type) -eq $class })
                    if ($cand.Count -gt 0) { New-Placeholder $ph 'TypeFallback' $cand; continue }
                }
                New-Placeholder $ph 'None' @()
            }
            $pages.Add([pscustomobject]@{ part = $sp; kind = 'slide'; name = $null; counterpart = $lp; placeholders = @($rows) })
            $nrel = @($srels.Values | Where-Object Type -eq 'notesSlide')
            if ($nrel.Count -gt 0) {
                $np = $nrel[0].Target
                $nm = @((Read-Rels $np).Values | Where-Object Type -eq 'notesMaster')[0].Target
                $rows = foreach ($ph in (Get-Placeholders $np)) {
                    $cand = @($masterPh[$nm] | Where-Object { $_.Type -eq $ph.Type })
                    New-Placeholder $ph $(if ($cand.Count -gt 0) { 'Type' } else { 'None' }) $cand
                }
                $notesPages.Add([pscustomobject]@{ part = $np; kind = 'notesSlide'; name = $null; counterpart = $nm; placeholders = @($rows) })
            }
        }
        foreach ($n in $notesPages) { $pages.Add($n) }
        $line = Get-Content $AddFile | Where-Object { $_.StartsWith($file.Name + ' ') }
if (@($line).Count -ne 1) { throw "add.txt has no single line for $($file.Name)" }
$name = [regex]::Match($line, '--name (\S+)').Groups[1].Value
$group = [regex]::Match($line, '--group (\S+)').Groups[1].Value
$sha = (Get-FileHash $file.FullName -Algorithm SHA256).Hash.ToLowerInvariant()
$files.Add([pscustomobject]@{ id = "$group/$name"; sha256 = $sha; file = $file.Name; pages = $pages })
    }
    finally { $zip.Dispose() }
}

# One placeholder per line keeps the file reviewable.
function ConvertTo-JsonText($v) { return ($v | ConvertTo-Json -Compress -Depth 5) }
$sb = [Text.StringBuilder]::new()
[void]$sb.Append("{`n  `"schema`": 1,`n  `"requirement`": `"TR-DOM-002`",`n")
[void]$sb.Append("  `"description`": `"Golden placeholder bindings of the PowerPoint-authored fixture set (T07.02.07; the decks are corpus files team-authored/placeholder-*, named here by id and SHA-256, file is their original name). For every placeholder: its shape id and name, its type token as written (obj when absent), its idx as written (null when absent), the rule of spec 07 section 6.1 that binds it to its parent (None, Index, TypeFallback, TypeClass or Type), the shape id of the parent on the counterpart page (null for None), and the shape ids of the candidates the rule considered, in z-order. Derived from the rules of the chapter by New-PlaceholderBindingGoldens.ps1, not from PowerSharp, and checked against the geometry inheritance of PowerPoint (Test-FixturesInPowerPoint.ps1).`",`n")
[void]$sb.Append("  `"generator`": `"corpus/fixtures/placeholders/New-PlaceholderBindingGoldens.ps1`",`n  `"files`": [`n")
for ($f = 0; $f -lt $files.Count; $f++) {
    $file = $files[$f]
    [void]$sb.Append("    {`n      `"id`": $(ConvertTo-JsonText $file.id), `"sha256`": $(ConvertTo-JsonText $file.sha256), `"file`": $(ConvertTo-JsonText $file.file),`n      `"pages`": [`n")
    for ($pg = 0; $pg -lt $file.pages.Count; $pg++) {
        $page = $file.pages[$pg]
        [void]$sb.Append("        {`n          `"part`": $(ConvertTo-JsonText $page.part), `"kind`": $(ConvertTo-JsonText $page.kind), `"name`": $(ConvertTo-JsonText $page.name), `"counterpart`": $(ConvertTo-JsonText $page.counterpart),`n          `"placeholders`": [`n")
        for ($i = 0; $i -lt $page.placeholders.Count; $i++) {
            $ph = $page.placeholders[$i]
            $line = '{"shapeId":' + $ph.shapeId + ',"name":' + (ConvertTo-JsonText $ph.name) + ',"type":' + (ConvertTo-JsonText $ph.type) + ',"idx":' + $(if ($null -eq $ph.idx) { 'null' } else { $ph.idx }) + ',"rule":"' + $ph.rule + '","parent":' + $(if ($null -eq $ph.parent) { 'null' } else { $ph.parent }) + ',"candidates":[' + ($ph.candidates -join ',') + ']}'
            [void]$sb.Append("            $line" + $(if ($i -lt $page.placeholders.Count - 1) { ",`n" } else { "`n" }))
        }
        [void]$sb.Append("          ]`n        }" + $(if ($pg -lt $file.pages.Count - 1) { ",`n" } else { "`n" }))
    }
    [void]$sb.Append("      ]`n    }" + $(if ($f -lt $files.Count - 1) { ",`n" } else { "`n" }))
}
[void]$sb.Append("  ]`n}`n")
[IO.File]::WriteAllText($Output, $sb.ToString(), [Text.UTF8Encoding]::new($false))

if ($PowerPointResults) {
    # Compare with what PowerPoint does with the geometry of the placeholders.
    $total = 0; $agree = 0
    foreach ($file in $files) {
        $pp = Join-Path $PowerPointResults ($file.file -replace '\.pptx$', '.powerpoint.json')
        if (-not (Test-Path $pp)) { continue }
        $j = Get-Content $pp -Raw | ConvertFrom-Json
        if (-not $j.opened) { "$($file.file): PowerPoint did not open it: $($j.error)"; continue }
        $before = $total; $beforeAgree = $agree
        $slides = @($file.pages | Where-Object kind -eq 'slide')
        foreach ($r in $j.slideToLayout) {
            $page = $slides[$r.slide - 1]
            $ph = $page.placeholders | Where-Object shapeId -eq $r.shapeId
            $observed = if ($r.follows) { [int]$r.follows.shapeId } else { $null }
            $total++
            if ($observed -eq $ph.parent) { $agree++ } else { "$($file.file) slide $($r.slide) shape $($r.shapeId) '$($r.shape)': rule $($ph.rule) parent=$($ph.parent), PowerPoint follows=$observed" }
        }
        foreach ($r in $j.layoutToMaster) {
            $page = @($file.pages | Where-Object { $_.kind -eq 'layout' -and $_.name -eq $r.name })[0]
            $ph = $page.placeholders | Where-Object shapeId -eq $r.shapeId
            $observed = if ($r.follows) { [int]$r.follows.shapeId } else { $null }
            $total++
            if ($observed -eq $ph.parent) { $agree++ } else { "$($file.file) layout '$($r.name)' shape $($r.shapeId) '$($r.shape)' type $($ph.type): rule $($ph.rule) parent=$($ph.parent), PowerPoint follows=$observed" }
        }
        $notes = @($file.pages | Where-Object kind -eq 'notesSlide')
        foreach ($r in $j.notesToNotesMaster) {
            $page = @($notes | Where-Object { $_.part -eq ('/ppt/notesSlides/notesSlide' + $r.slide + '.xml') })
            if ($page.Count -eq 0) { $page = @($notes)[0] }
            $ph = $page[0].placeholders | Where-Object shapeId -eq $r.shapeId
            $observed = if ($r.follows) { [int]$r.follows.shapeId } else { $null }
            $total++
            if ($observed -eq $ph.parent) { $agree++ } else { "$($file.file) notes of slide $($r.slide) shape $($r.shapeId) '$($r.shape)' type $($ph.type): rule $($ph.rule) parent=$($ph.parent), PowerPoint follows=$observed" }
        }
        "$($file.file): PowerPoint agrees for $($agree - $beforeAgree) of $($total - $before) observed placeholders."
    }
    "PowerPoint agrees with the golden parent for $agree of $total observed placeholders."
}

