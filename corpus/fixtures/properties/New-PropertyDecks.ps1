# Copyright (c) PowerSharp contributors. Licensed under the MIT license.
# Makes a deck with core, custom properties, tags, custom XML parts and customer data with PowerPoint (TR-DOM-006).
# Run through a script that passes a PowerPoint Application and an output folder: & make.ps1 $app $out
# The deck stays out of git (FR-TST-040); add it to the corpus with the manual tag feature:fixture-properties.
param($app, $out)

function Invoke-Member($target, $name, $arguments) {
    [System.__ComObject].InvokeMember($name, [Reflection.BindingFlags]::InvokeMethod, $null, $target, [object[]]$arguments)
}

$p = $app.Presentations.Add(0)
$s = $p.Slides.Add(1, 2)
$s.Shapes.Item(1).TextFrame.TextRange.Text = 'Property fixture'
$s.Shapes.Item(2).TextFrame.TextRange.Text = "One two three`rFour five"
$custom = $p.CustomDocumentProperties
foreach ($row in @(
        @('Text', 4, 'hello'),
        @('Whole', 1, 42),
        @('Flag', 2, $true),
        @('When', 3, [datetime]::new(2024, 1, 2, 3, 4, 5, [DateTimeKind]::Utc)),
        @('Real', 5, 2.5))) {
    try { [void](Invoke-Member $custom 'Add' @($row[0], $false, $row[1], $row[2])) }
    catch { "custom $($row[0]): $($_.Exception.Message)" }
}

$owners = [ordered]@{ presentation = $p; slide = $s; shape = $s.Shapes.Item(1); master = $p.SlideMaster; layout = $p.SlideMaster.CustomLayouts.Item(2) }
foreach ($name in $owners.Keys) {
    try { $owners[$name].Tags.Add('OWNER', $name) } catch { "tags on ${name}: $($_.Exception.Message)" }
}

try { [void]$p.CustomXMLParts.Add('<deck xmlns="http://example.com/deck">1</deck>') } catch { "custom XML: $($_.Exception.Message)" }
foreach ($name in 'slide', 'shape') {
    try {
        $part = $owners[$name].CustomerData.Add()
        [void]$part.LoadXML("<data xmlns=`"http://example.com/$name`">1</data>")
    }
    catch { "customer data on ${name}: $($_.Exception.Message)" }
}

$p.RemovePersonalInformation = -1
$p.SaveAs("$out\properties.pptx", 24)
$p.Close()
