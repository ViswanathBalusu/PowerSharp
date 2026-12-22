# Copyright (c) PowerSharp contributors. Licensed under the MIT license.
# Makes the decks of media playback, of effects on parts of a chart and a diagram, of repeats and of text by paragraph with PowerPoint (T20.06). See README.md.
# The folder holds base-chart.pptx (a deck with a chart of two series and three categories), base-smartart.pptx (a deck with a diagram) and film.mp4 before the run.
# Run through a script that passes a PowerPoint Application and the folder: & make.ps1 $app $out
param($app, $out)
if (-not $out -or -not (Test-Path -LiteralPath $out)) { throw 'The output folder is missing.' }
$log = New-Object System.Collections.Generic.List[string]
function Try-Step($name, $block) { try { & $block; $log.Add("$name ok") } catch { $log.Add("$name failed: " + $_.Exception.Message) } }
$n = 8000; $ms = New-Object IO.MemoryStream; $w = New-Object IO.BinaryWriter $ms
$w.Write([Text.Encoding]::ASCII.GetBytes('RIFF')); $w.Write([int](36+$n)); $w.Write([Text.Encoding]::ASCII.GetBytes('WAVEfmt ')); $w.Write([int]16)
$w.Write([int16]1); $w.Write([int16]1); $w.Write([int]8000); $w.Write([int]8000); $w.Write([int16]1); $w.Write([int16]8)
$w.Write([Text.Encoding]::ASCII.GetBytes('data')); $w.Write([int]$n)
for ($i=0;$i -lt $n;$i++) { $w.Write([byte](128 + [math]::Round(60*[math]::Sin(2*[math]::PI*440*$i/8000)))) }
$w.Flush(); [IO.File]::WriteAllBytes("$out\tone.wav", $ms.ToArray())

# 1. playback: each setting alone, for a sound and for a video, then together
$p = $app.Presentations.Add(0); $p.RemovePersonalInformation = -1
$settings = [ordered]@{
  'inserted' = { }
  'PlayOnEntry off' = { $play.PlayOnEntry = 0 }
  'PlayOnEntry' = { $play.PlayOnEntry = -1 }
  'Loop' = { $play.LoopUntilStopped = -1 }
  'Rewind' = { $play.RewindMovie = -1 }
  'Hide' = { $play.HideWhileNotPlaying = -1 }
  'PlayOnEntry and Loop' = { $play.PlayOnEntry = -1; $play.LoopUntilStopped = -1 }
  'PlayOnEntry and Rewind' = { $play.PlayOnEntry = -1; $play.RewindMovie = -1 }
  'PlayOnEntry and Hide' = { $play.PlayOnEntry = -1; $play.HideWhileNotPlaying = -1 }
  'StopAfterSlides 3' = { $play.PlayOnEntry = -1; $play.StopAfterSlides = 3 }
  'StopAfterSlides 999' = { $play.PlayOnEntry = -1; $play.StopAfterSlides = 999 }
  'Volume 0.25' = { $m.MediaFormat.Volume = 0.25 }
  'Muted' = { $m.MediaFormat.Muted = -1 }
  'effect on click' = { $null = $s.TimeLine.MainSequence.AddEffect($m, 83, 0, 1) }
  'effect with' = { $null = $s.TimeLine.MainSequence.AddEffect($m, 83, 0, 2) }
  'effect after' = { $null = $s.TimeLine.MainSequence.AddEffect($m, 83, 0, 3) }
  'trigger pause' = { $x = $s.TimeLine.InteractiveSequences.Add().AddEffect($m, 84, 0, 4); $x.Timing.TriggerShape = $m }
  'trigger play' = { $x = $s.TimeLine.InteractiveSequences.Add().AddEffect($m, 83, 0, 4); $x.Timing.TriggerShape = $m }
  'everything' = { $play.PlayOnEntry = -1; $play.LoopUntilStopped = -1; $play.RewindMovie = -1; $play.HideWhileNotPlaying = -1; $play.StopAfterSlides = 5; $m.MediaFormat.Volume = 0.75 }
}
foreach ($file in 'tone.wav','film.mp4') {
  foreach ($name in $settings.Keys) {
    $s = $p.Slides.Add($p.Slides.Count + 1, 12); $m = $s.Shapes.AddMediaObject2("$out\$file", 0, -1, 50, 50); $play = $m.AnimationSettings.PlaySettings
    Try-Step "$($s.SlideIndex) $file $name" $settings[$name]
  }
}
$p.SaveAs("$out\animations-playback.pptx", 24)
foreach ($s in $p.Slides) { $m = $s.Shapes(1); $q = $m.AnimationSettings.PlaySettings; $log.Add("read $($s.SlideIndex) entry $($q.PlayOnEntry) loop $($q.LoopUntilStopped) rewind $($q.RewindMovie) hide $($q.HideWhileNotPlaying) stop $($q.StopAfterSlides) volume $($m.MediaFormat.Volume) muted $($m.MediaFormat.Muted)") }
$p.Close()

