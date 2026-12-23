# Copyright (c) PowerSharp contributors. Licensed under the MIT license.
# Makes the deck animations-builds with PowerPoint (T20.12, T20.13.01, T20.13.02): text, charts and SmartArt that come in parts, after-effects and sounds. See README.md.
# Run through a script that passes a PowerPoint Application and an output folder: & make.ps1 $app $out
# The folder has chart.pptx (animations-chart-builds) and smartart.pptx (smartart-row), whose first slides are copied.
param($app, $out)
if (-not $out -or -not (Test-Path -LiteralPath $out)) { throw 'The output folder is missing.' }
$log = New-Object System.Collections.Generic.List[string]
$p = $app.Presentations.Add(0); $p.RemovePersonalInformation = -1

# a short tone, made here
function New-Wav($path, $freq) {
  $n = 4000; $ms = New-Object IO.MemoryStream; $w = New-Object IO.BinaryWriter $ms
  $w.Write([Text.Encoding]::ASCII.GetBytes('RIFF')); $w.Write([int](36+$n)); $w.Write([Text.Encoding]::ASCII.GetBytes('WAVEfmt ')); $w.Write([int]16)
  $w.Write([int16]1); $w.Write([int16]1); $w.Write([int]8000); $w.Write([int]8000); $w.Write([int16]1); $w.Write([int16]8)
  $w.Write([Text.Encoding]::ASCII.GetBytes('data')); $w.Write([int]$n)
  for ($i=0;$i -lt $n;$i++) { $w.Write([byte](128 + [math]::Round(60*[math]::Sin(2*[math]::PI*$freq*$i/8000)))) }
  $w.Flush(); [IO.File]::WriteAllBytes($path, $ms.ToArray())
}
New-Wav "$out\tone-a.wav" 440

# A slide with a text of the given levels in a rectangle (shape 1), a text box with the same text (shape 2) and two rectangles without text.
function New-Text($name, $levels, $block) {
  $s = $p.Slides.Add($p.Slides.Count + 1, 12); $n = $levels.Count
  $r = $s.Shapes.AddShape(1, 20, 20, 300, 400); $b = $s.Shapes.AddTextbox(1, 340, 20, 300, 400); $null = $s.Shapes.AddShape(1, 660, 20, 90, 90); $null = $s.Shapes.AddShape(1, 660, 150, 90, 90)
  foreach ($x in $r, $b) {
    $x.TextFrame.TextRange.Text = (1..$n | ForEach-Object { "Paragraph number $_" }) -join "`r"
    for ($i = 1; $i -le $n; $i++) { $x.TextFrame.TextRange.Paragraphs($i).IndentLevel = $levels[$i - 1] }
  }
  $s.Name = $name
  try { & $block $s $s.TimeLine.MainSequence $r $b; $log.Add("$($s.SlideIndex) $name ok") } catch { $log.Add("$($s.SlideIndex) $name failed: " + $_.Exception.Message) }
}
$five = 1, 2, 3, 4, 5, 1, 2
$two = 1, 2, 1

# The build kinds of the object model: 0 as one object, 1 all at once, 2 to 6 by the first to the fifth level. The number in a name is that kind.
foreach ($k in 0..6) {
  foreach ($t in 1, 2, 3) { New-Text "text $k trigger $t" $five { param($s, $q, $r, $b) $null = $q.AddEffect($r, 10, $k, $t) } }
  New-Text "textbox $k" $five { param($s, $q, $r, $b) $null = $q.AddEffect($b, 10, $k, 1) }
  foreach ($to in 0..6) { if ($k -ne $to) { New-Text "switch $k to $to" $five { param($s, $q, $r, $b) $x = $q.AddEffect($r, 10, $k, 1); $null = $q.ConvertToBuildLevel($x, $to) } } }
}
New-Text 'switch 0 to 2 between' $two { param($s, $q, $r, $b) $null = $q.AddEffect($s.Shapes(3), 10, 0, 1); $x = $q.AddEffect($r, 22, 0, 3); $x.EffectParameters.Direction = 4; $x.Timing.Duration = 0.8; $x.Timing.TriggerDelayTime = 0.2; $null = $q.AddEffect($s.Shapes(4), 10, 0, 2); $null = $q.ConvertToBuildLevel($q.Item(2), 2) }
New-Text 'switch 0 to 2 with' $two { param($s, $q, $r, $b) $null = $q.AddEffect($s.Shapes(3), 10, 0, 1); $x = $q.AddEffect($r, 10, 0, 2); $null = $q.ConvertToBuildLevel($q.Item(2), 2) }
New-Text 'switch 2 to 0 after' $two { param($s, $q, $r, $b) $x = $q.AddEffect($r, 10, 2, 3); $null = $q.ConvertToBuildLevel($x, 0) }
New-Text 'exit 2' $two { param($s, $q, $r, $b) $x = $q.AddEffect($r, 10, 0, 1); $x.Exit = -1; $null = $q.ConvertToBuildLevel($x, 2) }
New-Text 'spin 2' $two { param($s, $q, $r, $b) $null = $q.AddEffect($r, 61, 2, 1) }
New-Text 'path 2' $two { param($s, $q, $r, $b) $null = $q.AddEffect($r, 149, 2, 1) }

