# Makes the patched decks of the placeholder fixture set (T07.02.07, TR-DOM-002) from the decks that
# New-PlaceholderFixtures.ps1 saved with PowerPoint (the files with the prefix "base-").
#
#   New-PatchedFixtures.ps1 -BaseFolder <folder with the base-*.pptx> -OutFolder <folder that receives ph-patched-*.pptx>
#
# PowerPoint never writes these cases: it re-links or orphans a placeholder whose layout changes (index 4294967295), so a
# slide placeholder whose index is missing from its layout (type fallback, spec 07 section 6.1 step 3), a layout with two
# placeholders of one index or one class (first in z-order), a layout with a header or a slide image placeholder, and a
# placeholder with the type token "cameo" (a feature of newer builds than the one in use) do not occur in its files.
# Each file is a PowerPoint-saved deck with a minimal text patch of one or two parts; every other entry of the package is
# kept as PowerPoint wrote it. Each patch states how many times its text must occur, so that a changed base fails loudly.
# The script writes nothing but the four files.
param(
    [Parameter(Mandatory)] [string] $BaseFolder,
    [Parameter(Mandatory)] [string] $OutFolder
)

$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.IO.Compression
Add-Type -AssemblyName System.IO.Compression.FileSystem
$utf8 = [Text.UTF8Encoding]::new($false)

function Read-Entry($zip, [string]$name) {
    $e = $zip.GetEntry($name)
    if ($null -eq $e) { throw "No entry $name" }
    $r = [IO.StreamReader]::new($e.Open(), $utf8)
    try { return $r.ReadToEnd() } finally { $r.Close() }
}

function Write-Entry($zip, [string]$name, [string]$text) {
    $zip.GetEntry($name).Delete()
    $e = $zip.CreateEntry($name, [IO.Compression.CompressionLevel]::Optimal)
    $s = $e.Open()
    try { $b = $utf8.GetBytes($text); $s.Write($b, 0, $b.Length) } finally { $s.Close() }
}

# The part of a given kind whose c:Sld name (a layout) or file name pattern matches; slides are named by file.
function Find-LayoutEntry($zip, [string]$layoutName) {
    foreach ($e in $zip.Entries) {
        if ($e.FullName -match '^ppt/slideLayouts/slideLayout\d+\.xml$' -and (Read-Entry $zip $e.FullName).Contains('<p:cSld name="' + $layoutName + '">')) { return $e.FullName }
    }
    throw "No layout named $layoutName"
}

# Replaces text that must occur exactly $count times.
function Edit-Text([string]$text, [string]$old, [string]$new, [int]$count = 1) {
    $parts = $text.Split([string[]]@($old), [StringSplitOptions]::None)
    if ($parts.Length - 1 -ne $count) { throw "Expected $count occurrence(s) of [$old], found $($parts.Length - 1)" }
    return $text.Replace($old, $new)
}

# The p:sp element that holds a given p:ph element (which must occur once).
function Get-ShapeOf([string]$text, [string]$ph) {
    $at = $text.IndexOf($ph, [StringComparison]::Ordinal)
    if ($at -lt 0 -or $text.IndexOf($ph, $at + 1, [StringComparison]::Ordinal) -ge 0) { throw "Expected one [$ph]" }
    $start = $text.LastIndexOf('<p:sp>', $at, [StringComparison]::Ordinal)
    $end = $text.IndexOf('</p:sp>', $at, [StringComparison]::Ordinal) + '</p:sp>'.Length
    return @{ Start = $start; End = $end; Xml = $text.Substring($start, $end - $start) }
}

function Get-NextShapeId([string]$text) {
    $max = 0
    foreach ($m in [regex]::Matches($text, '<p:cNvPr id="(\d+)"')) { $max = [Math]::Max($max, [int]$m.Groups[1].Value) }
    return $max + 1
}

