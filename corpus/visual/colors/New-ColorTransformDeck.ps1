# Copyright (c) PowerSharp contributors. Licensed under the MIT license.
# Makes the deck of the color calibration (spec 04 section 6.10) and PowerPoint's pictures of it. Every shape is a swatch of 12 points with a solid fill: slide 1 has one
# transform per swatch, slide 2 lists of two to five transforms. PowerPoint has no command for most transforms, so the script writes them into a deck that PowerPoint made, and
# PowerPoint opens and saves the result. Run through Invoke-PowerPoint.ps1:
#   & Invoke-PowerPoint.ps1 -ScriptPath New-ColorTransformDeck.ps1 -ArgumentList <empty output folder>
param($app, $out)
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.IO.Compression, System.IO.Compression.FileSystem
$name = 'color-transforms'
$columns = 80
$perSlide = 80 * 45
$cell = 152400

function Format-Transform($kind, $value) {
    if ($null -eq $value) { return "<a:$kind/>" }
    $factor = $kind -in 'hue', 'hueOff' ? 60000 : 1000
    "<a:$kind val=`"$($value * $factor)`"/>"
}

$bases = 'FF0000 00FF00 0000FF FFFF00 00FFFF FF00FF 808080 404040 C0C0C0 000000 FFFFFF 4472C4 ED7D31 FFC000 70AD47 5B9BD5 A5A5A5 C04040' -split ' '
$single = [Collections.Generic.List[string]]::new()
$kinds = [ordered]@{
    tint = 0, 25, 50, 75, 100; shade = 0, 25, 50, 75, 100
    comp = @($null); inv = @($null); gray = @($null); gamma = @($null); invGamma = @($null)
    hue = 0, 90, 180, 270; hueOff = 0, 90, 180, 270; hueMod = 0, 50, 75, 100, 150
    sat = -50, 0, 25, 50, 75, 100, 150; satOff = -50, -20, 10, 20, 50; satMod = 0, 25, 50, 75, 100, 103, 110, 120, 150, 200, 300
    lum = -20, 0, 25, 50, 75, 100, 150; lumOff = -50, -20, 10, 20, 50; lumMod = 0, 25, 50, 75, 100, 103, 110, 120, 150, 200, 300
}
foreach ($part in 'red', 'green', 'blue') {
    $kinds[$part] = 0, 25, 50, 75, 100
    $kinds["${part}Off"] = -50, -20, 20, 50
    $kinds["${part}Mod"] = 0, 25, 50, 75, 100, 150, 200
}
foreach ($kind in $kinds.Keys) {
    foreach ($base in $bases) {
        foreach ($value in $kinds[$kind]) { $single.Add("<a:srgbClr val=`"$base`">$(Format-Transform $kind $value)</a:srgbClr>") }
    }
}

# A generator of its own, so that every version of PowerShell makes the same deck. hueMod is left to slide 1: after another step the hue of a red is 0 or 359.999 degrees
# by the rounding alone, and hueMod makes different colors of the two.
$script:seed = 20625L
function Get-Next($count) {
    $script:seed = ($script:seed * 48271L) % 2147483647L
    [int]($script:seed % $count)
}
$names = @($kinds.Keys | Where-Object { $_ -ne 'hueMod' })
$lists = [Collections.Generic.List[string]]::new()
# The fills of the Office theme that led here, on its accent colors.
foreach ($base in '4472C4', 'ED7D31', 'A5A5A5', 'FFC000', '5B9BD5', '70AD47') {
    foreach ($list in @(@('satMod', 103), @('lumMod', 102), @('tint', 94)), @(@('satMod', 110), @('lumMod', 100), @('shade', 100)), @(@('lumMod', 99), @('satMod', 120), @('shade', 78))) {
        $lists.Add("<a:srgbClr val=`"$base`">$(-join ($list | ForEach-Object { Format-Transform $_[0] $_[1] }))</a:srgbClr>")
    }
}
while ($lists.Count -lt $perSlide) {
    $base = (Get-Next 2) -eq 0 ? $bases[(Get-Next $bases.Count)] : ('{0:X6}' -f (Get-Next 16777216))
    $steps = 2..(2 + (Get-Next 4)) | ForEach-Object {
        $kind = $names[(Get-Next $names.Count)]
        $value = switch -Regex ($kind) {
            '^(comp|inv|gray|gamma|invGamma)$' { $null; break }
            '^hue' { Get-Next 360; break }
            'Off$' { (Get-Next 121) - 60; break }
            'Mod$' { Get-Next 251; break }
            default { Get-Next 101 }
        }
        Format-Transform $kind $value
    }
    $lists.Add("<a:srgbClr val=`"$base`">$(-join $steps)</a:srgbClr>")
}

$deck = $app.Presentations.Add(0)
$deck.PageSetup.SlideWidth = 960
$deck.PageSetup.SlideHeight = 540
1..2 | ForEach-Object { [void]$deck.Slides.Add($_, 12) }
$deck.RemovePersonalInformation = -1
$deck.SaveAs("$out\base.pptx", 24)
$deck.Close()

$zip = [IO.Compression.ZipFile]::Open("$out\base.pptx", 'Update')
try {
    $slide = 0
    foreach ($colors in $single, $lists) {
        $slide++
        if ($colors.Count -gt $perSlide) { throw "Slide $slide has $($colors.Count) swatches." }
        $xml = [Text.StringBuilder]::new()
        for ($i = 0; $i -lt $colors.Count; $i++) {
            $x = ($i % $columns) * $cell
            $y = [Math]::Floor($i / $columns) * $cell
            [void]$xml.Append("<p:sp><p:nvSpPr><p:cNvPr id=`"$($i + 10)`" name=`"Swatch $i`"/><p:cNvSpPr/><p:nvPr/></p:nvSpPr><p:spPr><a:xfrm><a:off x=`"$x`" y=`"$y`"/><a:ext cx=`"$cell`" cy=`"$cell`"/></a:xfrm><a:prstGeom prst=`"rect`"><a:avLst/></a:prstGeom><a:solidFill>$($colors[$i])</a:solidFill><a:ln><a:noFill/></a:ln></p:spPr></p:sp>")
        }
        $entry = $zip.GetEntry("ppt/slides/slide$slide.xml")
        $reader = [IO.StreamReader]::new($entry.Open())
        $text = $reader.ReadToEnd()
        $reader.Dispose()
        $entry.Delete()
        $writer = [IO.StreamWriter]::new($zip.CreateEntry("ppt/slides/slide$slide.xml").Open())
        $writer.Write($text.Replace('</p:spTree>', "$xml</p:spTree>"))
        $writer.Dispose()
    }
}
finally { $zip.Dispose() }

$deck = $app.Presentations.Open("$out\base.pptx", 0, 0, 0)
$deck.RemovePersonalInformation = -1
$deck.SaveAs("$out\$name.pptx", 24)
$renders = "$out\$name-renders"
New-Item -ItemType Directory -Force $renders | Out-Null
foreach ($slide in $deck.Slides) { $slide.Export(("{0}\slide{1}.png" -f $renders, $slide.SlideIndex), 'PNG', 1280, 720) }
$deck.Close()
Remove-Item "$out\base.pptx"
Remove-Item "$out\$name-renders.zip" -ErrorAction SilentlyContinue
[IO.Compression.ZipFile]::CreateFromDirectory($renders, "$out\$name-renders.zip")
Remove-Item $renders -Recurse
"made: $($single.Count) and $($lists.Count) swatches"
