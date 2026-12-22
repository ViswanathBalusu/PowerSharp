# Copyright (c) PowerSharp contributors. Licensed under the MIT license.
# Makes the deck of the canonical structure with PowerPoint (T20.09.06). See README.md.
# Run through a script that passes a PowerPoint Application and an output folder: & make.ps1 $app $out
param($app, $out)
if (-not $out -or -not (Test-Path -LiteralPath $out)) { throw 'The output folder is missing.' }
$click = 1; $with = 2; $after = 3
$p = $app.Presentations.Add(0); $p.RemovePersonalInformation = -1
function New-Slide($count) {
  $s = $p.Slides.Add($p.Slides.Count + 1, 12)
  for ($i = 0; $i -lt $count; $i++) { $null = $s.Shapes.AddShape(1, 40 + 110 * $i, 200, 90, 90) }
  $s
}
function Add-Effects($slide, $triggers) { for ($i = 0; $i -lt $triggers.Count; $i++) { $null = $slide.TimeLine.MainSequence.AddEffect($slide.Shapes($i + 1), 10, 0, $triggers[$i]) } }
# 1: three clicks; 2: every trigger; 3 and 4: the first effect starts with the slide; 5: two after each other and a click
Add-Effects (New-Slide 3) $click, $click, $click
$s = New-Slide 6; Add-Effects $s $click, $with, $after, $with, $after, $click
$e = $s.TimeLine.MainSequence; $e.Item(1).Timing.Duration = 1; $e.Item(2).Timing.Duration = 2; $e.Item(2).Timing.TriggerDelayTime = 0.5; $e.Item(4).Timing.TriggerDelayTime = 1.25
Add-Effects (New-Slide 3) $with, $after, $click
Add-Effects (New-Slide 3) $after, $with, $after
Add-Effects (New-Slide 4) $click, $after, $after, $click
# 6: two trigger shapes, one of them with two clicks and an effect after the other, beside a main sequence
$s = New-Slide 6; Add-Effects $s $click, $with
$a = $s.TimeLine.InteractiveSequences.Add(); $x = $a.AddEffect($s.Shapes(3), 10, 0, 4); $x.Timing.TriggerShape = $s.Shapes(5)
$x = $a.AddEffect($s.Shapes(4), 10, 0, 4); $x.Timing.TriggerShape = $s.Shapes(5)
$x = $a.AddEffect($s.Shapes(3), 10, 0, $after); $x.Exit = -1
$b = $s.TimeLine.InteractiveSequences.Add(); $x = $b.AddEffect($s.Shapes(4), 53, 0, 4); $x.Timing.TriggerShape = $s.Shapes(6)
# 7: repeats, whose end is not known, and one that starts after them
$s = New-Slide 3; Add-Effects $s $click, $after, $after
$s.TimeLine.MainSequence.Item(1).Timing.RepeatCount = 3; $s.TimeLine.MainSequence.Item(2).Timing.AutoReverse = -1
$p.SaveAs("$out\animations-sequences.pptx", 24); $p.Close()