# A copy of a shape with a new id, name, placeholder element and creation id; it is inserted before or after the original.
function Copy-Shape([string]$text, [string]$ph, [string]$newName, [string]$newPh, [string]$creationId, [bool]$before) {
    $s = Get-ShapeOf $text $ph
    $id = Get-NextShapeId $text
    $copy = $s.Xml
    $copy = [regex]::Replace($copy, '<p:cNvPr id="\d+" name="[^"]*"', "<p:cNvPr id=`"$id`" name=`"$newName`"")
    $copy = [regex]::Replace($copy, '(<a16:creationId [^>]*id=")\{[0-9A-F-]+\}(")', "`${1}$creationId`${2}")
    $copy = Edit-Text $copy $ph $newPh
    if ($before) { return $text.Insert($s.Start, $copy) } else { return $text.Insert($s.End, $copy) }
}

function New-Patched([string]$base, [string]$target, [scriptblock]$patch) {
    Copy-Item (Join-Path $BaseFolder $base) (Join-Path $OutFolder $target) -Force
    $zip = [IO.Compression.ZipFile]::Open((Join-Path $OutFolder $target), [IO.Compression.ZipArchiveMode]::Update)
    try { & $patch $zip } finally { $zip.Dispose() }
}

# ---- type fallback and no parent --------------------------------------------------------------------------------
# Slide 1 (layout Title and Content): the title, the footer, the date and the slide number get an index that the layout
# does not have, so each binds by the type fallback; the content placeholder (body class) has no fallback and no parent.
# Slide 2 (layout Title Slide): the centered title falls back to the layout's centered title; the subtitle has no parent.
# Slide 3 (layout Blank): the title that PowerPoint orphaned (index 4294967295) is given the index 0 by leaving it out, so it
# has no parent on a layout without title (step 4 of section 6.1, not the declared orphan of step 1).
# Slide 4 (layout Title and Content): the title takes the type of the other member of the title class, ctrTitle, with an
# unknown index, and so falls back across the class to the layout's title.
New-Patched 'base-fallback.pptx' 'ph-patched-type-fallback.pptx' {
    param($zip)
    $s1 = Read-Entry $zip 'ppt/slides/slide1.xml'
    $s1 = Edit-Text $s1 '<p:ph type="title"/>' '<p:ph type="title" idx="7"/>'
    $s1 = Edit-Text $s1 '<p:ph idx="1"/>' '<p:ph idx="9"/>'
    $s1 = Edit-Text $s1 '<p:ph type="ftr" sz="quarter" idx="11"/>' '<p:ph type="ftr" sz="quarter" idx="21"/>'
    $s1 = Edit-Text $s1 '<p:ph type="dt" sz="half" idx="10"/>' '<p:ph type="dt" sz="half" idx="22"/>'
    $s1 = Edit-Text $s1 '<p:ph type="sldNum" sz="quarter" idx="12"/>' '<p:ph type="sldNum" sz="quarter" idx="23"/>'
    Write-Entry $zip 'ppt/slides/slide1.xml' $s1
    $s2 = Read-Entry $zip 'ppt/slides/slide2.xml'
    $s2 = Edit-Text $s2 '<p:ph type="ctrTitle"/>' '<p:ph type="ctrTitle" idx="5"/>'
    $s2 = Edit-Text $s2 '<p:ph type="subTitle" idx="1"/>' '<p:ph type="subTitle" idx="8"/>'
    Write-Entry $zip 'ppt/slides/slide2.xml' $s2
    $s3 = Read-Entry $zip 'ppt/slides/slide3.xml'
    $s3 = Edit-Text $s3 '<p:ph type="title" idx="4294967295"/>' '<p:ph type="title"/>'
    Write-Entry $zip 'ppt/slides/slide3.xml' $s3
    $s4 = Read-Entry $zip 'ppt/slides/slide4.xml'
    $s4 = Edit-Text $s4 '<p:ph type="title"/>' '<p:ph type="ctrTitle" idx="7"/>'
    Write-Entry $zip 'ppt/slides/slide4.xml' $s4
}

# ---- first in z-order ---------------------------------------------------------------------------------------------
# Layout Two Content: the second content placeholder gets the index of the first, so the layout has two placeholders with
# index 1 and the first in z-order is the parent of the slide placeholder with index 1; the slide placeholder with index 2
# finds none. Layout Title Only: a second title is put in front of the title, with index 6: slide 2's title (index 0) binds by
# index to the title behind it, slide 3's title (index 7, patched) falls back to the first title of the class in z-order, the
# one in front. The slide master gets a second title in front of its title, so the layout titles bind to the first in z-order.
New-Patched 'base-first-in-z-order.pptx' 'ph-patched-first-in-z-order.pptx' {
    param($zip)
    $two = Find-LayoutEntry $zip 'Two Content'
    $t = Read-Entry $zip $two
    $t = Edit-Text $t '<p:ph sz="half" idx="2"/>' '<p:ph sz="half" idx="1"/>'
    Write-Entry $zip $two $t
    $only = Find-LayoutEntry $zip 'Title Only'
    $t = Read-Entry $zip $only
    $t = Copy-Shape $t '<p:ph type="title"/>' 'Second Title 6' '<p:ph type="title" idx="6"/>' '{6B1E5F4A-2C3D-4E5F-8A9B-0C1D2E3F4A5B}' $true
    Write-Entry $zip $only $t
    $slide3 = Read-Entry $zip 'ppt/slides/slide3.xml'
    $slide3 = Edit-Text $slide3 '<p:ph type="title"/>' '<p:ph type="title" idx="7"/>'
    Write-Entry $zip 'ppt/slides/slide3.xml' $slide3
    $master = Read-Entry $zip 'ppt/slideMasters/slideMaster1.xml'
    $master = Copy-Shape $master '<p:ph type="title"/>' 'Second Title Placeholder' '<p:ph type="title"/>' '{7C2F6A5B-3D4E-4F60-9BAC-1D2E3F4A5B6C}' $true
    Write-Entry $zip 'ppt/slideMasters/slideMaster1.xml' $master
}

# ---- header and slide image on a layout -----------------------------------------------------------------------------
# Layout Title Only gets a header placeholder (index 13) and a slide image placeholder (index 14), behind its footer. The
# slide master has neither, so both have no parent.
New-Patched 'base-header-slide-image.pptx' 'ph-patched-layout-header-slide-image.pptx' {
    param($zip)
    $only = Find-LayoutEntry $zip 'Title Only'
    $t = Read-Entry $zip $only
    $t = Copy-Shape $t '<p:ph type="ftr" sz="quarter" idx="11"/>' 'Header Placeholder 5' '<p:ph type="hdr" sz="quarter" idx="13"/>' '{8D3A7B6C-4E5F-4A71-8CBD-2E3F4A5B6C7D}' $false
    $t = Copy-Shape $t '<p:ph type="ftr" sz="quarter" idx="11"/>' 'Slide Image Placeholder 6' '<p:ph type="sldImg" idx="14"/>' '{9E4B8C7D-5F60-4B82-9DCE-3F4A5B6C7D8E}' $false
    Write-Entry $zip $only $t
}

# ---- cameo ----------------------------------------------------------------------------------------------------------
# The content placeholder of the layout and of both slides gets the type token "cameo"; the placeholder of slide 2 also gets an
# index that the layout does not have, so that it binds to nothing (a type outside the schema binds by index only).
New-Patched 'base-cameo.pptx' 'ph-patched-cameo.pptx' {
    param($zip)
    $lay = Find-LayoutEntry $zip 'Cameo Layout'
    $t = Read-Entry $zip $lay
    $t = Edit-Text $t '<p:ph idx="13"/>' '<p:ph type="cameo" idx="13"/>'
    Write-Entry $zip $lay $t
    $s1 = Read-Entry $zip 'ppt/slides/slide1.xml'
    $s1 = Edit-Text $s1 '<p:ph idx="13"/>' '<p:ph type="cameo" idx="13"/>'
    Write-Entry $zip 'ppt/slides/slide1.xml' $s1
    $s2 = Read-Entry $zip 'ppt/slides/slide2.xml'
    $s2 = Edit-Text $s2 '<p:ph idx="13"/>' '<p:ph type="cameo" idx="40"/>'
    Write-Entry $zip 'ppt/slides/slide2.xml' $s2
}
'done'