New-Text 'deep 2' (2, 1, 2) { param($s, $q, $r, $b) $null = $q.AddEffect($r, 10, 2, 1) }
New-Text 'deep 3' (3, 1, 3, 2) { param($s, $q, $r, $b) $null = $q.AddEffect($r, 10, 3, 1) }
New-Text 'deep textbox 2' (2, 1, 2) { param($s, $q, $r, $b) $null = $q.AddEffect($b, 10, 2, 1) }
New-Text 'textbox 2 trigger 3' $two { param($s, $q, $r, $b) $null = $q.AddEffect($b, 10, 2, 3) }
New-Text 'textbox 1 trigger 2' $two { param($s, $q, $r, $b) $null = $q.AddEffect($b, 10, 1, 2) }
New-Text 'blank 2' $two { param($s, $q, $r, $b) $r.TextFrame.TextRange.Text = "One`r`rThree"; $null = $q.AddEffect($r, 10, 2, 1) }
New-Text 'exit 1' $two { param($s, $q, $r, $b) $x = $q.AddEffect($r, 10, 0, 1); $x.Exit = -1; $null = $q.ConvertToBuildLevel($x, 1) }
New-Text 'exit 2 trigger 3' $two { param($s, $q, $r, $b) $null = $q.AddEffect($s.Shapes(3), 10, 0, 1); $x = $q.AddEffect($r, 10, 0, 3); $x.Exit = -1; $null = $q.ConvertToBuildLevel($x, 2) }
New-Text 'exit 2 reverse' $two { param($s, $q, $r, $b) $x = $q.AddEffect($r, 10, 0, 1); $x.Exit = -1; $x = $q.ConvertToBuildLevel($x, 2); $null = $q.ConvertToAnimateInReverse($x, -1) }
New-Text 'second group 2' $two { param($s, $q, $r, $b) $null = $q.AddEffect($r, 10, 0, 1); $x = $q.AddEffect($r, 61, 0, 1); $null = $q.ConvertToBuildLevel($x, 2) }
New-Text 'after 1 switched to 2' $two { param($s, $q, $r, $b) $x = $q.AddEffect($r, 10, 0, 1); $x = $q.ConvertToAfterEffect($x, 1, 255); $null = $q.ConvertToBuildLevel($x, 2) }
New-Text 'after 2 switched to 2' $two { param($s, $q, $r, $b) $x = $q.AddEffect($r, 10, 0, 1); $x = $q.ConvertToAfterEffect($x, 2); $null = $q.ConvertToBuildLevel($x, 2) }
New-Text 'unit 1 switched to 2' $two { param($s, $q, $r, $b) $x = $q.AddEffect($r, 10, 0, 1); $x = $q.ConvertToTextUnitEffect($x, 1); $null = $q.ConvertToBuildLevel($x, 2) }
New-Text 'unit 1 of paragraph 1 of 2' $two { param($s, $q, $r, $b) $null = $q.AddEffect($r, 10, 2, 1); $null = $q.ConvertToTextUnitEffect($q.Item(2), 1) }

