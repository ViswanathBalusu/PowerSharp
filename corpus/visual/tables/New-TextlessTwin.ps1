# Copyright (c) PowerSharp contributors. Licensed under the MIT license.
# Makes the textless twin of a table deck in PowerPoint (T13.16.04): the same slides with every cell emptied, its font size kept. The picture with text minus the picture without
# it is the text alone. Run through Invoke-PowerPoint.ps1:
#   & Invoke-PowerPoint.ps1 -ScriptPath New-TextlessTwin.ps1 -ArgumentList <deck.pptx>,<output folder>,<name of the twin>
param($app, $source, $out, $name)
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.IO.Compression.FileSystem

$deck = $app.Presentations.Open($source, -1, 0, 0)
foreach ($slide in $deck.Slides) {
    foreach ($shape in $slide.Shapes) {
        if (-not $shape.HasTable) { continue }
        $table = $shape.Table
        $heights = 1..$table.Rows.Count | ForEach-Object { $table.Rows.Item($_).Height }
        for ($r = 1; $r -le $table.Rows.Count; $r++) {
            for ($c = 1; $c -le $table.Columns.Count; $c++) {
                $range = $table.Cell($r, $c).Shape.TextFrame.TextRange
                if ($range.Text.Length -eq 0) { continue }
                $size = $range.Font.Size
                $range.Text = ''
                $range.Font.Size = $size
            }
        }
        for ($r = 1; $r -le $table.Rows.Count; $r++) { $table.Rows.Item($r).Height = $heights[$r - 1] }
        for ($r = 1; $r -le $table.Rows.Count; $r++) {
            if ([Math]::Abs($table.Rows.Item($r).Height - $heights[$r - 1]) -gt 0.01) { throw "Row $r of slide $($slide.SlideIndex) changed its height." }
        }
    }
}
$deck.RemovePersonalInformation = -1
$deck.SaveAs("$out\$name.pptx", 24)
$renders = "$out\$name-renders"
New-Item -ItemType Directory -Force $renders | Out-Null
foreach ($slide in $deck.Slides) { $slide.Export(("{0}\slide{1}.png" -f $renders, $slide.SlideIndex), 'PNG', 1280, 720) }
$deck.Close()
Remove-Item "$out\$name-renders.zip" -ErrorAction SilentlyContinue
[IO.Compression.ZipFile]::CreateFromDirectory($renders, "$out\$name-renders.zip")
Remove-Item $renders -Recurse
'made'
