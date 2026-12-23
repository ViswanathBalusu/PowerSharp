# Copyright (c) PowerSharp contributors. Licensed under the MIT license.
# Makes the deck animations-shape-edits with PowerPoint (T20.13): pairs of slides, before and after an edit of the shapes that the effects animate. See README.md.
# Run through a script that passes a PowerPoint Application and an output folder: & make.ps1 $app $out
param($app, $out)
if (-not $out -or -not (Test-Path -LiteralPath $out)) { throw 'The output folder is missing.' }
$log = New-Object System.Collections.Generic.List[string]
$p = $app.Presentations.Add(0); $p.RemovePersonalInformation = -1

# Three rectangles, A to C, with the effects A on a click, B with it, C after it and A again on a click, and a sequence that a click on B starts, which animates C.
function New-Base($s) {
  $n = 0; foreach ($name in 'A', 'B', 'C') { $r = $s.Shapes.AddShape(1, 20 + 100 * $n, 200, 90, 90); $r.Name = $name; $n++ }
  $q = $s.TimeLine.MainSequence; $null = $q.AddEffect($s.Shapes('A'), 10, 0, 1); $null = $q.AddEffect($s.Shapes('B'), 10, 0, 2); $null = $q.AddEffect($s.Shapes('C'), 10, 0, 3); $null = $q.AddEffect($s.Shapes('A'), 61, 0, 1)
  $x = $s.TimeLine.InteractiveSequences.Add().AddEffect($s.Shapes('C'), 61, 0, 4); $x.Timing.TriggerShape = $s.Shapes('B')
}
# The same with the group G of A and B, which has the effects in their place.
function New-Grouped($s) {
  $n = 0; foreach ($name in 'A', 'B', 'C') { $r = $s.Shapes.AddShape(1, 20 + 100 * $n, 200, 90, 90); $r.Name = $name; $n++ }
  $s.Shapes.Range(@('A', 'B')).Group().Name = 'G'
  $q = $s.TimeLine.MainSequence; $null = $q.AddEffect($s.Shapes('G'), 10, 0, 1); $null = $q.AddEffect($s.Shapes('C'), 10, 0, 3); $null = $q.AddEffect($s.Shapes('G'), 61, 0, 1)
  $x = $s.TimeLine.InteractiveSequences.Add().AddEffect($s.Shapes('C'), 61, 0, 4); $x.Timing.TriggerShape = $s.Shapes('G')
}
function Edit($make, $edit, $block) {
  $s = $p.Slides.Add($p.Slides.Count + 1, 12)
  try {
    & $make $s; $s.Name = "before $($s.SlideIndex): $make"; $t = $s.Duplicate().Item(1); $t.Name = "after $($s.SlideIndex): $edit"
    & $block $t; $log.Add("$($s.SlideIndex) $edit ok")
  } catch { $log.Add("$($s.SlideIndex) $edit failed: " + $_.Exception.Message) }
}
Edit 'New-Base' 'nothing' { param($t) }
foreach ($name in 'A', 'B', 'C') { Edit 'New-Base' "delete $name" { param($t) $t.Shapes($name).Delete() } }
Edit 'New-Base' 'group A B' { param($t) $t.Shapes.Range(@('A', 'B')).Group().Name = 'G' }
Edit 'New-Base' 'group A C' { param($t) $t.Shapes.Range(@('A', 'C')).Group().Name = 'G' }
Edit 'New-Base' 'group A B C' { param($t) $t.Shapes.Range(@('A', 'B', 'C')).Group().Name = 'G' }
Edit 'New-Base' 'group A B, ungroup' { param($t) $null = $t.Shapes.Range(@('A', 'B')).Group().Ungroup() }
Edit 'New-Grouped' 'ungroup G' { param($t) $null = $t.Shapes('G').Ungroup() }
Edit 'New-Grouped' 'delete A in G' { param($t) $t.Shapes('G').GroupItems('A').Delete() }
Edit 'New-Grouped' 'delete G' { param($t) $t.Shapes('G').Delete() }
Edit 'New-Grouped' 'group G C' { param($t) $t.Shapes.Range(@('G', 'C')).Group().Name = 'H' }
foreach ($name in 'A', 'B') { Edit 'New-Base' "duplicate $name" { param($t) $t.Shapes($name).Duplicate().Name = 'D' } }

# placeholders and another layout
function New-Placeholders($s) {
  $s.Layout = 2; $s.Shapes(1).TextFrame.TextRange.Text = 'Title'; $s.Shapes(2).TextFrame.TextRange.Text = "One`rTwo"
  $q = $s.TimeLine.MainSequence; $null = $q.AddEffect($s.Shapes(1), 10, 0, 1); $null = $q.AddEffect($s.Shapes(2), 10, 2, 1)
}
function New-EmptyPlaceholders($s) { $s.Layout = 2; $q = $s.TimeLine.MainSequence; $null = $q.AddEffect($s.Shapes(1), 10, 0, 1); $null = $q.AddEffect($s.Shapes(2), 10, 0, 1) }
foreach ($layout in 12, 11, 1) { Edit 'New-Placeholders' "layout $layout" { param($t) $t.Layout = $layout }; Edit 'New-EmptyPlaceholders' "layout $layout" { param($t) $t.Layout = $layout } }
Edit 'New-EmptyPlaceholders' 'text 1' { param($t) $t.Shapes(1).TextFrame.TextRange.Text = 'Title' }

# a shape that shows nothing, then gets a text or a fill
function New-Hidden($s) { $r = $s.Shapes.AddShape(1, 20, 200, 90, 90); $r.Fill.Visible = 0; $r.Line.Visible = 0; $null = $s.TimeLine.MainSequence.AddEffect($r, 10, 0, 1); $null = $s.TimeLine.MainSequence.AddEffect($r, 61, 0, 2) }
Edit 'New-Hidden' 'text 1' { param($t) $t.Shapes(1).TextFrame.TextRange.Text = 'T' }
Edit 'New-Hidden' 'fill 1' { param($t) $t.Shapes(1).Fill.Visible = -1 }
Edit 'New-Hidden' 'line 1' { param($t) $t.Shapes(1).Line.Visible = -1 }
function New-Shown($s) { $r = $s.Shapes.AddShape(1, 20, 200, 90, 90); $r.TextFrame.TextRange.Text = 'T'; $null = $s.TimeLine.MainSequence.AddEffect($r, 10, 0, 1); $null = $s.TimeLine.MainSequence.AddEffect($r, 61, 0, 2) }
Edit 'New-Shown' 'hide' { param($t) $r = $t.Shapes(1); $r.TextFrame.TextRange.Text = ''; $r.Fill.Visible = 0; $r.Line.Visible = 0 }
Edit 'New-Shown' 'no fill' { param($t) $r = $t.Shapes(1); $r.Fill.Visible = 0; $r.Line.Visible = 0 }
Edit 'New-Shown' 'no text' { param($t) $t.Shapes(1).TextFrame.TextRange.Text = '' }

$p.SaveAs("$out\animations-shape-edits.pptx", 24); $p.Close()
[IO.File]::WriteAllLines("$out\log-edits.txt", $log)