# background, order, words and letters
foreach ($k in 0, 1, 2, 3) {
  foreach ($on in 0, -1) { New-Text "background $on of $k" $five { param($s, $q, $r, $b) $x = $q.AddEffect($r, 10, $k, 1); $null = $q.ConvertToAnimateBackground($x, $on) } }
  New-Text "reverse of $k" $five { param($s, $q, $r, $b) $x = $q.AddEffect($r, 10, $k, 1); $null = $q.ConvertToAnimateInReverse($x, -1) }
  foreach ($u in 1, 2) { New-Text "unit $u of $k" $two { param($s, $q, $r, $b) $x = $q.AddEffect($r, 10, $k, 1); $null = $q.ConvertToTextUnitEffect($x, $u) } }
}
New-Text 'background 0 again of 2' $five { param($s, $q, $r, $b) $x = $q.AddEffect($r, 10, 2, 1); $x = $q.ConvertToAnimateBackground($x, -1); $null = $q.ConvertToAnimateBackground($x, 0) }
New-Text 'unit 0 of 0' $two { param($s, $q, $r, $b) $x = $q.AddEffect($r, 10, 0, 1); $x = $q.ConvertToTextUnitEffect($x, 1); $null = $q.ConvertToTextUnitEffect($x, 0) }
New-Text 'unit 1 of 0 spin' $two { param($s, $q, $r, $b) $x = $q.AddEffect($r, 61, 0, 1); $null = $q.ConvertToTextUnitEffect($x, 1) }
New-Text 'unit 1 textbox' $two { param($s, $q, $r, $b) $x = $q.AddEffect($b, 10, 0, 1); $null = $q.ConvertToTextUnitEffect($x, 1) }
New-Text 'advance 2' $two { param($s, $q, $r, $b) $a = $r.AnimationSettings; $a.Animate = -1; $a.EntryEffect = 3844; $a.TextLevelEffect = 1; $a.AdvanceMode = 2; $a.AdvanceTime = 1.5 }
New-Text 'paragraph 2' $two { param($s, $q, $r, $b) $x = $q.AddEffect($r, 10, 0, 1); $x.Paragraph = 2 }
New-Text 'paragraph 1 and 3' $two { param($s, $q, $r, $b) $x = $q.AddEffect($r, 10, 0, 1); $x.Paragraph = 1; $x = $q.AddEffect($r, 10, 0, 3); $x.Paragraph = 3 }

# paragraphs that come into a text with a build: the place, the level and the build
foreach ($k in 0, 1, 2, 3) {
  foreach ($at in 1, 2, 3, 4) {
    foreach ($level in 1, 2) {
      New-Text "insert $at level $level of $k" $two { param($s, $q, $r, $b) $x = $q.AddEffect($r, 10, $k, 1)
        $t = $r.TextFrame.TextRange
        if ($at -le 3) { $n = $t.Paragraphs($at).InsertBefore("New`r") } else { $n = $t.InsertAfter("`rNew") }
        $t.Paragraphs($at).IndentLevel = $level }
    }
  }
}
New-Text 'insert 3 of mixed' $two { param($s, $q, $r, $b) $null = $q.AddEffect($r, 10, 3, 1); $q.Item(2).Timing.TriggerType = 3; $q.Item(2).Timing.Duration = 2; $q.Item(3).EffectType = 22; $null = $r.TextFrame.TextRange.Paragraphs(3).InsertBefore("New`r") }
$mixed = { param($q, $r) $null = $q.AddEffect($r, 10, 3, 1); $q.Item(2).Timing.TriggerType = 3; $q.Item(2).Timing.Duration = 2; $q.Item(3).EffectType = 22 }
New-Text 'insert 1 of mixed' $two { param($s, $q, $r, $b) & $mixed $q $r; $null = $r.TextFrame.TextRange.Paragraphs(1).InsertBefore("New`r") }
New-Text 'insert 2 of mixed' $two { param($s, $q, $r, $b) & $mixed $q $r; $null = $r.TextFrame.TextRange.Paragraphs(2).InsertBefore("New`r") }
New-Text 'insert 4 of mixed' $two { param($s, $q, $r, $b) & $mixed $q $r; $null = $r.TextFrame.TextRange.InsertAfter("`rNew") }
New-Text 'switch mixed to 0 by 2' $two { param($s, $q, $r, $b) & $mixed $q $r; $null = $q.ConvertToBuildLevel($q.Item(2), 0) }
New-Text 'switch mixed to 0 by 3' $two { param($s, $q, $r, $b) & $mixed $q $r; $null = $q.ConvertToBuildLevel($q.Item(3), 0) }
New-Text 'insert 2 of custom' $two { param($s, $q, $r, $b) $null = $q.AddEffect($r, 10, 2, 1); $q.Item(2).Delete(); $null = $r.TextFrame.TextRange.Paragraphs(2).InsertBefore("New`r") }
New-Text 'split 1 of 2' $two { param($s, $q, $r, $b) $null = $q.AddEffect($r, 10, 3, 1); $null = $r.TextFrame.TextRange.Paragraphs(1).Characters(4, 1).InsertAfter("`r") }

