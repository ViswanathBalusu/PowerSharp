# Copyright (c) PowerSharp contributors. Licensed under the MIT license.
# Makes the reference decks and renders of the table visual tests in PowerPoint (T13.16.01, T13.16.03, T13.16.04). Run through Invoke-PowerPoint.ps1:
#   & Invoke-PowerPoint.ps1 -ScriptPath New-TableDecks.ps1 -ArgumentList <output folder>,<path of corpus/tables/builtin-styles/styles.txt>
param($app, $out, $styles)
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.IO.Compression.FileSystem

function New-Deck {
    $deck = $app.Presentations.Add(0)
    $deck.PageSetup.SlideWidth = 960
    $deck.PageSetup.SlideHeight = 540
    $fonts = $deck.SlideMaster.Theme.ThemeFontScheme
    $fonts.MajorFont.Item(1).Name = 'Arial'
    $fonts.MinorFont.Item(1).Name = 'Arial'
    $deck
}

function Save-Deck($deck, $name) {
    $deck.RemovePersonalInformation = -1
    $deck.SaveAs("$out\$name.pptx", 24)
    $renders = "$out\$name-renders"
    New-Item -ItemType Directory -Force $renders | Out-Null
    foreach ($slide in $deck.Slides) { $slide.Export(("{0}\slide{1}.png" -f $renders, $slide.SlideIndex), 'PNG', 1280, 720) }
    $deck.Close()
    Remove-Item "$out\$name-renders.zip" -ErrorAction SilentlyContinue
    [IO.Compression.ZipFile]::CreateFromDirectory($renders, "$out\$name-renders.zip")
}

function Set-Text($table, $row, $column, $text, $size) {
    $range = $table.Cell($row, $column).Shape.TextFrame.TextRange
    $range.Text = $text
    $range.Font.Size = $size
}

function Add-Table($slide, $rows, $columns, $left, $top, $width, $height, $size) {
    $table = $slide.Shapes.AddTable($rows, $columns, $left, $top, $width, $height).Table
    for ($r = 1; $r -le $rows; $r++) { for ($c = 1; $c -le $columns; $c++) { Set-Text $table $r $c "R$r C$c" $size } }
    $table
}

# 1. Every built-in style: one slide each, with the default flags, each single flag and all flags.
$deck = New-Deck
$number = 0
foreach ($line in Get-Content $styles) {
    $number++
    $id = ($line -split '\|', 2)[0]
    $slide = $deck.Slides.Add($number, 12)
    for ($variant = 0; $variant -lt 8; $variant++) {
        $table = Add-Table $slide 4 4 (16 + 236 * ($variant % 4)) (40 + 260 * [Math]::Floor($variant / 4)) 220 80 9
        $table.ApplyStyle($id, $false)
        if ($variant -gt 0) {
            $on = { param($flag) if ($variant -eq 7 -or $variant -eq $flag) { -1 } else { 0 } }
            $table.FirstRow = & $on 1
            $table.FirstCol = & $on 2
            $table.LastRow = & $on 3
            $table.LastCol = & $on 4
            $table.HorizBanding = & $on 5
            $table.VertBanding = & $on 6
        }
    }
}
Save-Deck $deck 'builtin-styles'

# The same slides with empty cells: what is left to compare are the fills and the borders, without the smoothing of glyphs.
$deck = New-Deck
$number = 0
foreach ($line in Get-Content $styles) {
    $number++
    $id = ($line -split '\|', 2)[0]
    $slide = $deck.Slides.Add($number, 12)
    for ($variant = 0; $variant -lt 8; $variant++) {
        $table = $slide.Shapes.AddTable(4, 4, (16 + 236 * ($variant % 4)), (40 + 260 * [Math]::Floor($variant / 4)), 220, 80).Table
        for ($r = 1; $r -le 4; $r++) { for ($c = 1; $c -le 4; $c++) { $table.Cell($r, $c).Shape.TextFrame.TextRange.Font.Size = 9 } }
        $table.ApplyStyle($id, $false)
        if ($variant -gt 0) {
            $on = { param($flag) if ($variant -eq 7 -or $variant -eq $flag) { -1 } else { 0 } }
            $table.FirstRow = & $on 1
            $table.FirstCol = & $on 2
            $table.LastRow = & $on 3
            $table.LastCol = & $on 4
            $table.HorizBanding = & $on 5
            $table.VertBanding = & $on 6
        }
    }
}
Save-Deck $deck 'builtin-styles-notext'

