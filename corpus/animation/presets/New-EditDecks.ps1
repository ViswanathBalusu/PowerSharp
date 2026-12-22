# Copyright (c) PowerSharp contributors. Licensed under the MIT license.
# Makes the deck animations-edits with PowerPoint (T20.11): pairs of slides, before and after one edit of the animation pane. See README.md.
# Run through a script that passes a PowerPoint Application and an output folder: & make.ps1 $app $out
param($app, $out)
if (-not $out -or -not (Test-Path -LiteralPath $out)) { throw 'The output folder is missing.' }
$log = New-Object System.Collections.Generic.List[string]
$trigger = @{ c = 1; w = 2; a = 3 }
$p = $app.Presentations.Add(0); $p.RemovePersonalInformation = -1
$inv = [Globalization.CultureInfo]::InvariantCulture

# An effect is a letter for its trigger, :n for an effect other than fade (MsoAnimEffect), x for an exit, @n for the shape; without it the shape has the number of the effect.
function Add-Effect($slide, $token, $number, $index = -1) {
  if ($token -notmatch '^([cwa])(?::(\d+))?(x)?(?:@(\d+))?$') { throw "bad effect $token" }
  $m = $Matches; $shape = if ($m[4]) { [int]$m[4] } else { $number }; $effect = if ($m[2]) { [int]$m[2] } else { 10 }
  $x = $slide.TimeLine.MainSequence.AddEffect($slide.Shapes($shape), $effect, 0, $trigger[$m[1]], $index)
  if ($m[3]) { $x.Exit = -1 }
}

function Edit($effects, $edit) {
  $tokens = $effects -split ' '; $s = $p.Slides.Add($p.Slides.Count + 1, 12)
  for ($i = 0; $i -le $tokens.Count; $i++) { $null = $s.Shapes.AddShape(1, 20 + 100 * $i, 200, 90, 90) }
  try {
    for ($i = 0; $i -lt $tokens.Count; $i++) { Add-Effect $s $tokens[$i] ($i + 1) }
    $s.Name = "before $($s.SlideIndex): $effects"
    $t = $s.Duplicate().Item(1); $t.Name = "after $($s.SlideIndex): $edit"
    $q = $t.TimeLine.MainSequence; $n = $tokens.Count + 1
    foreach ($step in $edit -split ', ') {
      $a = $step -split ' '; $k = [int]$a[1]
      switch ($a[0]) {
        'add' { Add-Effect $t $a[2] $n }
        'insert' { Add-Effect $t $a[2] $n $k }
        'remove' { $q.Item($k).Delete() }
        'move' { $q.Item($k).MoveTo([int]$a[2]) }
        'trigger' { $q.Item($k).Timing.TriggerType = $trigger[$a[2]] }
        'duration' { $q.Item($k).Timing.Duration = [single]::Parse($a[2], $inv) }
        'delay' { $q.Item($k).Timing.TriggerDelayTime = [single]::Parse($a[2], $inv) }
        'repeat' { $q.Item($k).Timing.RepeatCount = [int]$a[2] }
        'repeatfor' { $q.Item($k).Timing.RepeatDuration = [single]::Parse($a[2], $inv) }
        'reverse' { $q.Item($k).Timing.AutoReverse = -1 }
        'rewind' { $q.Item($k).Timing.RewindAtEnd = -1 }
        'restart' { $q.Item($k).Timing.Restart = [int]$a[2] }
        'speed' { $q.Item($k).Timing.Speed = [single]::Parse($a[2], $inv) }
        'accelerate' { $q.Item($k).Timing.Accelerate = [single]::Parse($a[2], $inv) }
        'decelerate' { $q.Item($k).Timing.Decelerate = [single]::Parse($a[2], $inv) }
        'angle' { $q.Item($k).EffectParameters.Amount = [single]::Parse($a[2], $inv) }
        'amount' { $q.Item($k).EffectParameters.Amount = [single]::Parse($a[2], $inv) }
        'size' { $q.Item($k).EffectParameters.Size = [single]::Parse($a[2], $inv) }
        'color' { $q.Item($k).EffectParameters.Color2.RGB = 255 }
        default { throw "bad edit $step" }
      }
    }
    $log.Add("$($s.SlideIndex) $effects | $edit ok")
  } catch { $log.Add("$($s.SlideIndex) $effects | $edit failed: " + $_.Exception.Message) }
}