# 2. builds of a chart and a diagram, one level a slide
foreach ($kind in 'chart','smartart') {
  $p = $app.Presentations.Open("$out\base-$kind.pptx", 0, 0, 0); $p.RemovePersonalInformation = -1
  $levels = if ($kind -eq 'chart') { 7..11 } else { 12..16 }
  $levels = @(0) + $levels
  for ($i = 1; $i -lt $levels.Count; $i++) { $null = $p.Slides(1).Duplicate() }
  for ($i = 0; $i -lt $levels.Count; $i++) {
    $s = $p.Slides($i + 1); $g = $s.Shapes($s.Shapes.Count)
    Try-Step "$kind level $($levels[$i]) slide $($i + 1)" { $null = $s.TimeLine.MainSequence.AddEffect($g, 10, $levels[$i], 1) }
    foreach ($x in $s.TimeLine.MainSequence) { $log.Add("  effect $($x.EffectType) $($x.Shape.Name) build $($x.EffectInformation.BuildByLevelEffect)") }
  }
  $p.SaveAs("$out\animations-$kind.pptx", 24); $p.Close()
}

# 3. repeats without a number
$p = $app.Presentations.Add(0); $p.RemovePersonalInformation = -1
foreach ($count in 1, 2, 9999, 1000000, -1, -2, 0, 2147483647) {
  $s = $p.Slides.Add($p.Slides.Count + 1, 12); $m = $s.Shapes.AddShape(1, 50, 50, 100, 100); $x = $s.TimeLine.MainSequence.AddEffect($m, 61, 0, 1)
  Try-Step "repeat $count" { $x.Timing.RepeatCount = $count }; $log.Add("  is $($x.Timing.RepeatCount) for $($x.Timing.RepeatDuration)")
}
$s = $p.Slides.Add($p.Slides.Count + 1, 12); $m = $s.Shapes.AddShape(1, 50, 50, 100, 100); $x = $s.TimeLine.MainSequence.AddEffect($m, 61, 0, 1)
Try-Step 'repeat duration' { $x.Timing.RepeatDuration = 5 }
$p.SaveAs("$out\animations-repeat.pptx", 24); $p.Close()

# 4. text by paragraph: as built, then after a deletion, two insertions, a new text and an added paragraph
$p = $app.Presentations.Add(0); $p.RemovePersonalInformation = -1
function New-Text { $s = $p.Slides.Add($p.Slides.Count + 1, 12); $m = $s.Shapes.AddTextbox(1, 50, 50, 400, 200); $m.TextFrame.TextRange.Text = "One`rTwo`rThree`rFour"; $null = $s.TimeLine.MainSequence.AddEffect($m, 10, 2, 1); $s }
$null = New-Text
$s = New-Text; $s.Shapes(1).TextFrame.TextRange.Paragraphs(2).Delete()
$s = New-Text; $null = $s.Shapes(1).TextFrame.TextRange.Paragraphs(1).InsertAfter("New`r")
$s = New-Text; $null = $s.Shapes(1).TextFrame.TextRange.InsertBefore("Zero`r")
$s = New-Text; $s.Shapes(1).TextFrame.TextRange.Text = "Only`rTwo now"
$s = New-Text; $null = $s.Shapes(1).TextFrame.TextRange.InsertAfter("`rFive")
$p.SaveAs("$out\animations-paragraphs.pptx", 24); $p.Close()
[IO.File]::WriteAllLines("$out\log-playback.txt", $log)
