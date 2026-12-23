# Copyright (c) PowerSharp contributors. Licensed under the MIT license.
# Makes the two decks of the table editing conformance test in PowerPoint (T13.15.04): the tables before the commands, and the same tables after them.
# Run through Invoke-PowerPoint.ps1: & Invoke-PowerPoint.ps1 -ScriptPath New-EditingDecks.ps1 -ArgumentList <output folder>
# PowerPoint has no member of its object model that distributes rows or columns, so that command is not part of the decks.
param($app, $out)
$ErrorActionPreference = 'Stop'

function New-Deck {
    $deck = $app.Presentations.Add(0)
    $deck.PageSetup.SlideWidth = 960
    $deck.PageSetup.SlideHeight = 540
    $deck
}

# One slide for each command, in the order of the commands of the test.
function Add-Start($deck, $name) {
    $slide = $deck.Slides.Add($deck.Slides.Count + 1, 12)
    $shape = $slide.Shapes.AddTable(3, 3, 60, 60, 300, 90)
    $shape.Name = $name
    $table = $shape.Table
    for ($r = 1; $r -le 3; $r++) { for ($c = 1; $c -le 3; $c++) { $table.Cell($r, $c).Shape.TextFrame.TextRange.Text = "R$r C$c" } }
    $table.Cell(2, 2).Shape.Fill.Solid()
    $table.Cell(2, 2).Shape.Fill.ForeColor.RGB = 255
    $table.Rows.Item(2).Height = 40
    $table.Columns.Item(2).Width = 120
    $table
}

$commands = [ordered]@{
    insertRow = { param($t) [void]$t.Rows.Add(3) }
    insertColumn = { param($t) [void]$t.Columns.Add(3) }
    deleteRow = { param($t) $t.Rows.Item(2).Delete() }
    deleteColumn = { param($t) $t.Columns.Item(2).Delete() }
    mergeBlock = { param($t) $t.Cell(1, 1).Merge($t.Cell(2, 2)) }
    mergeRow = { param($t) $t.Cell(2, 1).Merge($t.Cell(2, 3)) }
    splitCell = { param($t) $t.Cell(2, 2).Split(1, 2) }
    splitMerged = { param($t) $t.Cell(1, 1).Split(1, 2) }
}

$before = New-Deck
$after = New-Deck
foreach ($name in $commands.Keys) {
    foreach ($deck in $before, $after) {
        $table = Add-Start $deck $name
        if ($name -eq 'splitMerged') { $table.Cell(1, 1).Merge($table.Cell(1, 2)) }
    }
    & $commands[$name] $after.Slides.Item($after.Slides.Count).Shapes.Item(1).Table
}

foreach ($pair in @(@($before, 'editing-before'), @($after, 'editing-after'))) {
    $deck = $pair[0]
    $deck.RemovePersonalInformation = -1
    $deck.SaveAs("$out\$($pair[1]).pptx", 24)
    $deck.Close()
}
"made"