# after-effects (1 dim, 2 hide, 3 hide on the next click) and sounds
function New-Shapes($name, $effects, $block) {
  $s = $p.Slides.Add($p.Slides.Count + 1, 12); $q = $s.TimeLine.MainSequence; $place = 0
  foreach ($start in $effects) { $r = $s.Shapes.AddShape(1, 20 + 100 * $place, 200, 90, 90); $null = $q.AddEffect($r, 10, 0, $start); $place++ }
  $s.Name = $name
  try { & $block $s $q; $log.Add("$($s.SlideIndex) $name ok") } catch { $log.Add("$($s.SlideIndex) $name failed: " + $_.Exception.Message) }
}
foreach ($a in 1, 2, 3) {
  New-Shapes "after $a of 1 in c" @(1) { param($s, $q) $null = $q.ConvertToAfterEffect($q.Item(1), $a, 255) }
  foreach ($i in 1, 2, 3, 4) { New-Shapes "after $a of $i in c w a c" @(1, 2, 3, 1) { param($s, $q) $null = $q.ConvertToAfterEffect($q.Item($i), $a, 255) } }
  New-Shapes "after $a then 0 of 1 in c c" @(1, 1) { param($s, $q) $x = $q.ConvertToAfterEffect($q.Item(1), $a, 255); $null = $q.ConvertToAfterEffect($x, 0) }
  New-Text "after $a of text 2" $two { param($s, $q, $r, $b) $x = $q.AddEffect($r, 10, 2, 1); $null = $q.ConvertToAfterEffect($x, $a, 255) }
}
New-Shapes 'after 1 scheme of 1 in c' @(1) { param($s, $q) $null = $q.ConvertToAfterEffect($q.Item(1), 1, 0, 6) }
New-Shapes 'after 3 of 1 in c, trigger 2' @(1, 1) { param($s, $q) $null = $q.ConvertToAfterEffect($q.Item(1), 3); $q.Item(2).Timing.TriggerType = 2 }
New-Shapes 'after 3 of 1 in c, remove 2' @(1, 1) { param($s, $q) $null = $q.ConvertToAfterEffect($q.Item(1), 3); $q.Item(2).Delete() }
New-Shapes 'after 3 of 1 in c, add' @(1) { param($s, $q) $null = $q.ConvertToAfterEffect($q.Item(1), 3); $r = $s.Shapes.AddShape(1, 320, 200, 90, 90); $null = $q.AddEffect($r, 10, 0, 1) }
New-Shapes 'after 2 of 1 in c, duration' @(1) { param($s, $q) $x = $q.ConvertToAfterEffect($q.Item(1), 2); $x.Timing.Duration = 2; $x.Timing.TriggerDelayTime = 1 }
New-Shapes 'after 1 of 1 in c, duration' @(1) { param($s, $q) $x = $q.ConvertToAfterEffect($q.Item(1), 1, 255); $x.Timing.Duration = 2; $x.Timing.TriggerDelayTime = 1 }
New-Shapes 'sound start' @(1, 1) { param($s, $q) $q.Item(1).EffectInformation.SoundEffect.ImportFromFile("$out\tone-a.wav") }
New-Shapes 'sound stop' @(1, 1) { param($s, $q) $q.Item(2).EffectInformation.SoundEffect.Type = 1 }
New-Shapes 'sound stop delayed' @(1, 1) { param($s, $q) $q.Item(2).EffectInformation.SoundEffect.Type = 1; $q.Item(2).Timing.TriggerDelayTime = 1; $q.Item(2).Timing.Duration = 2 }
New-Shapes 'sound start delayed' @(1, 1) { param($s, $q) $q.Item(1).EffectInformation.SoundEffect.ImportFromFile("$out\tone-a.wav"); $q.Item(1).Timing.TriggerDelayTime = 1; $q.Item(1).Timing.Duration = 2 }
New-Shapes 'sound start and after 2' @(1, 1) { param($s, $q) $q.Item(1).EffectInformation.SoundEffect.ImportFromFile("$out\tone-a.wav"); $null = $q.ConvertToAfterEffect($q.Item(1), 2) }
New-Shapes 'sound none' @(1, 1) { param($s, $q) $q.Item(1).EffectInformation.SoundEffect.ImportFromFile("$out\tone-a.wav"); $q.Item(1).EffectInformation.SoundEffect.Type = 0 }

# charts and SmartArt: what the object model makes of an effect. It refuses the levels of charts (7 to 11) and diagrams (12 to 28), in AddEffect and in ConvertToBuildLevel.
foreach ($g in 'chart', 'smartart') {
  $null = $p.Slides.InsertFromFile("$out\$g.pptx", $p.Slides.Count, 1, 1); $s = $p.Slides($p.Slides.Count); $s.Name = $g
  $f = $null; foreach ($x in $s.Shapes) { if ($x.HasChart -or $x.HasSmartArt) { $f = $x } }
  $q = $s.TimeLine.MainSequence; while ($q.Count) { $q.Item(1).Delete() }
  $null = $q.AddEffect($f, 10, 0, 1); $log.Add("$($s.SlideIndex) $g ok")
}
$p.SaveAs("$out\animations-builds.pptx", 24); $p.Close()
[IO.File]::WriteAllLines("$out\log.txt", $log)