$six = 'c w a c w a'
foreach ($k in 1..6) { foreach ($to in 'c', 'w', 'a') { Edit $six "trigger $k $to" } }
foreach ($k in 1, 2, 3, 4, 5, 6, 7) { foreach ($to in 'c', 'w', 'a') { Edit $six "insert $k $to" } }
foreach ($k in 1..6) { Edit $six "remove $k" }
Edit 'c' 'remove 1'; Edit 'w a c' 'remove 1'; Edit 'a w c' 'remove 1'; Edit 'c@1 c@1 c@1' 'remove 2'; Edit 'c@1 c@1' 'remove 1, add 0 c@1'
foreach ($m in '1 2', '1 3', '1 4', '1 6', '2 1', '2 4', '2 6', '3 1', '3 2', '3 5', '4 1', '4 2', '4 3', '4 6', '5 1', '5 3', '6 1', '6 2', '6 4') { Edit $six "move $m" }
Edit 'w a c' 'move 3 1'; Edit 'w a c' 'move 1 3'; Edit 'w c' 'trigger 1 c'; Edit 'a c' 'trigger 1 c'
# times: what follows moves with them
Edit 'c a a' 'duration 1 1.5'; Edit 'c a a' 'delay 1 0.7'; Edit 'c w a a' 'delay 2 0.75, duration 2 2, delay 3 0.3'; Edit 'c a' 'repeat 1 3'; Edit 'c a' 'reverse 1'; Edit 'c a' 'repeatfor 1 1.2'
Edit 'c a' 'speed 1 2'; Edit 'c a' 'speed 1 0.5'; Edit 'c:1 a' 'delay 2 0'; Edit 'c:1 a' 'delay 1 0.4'; Edit 'c:62 a' 'delay 1 0.4'; Edit 'c:1x a' 'delay 1 0.4'; Edit 'c a' 'repeat 1 2, reverse 1, delay 1 0.1'
# options of the effect
foreach ($e in '10', '10x', '2', '2x', '48', '39', '21', '61', '59', '75', '80', '76', '54', '149') { Edit "c:$e" 'duration 1 1.333'; Edit "c:$e" 'duration 1 0.75' }
foreach ($o in 'rewind 1', 'restart 1 1', 'restart 1 2', 'restart 1 3', 'accelerate 1 0.3', 'decelerate 1 0.2', 'reverse 1', 'repeat 1 2', 'speed 1 2') { Edit 'c' $o; Edit 'c:61' $o; Edit 'c:2x' $o }
Edit 'c:61' 'angle 1 90'; Edit 'c:59' 'size 1 200'; Edit 'c:62' 'amount 1 0.25'; Edit 'c:54' 'color 1'; Edit 'c:76' 'color 1'; Edit 'c:149' 'accelerate 1 0.1'; Edit 'c:149' 'reverse 1'; Edit 'c:62' 'duration 1 3'; Edit 'c:1' 'duration 1 3'