# 2. Rows that grow: every row asks for 10 points. PowerPoint keeps that in a:tr/@h, so the grown heights that it reports go into the name of the table.
$deck = New-Deck
$long = 'The quick brown fox jumps over the lazy dog and keeps running until the evening comes.'
$slide = $deck.Slides.Add(1, 12)
$table = Add-Table $slide 4 3 40 40 420 40 14
Set-Text $table 1 1 $long 14
Set-Text $table 2 2 "$long $long" 11
Set-Text $table 3 3 "one`rtwo`rthree" 18
Set-Text $table 4 1 'x' 24
for ($r = 1; $r -le 4; $r++) { $table.Rows.Item($r).Height = 10 }
$slide = $deck.Slides.Add(2, 12)
$table = Add-Table $slide 4 3 40 40 360 40 14
$table.Cell(1, 1).Merge($table.Cell(1, 2))
Set-Text $table 1 1 "$long $long" 14
$table.Cell(2, 3).Merge($table.Cell(4, 3))
Set-Text $table 2 3 "$long $long" 14
for ($r = 1; $r -le 4; $r++) { $table.Rows.Item($r).Height = 10 }
$slide = $deck.Slides.Add(3, 12)
$table = Add-Table $slide 3 3 40 40 300 40 14
Set-Text $table 1 1 'Upward text' 14
$table.Cell(1, 1).Shape.TextFrame.Orientation = 2
Set-Text $table 2 2 'Downward text' 14
$table.Cell(2, 2).Shape.TextFrame.Orientation = 3
for ($r = 1; $r -le 3; $r++) { $table.Rows.Item($r).Height = 10 }
$slide = $deck.Slides.Add(4, 12)
$table = $slide.Shapes.AddTable(4, 2, 40, 40, 300, 40).Table
Set-Text $table 2 1 'a' 8
$table.Cell(3, 1).Shape.TextFrame.TextRange.Font.Size = 32
for ($r = 1; $r -le 4; $r++) { $table.Rows.Item($r).Height = 10 }
foreach ($slide in $deck.Slides) {
    $shape = $slide.Shapes.Item(1)
    $shape.Name = 'rows ' + ((1..$shape.Table.Rows.Count | ForEach-Object { $shape.Table.Rows.Item($_).Height.ToString([Globalization.CultureInfo]::InvariantCulture) }) -join ' ')
}
Save-Deck $deck 'row-growth'

# 3. Borders, diagonals, anchors, vertical text, clipping, transparency and right to left.
$deck = New-Deck
function Add-Plain($slide, $rows, $columns, $left, $top, $width, $height) {
    $table = Add-Table $slide $rows $columns $left $top $width $height 14
    $table.ApplyStyle('{5940675A-B579-460E-94D1-54222C63F5DA}', $false)
    $table
}
function Set-Border($cell, $which, $weight, $color, $dash, $style) {
    $border = $cell.Borders.Item($which)
    $border.Visible = -1
    $border.ForeColor.RGB = $color
    $border.Weight = $weight
    if ($dash) { $border.DashStyle = $dash }
    if ($style) { $border.Style = $style }
}
$slide = $deck.Slides.Add(1, 12)
$table = Add-Plain $slide 3 3 60 60 480 180
Set-Border $table.Cell(1, 1) 1 4 255 4 $null
Set-Border $table.Cell(1, 2) 1 4 255 2 $null
Set-Border $table.Cell(2, 1) 4 6 16711680 $null 2
Set-Border $table.Cell(2, 2) 3 8 32768 $null 3
Set-Border $table.Cell(3, 3) 1 10 8388736 $null $null
Set-Border $table.Cell(3, 3) 2 2 0 $null $null
$slide = $deck.Slides.Add(2, 12)
$table = Add-Plain $slide 3 3 60 60 480 180
$table.Cell(1, 1).Merge($table.Cell(2, 2))
Set-Border $table.Cell(1, 1) 5 3 255 $null $null
Set-Border $table.Cell(1, 1) 6 3 16711680 $null $null
Set-Border $table.Cell(3, 3) 6 1 0 $null $null
$slide = $deck.Slides.Add(3, 12)
$table = Add-Plain $slide 1 4 60 60 480 180
$anchors = 1, 3, 4, 3
for ($c = 1; $c -le 4; $c++) { $table.Cell(1, $c).Shape.TextFrame.VerticalAnchor = $anchors[$c - 1] }
$slide = $deck.Slides.Add(4, 12)
$table = Add-Plain $slide 1 3 60 60 240 180
$table.Cell(1, 1).Shape.TextFrame.Orientation = 2
$table.Cell(1, 2).Shape.TextFrame.Orientation = 3
$slide = $deck.Slides.Add(5, 12)
$table = Add-Plain $slide 2 2 60 60 120 80
Set-Text $table 1 1 'Extraordinarily' 24
$slide = $deck.Slides.Add(6, 12)
$slide.Shapes.AddShape(1, 40, 80, 520, 60).Fill.ForeColor.RGB = 255
$table = Add-Plain $slide 2 3 60 60 480 120
foreach ($r in 1, 2) { foreach ($c in 1, 2, 3) {
    $fill = $table.Cell($r, $c).Shape.Fill
    $fill.Solid()
    $fill.ForeColor.RGB = 16711680
    $fill.Transparency = 0.25 * $c
} }
$slide = $deck.Slides.Add(7, 12)
$table = Add-Table $slide 3 4 60 60 480 90 14
$table.TableDirection = 2
$table.FirstCol = -1
Save-Deck $deck 'borders-text'
"made"
