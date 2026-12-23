# Copyright (c) PowerSharp contributors. Licensed under the MIT license.
# Makes the deck of the built-in table styles in PowerPoint: one slide with a table of five rows and columns for each line of styles.txt (T13.03.02).
param([Parameter(Mandatory)][string]$Output)
$ErrorActionPreference = 'Stop'
$app = New-Object -ComObject PowerPoint.Application
if ($app.Presentations.Count -gt 0) { throw 'Close the presentations of PowerPoint first.' }
try {
    $deck = $app.Presentations.Add(0)
    $number = 0
    foreach ($line in Get-Content (Join-Path $PSScriptRoot 'styles.txt')) {
        $number++
        $id, $name = $line -split '\|', 2
        $table = $deck.Slides.Add($number, 12).Shapes.AddTable(5, 5, 60, 60, 600, 200).Table
        $table.ApplyStyle($id, $false)
        if ($table.Style.Name -ne $name -or $table.Style.Id -ne $id) { throw "PowerPoint calls $id '$($table.Style.Name)', not '$name'." }
    }
    $deck.RemovePersonalInformation = -1
    $deck.SaveAs([IO.Path]::GetFullPath($Output), 24)
    $deck.Close()
}
finally { $app.Quit() }