# kinds of targets: a fade for each
$s = $p.Slides.Add($p.Slides.Count + 1, 2); $s.Name = 'targets'; $s.Shapes(1).TextFrame.TextRange.Text = 'Title'; $s.Shapes(2).TextFrame.TextRange.Text = "One`rTwo"
$r = $s.Shapes.AddShape(1, 10, 10, 50, 50); $r.Name = 'filled with text'; $r.TextFrame.TextRange.Text = 'T'
$s.Shapes.AddShape(1, 70, 10, 50, 50).Name = 'filled'
$r = $s.Shapes.AddShape(1, 130, 10, 50, 50); $r.Name = 'no fill or line'; $r.Fill.Visible = 0; $r.Line.Visible = 0
$r = $s.Shapes.AddShape(1, 190, 10, 50, 50); $r.Name = 'no fill or line with text'; $r.Fill.Visible = 0; $r.Line.Visible = 0; $r.TextFrame.TextRange.Text = 'T'
$r = $s.Shapes.AddShape(1, 190, 10, 50, 50); $r.Name = 'line only with text'; $r.Fill.Visible = 0; $r.TextFrame.TextRange.Text = 'T'
$r = $s.Shapes.AddTextbox(1, 250, 10, 90, 50); $r.Name = 'text box'; $r.TextFrame.TextRange.Text = 'T'
$s.Shapes.AddLine(350, 10, 400, 60).Name = 'connector'
[IO.File]::WriteAllBytes("$out\dot.png", [Convert]::FromBase64String('iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAQAAAC1HAwCAAAAC0lEQVR42mNk+A8AAQUBAScY42YAAAAASUVORK5CYII='))
$s.Shapes.AddPicture("$out\dot.png", 0, -1, 410, 10, 50, 50).Name = 'picture'
$s.Shapes.AddTable(2, 2, 470, 10, 100, 50).Name = 'table'
$null = $s.Shapes.AddShape(1, 600, 10, 20, 20); $s.Shapes($s.Shapes.Count).Name = 'g1'; $null = $s.Shapes.AddShape(1, 640, 10, 20, 20); $s.Shapes($s.Shapes.Count).Name = 'g2'
$s.Shapes.Range(@('g1', 'g2')).Group().Name = 'group'
foreach ($e in 10, 54, 62) { foreach ($i in 1..$s.Shapes.Count) { try { $null = $s.TimeLine.MainSequence.AddEffect($s.Shapes($i), $e, 0, 1) } catch { $log.Add("target $($s.Shapes($i).Name) effect $e refused") } } }

# sequences that a click on a shape starts
function Interactive($edit, $block) {
  $s = $p.Slides.Add($p.Slides.Count + 1, 12); for ($i = 0; $i -lt 5; $i++) { $null = $s.Shapes.AddShape(1, 20 + 100 * $i, 200, 90, 90) }
  $a = $s.TimeLine.InteractiveSequences.Add(); $x = $a.AddEffect($s.Shapes(1), 10, 0, 4); $x.Timing.TriggerShape = $s.Shapes(4)
  $x = $a.AddEffect($s.Shapes(2), 10, 0, 4); $x.Timing.TriggerShape = $s.Shapes(4)
  $s.Name = "before $($s.SlideIndex): interactive"; $t = $s.Duplicate().Item(1); $t.Name = "after $($s.SlideIndex): $edit"
  try { & $block $t; $log.Add("$($s.SlideIndex) interactive | $edit ok") } catch { $log.Add("$($s.SlideIndex) interactive | $edit failed: " + $_.Exception.Message) }
}
Interactive 'remove 1' { param($t) $t.TimeLine.InteractiveSequences(1).Item(1).Delete() }
Interactive 'remove 2' { param($t) $t.TimeLine.InteractiveSequences(1).Item(2).Delete() }
Interactive 'remove 1, remove 1' { param($t) $t.TimeLine.InteractiveSequences(1).Item(1).Delete(); $t.TimeLine.InteractiveSequences(1).Item(1).Delete() }
Interactive 'move 2 1' { param($t) $t.TimeLine.InteractiveSequences(1).Item(2).MoveTo(1) }
Interactive 'trigger 2 w' { param($t) $t.TimeLine.InteractiveSequences(1).Item(2).Timing.TriggerType = 2 }
Interactive 'trigger 1 a' { param($t) $t.TimeLine.InteractiveSequences(1).Item(1).Timing.TriggerType = 3 }
Interactive 'add 0 a' { param($t) $null = $t.TimeLine.InteractiveSequences(1).AddEffect($t.Shapes(3), 10, 0, 3) }
Interactive 'triggershape 1 5' { param($t) $t.TimeLine.InteractiveSequences(1).Item(1).Timing.TriggerShape = $t.Shapes(5) }
Interactive 'tomain 1' { param($t) $t.TimeLine.InteractiveSequences(1).Item(1).Timing.TriggerType = 1 }
$p.SaveAs("$out\animations-edits.pptx", 24); $p.Close()
[IO.File]::WriteAllLines("$out\log.txt", $log)
