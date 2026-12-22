# Copyright (c) PowerSharp contributors. Licensed under the MIT license.
# Makes the animation decks with PowerPoint (T20.01): one with every effect of the main list, and one with builds, triggers, sounds and media commands. See README.md.
# Run through a script that passes a PowerPoint Application and an output folder: & make.ps1 $app $out
# The decks stay out of git (FR-TST-040); add them to the corpus with the manual tag feature:fixture-animations.
param($app, $out)
if (-not $out -or -not (Test-Path -LiteralPath $out)) { throw 'The output folder is missing.' }
$log = New-Object System.Collections.Generic.List[string]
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
New-Wav "$out\tone-b.wav" 660

# 1. effects
$p = $app.Presentations.Add(0); $p.RemovePersonalInformation = -1
$slide = $null; $n = 0
foreach ($exit in 0,1) {
  foreach ($e in 1..149) {
    if ($exit -and $e -gt 53) { continue }
    if ($n % 12 -eq 0) { $slide = $p.Slides.Add($p.Slides.Count + 1, 12) }
    $sh = $slide.Shapes.AddShape(1, 20 + 75*($n % 12), 200, 60, 60); $sh.TextFrame.TextRange.Text = "$e"
    try { $x = $slide.TimeLine.MainSequence.AddEffect($sh, $e, 0, 1 + ($n % 3)); if ($exit) { $x.Exit = -1 }; $log.Add("anim $e exit $exit slide $($slide.SlideIndex)") } catch { $sh.Delete(); $log.Add("anim $e exit $exit refused") }
    $n++
  }
}
$p.SaveAs("$out\animations-effects.pptx", 24); $p.Close()

# 2. builds, triggers, sounds, media, timing options
$p = $app.Presentations.Add(0); $p.RemovePersonalInformation = -1
function Try-Step($name, $block) { try { & $block; $log.Add("$name ok") } catch { $log.Add("$name failed: " + $_.Exception.Message) } }
$s = $p.Slides.Add(1, 2); $s.Shapes(1).TextFrame.TextRange.Text = 'Builds'; $s.Shapes(2).TextFrame.TextRange.Text = "One`rTwo`rThree"
Try-Step 'paragraph build' { $null = $s.TimeLine.MainSequence.AddEffect($s.Shapes(2), 10, 2, 1) }
Try-Step 'letters' { $x = $s.TimeLine.MainSequence.AddEffect($s.Shapes(1), 10, 0, 3); $x.EffectInformation | Out-Null; $null = $s.TimeLine.MainSequence.ConvertToTextUnitEffect($x, 1) }
$s = $p.Slides.Add(2, 12); $a = $s.Shapes.AddShape(1,50,50,100,100); $b = $s.Shapes.AddShape(9,250,50,100,100)
Try-Step 'trigger' { $null = $s.TimeLine.InteractiveSequences.Add().AddEffect($b, 10, 0, 4); $s.TimeLine.InteractiveSequences(1).Item(1).Timing.TriggerShape = $a }
Try-Step 'timing' { $x = $s.TimeLine.MainSequence.AddEffect($a, 61, 0, 1); $x.Timing.RepeatCount = 2.5; $x.Timing.AutoReverse = -1; $x.Timing.RewindAtEnd = -1; $x.Timing.Accelerate = 0.3; $x.Timing.Decelerate = 0.2; $x.Timing.Duration = 1.2; $x.Timing.TriggerDelayTime = 0.7 }
Try-Step 'repeat until next click' { $x = $s.TimeLine.MainSequence.AddEffect($b, 59, 0, 3); $x.Timing.RepeatCount = -2147483648 }
Try-Step 'after effect' { $x = $s.TimeLine.MainSequence.AddEffect($b, 10, 0, 1); $null = $s.TimeLine.MainSequence.ConvertToAfterEffect($x, 1, 255) }
Try-Step 'sound' { $x = $s.TimeLine.MainSequence.AddEffect($b, 10, 0, 1); $x.EffectInformation.SoundEffect.ImportFromFile("$out\tone-b.wav") }
$s = $p.Slides.Add(3, 12); $m = $null; $c = $s.Shapes.AddShape(1,300,50,100,100)
Try-Step 'media' { $script:m = $s.Shapes.AddMediaObject2("$out\tone-a.wav", 0, -1, 50, 50); $m.AnimationSettings.PlaySettings.PlayOnEntry = -1 }
Try-Step 'bookmark' { $null = $m.MediaFormat.MediaBookmarks.Add(200, 'Here') }
Try-Step 'bookmark trigger' { $null = $s.TimeLine.InteractiveSequences.Add().AddTriggerEffect($c, 10, 5, $m, 'Here') }
Try-Step 'media commands' { foreach ($e in 83,84,85) { $null = $s.TimeLine.MainSequence.AddEffect($m, $e, 0, 1) } }
$p.SaveAs("$out\animations-structures.pptx", 24); $p.Close()
[IO.File]::WriteAllLines("$out\log.txt", $log)
