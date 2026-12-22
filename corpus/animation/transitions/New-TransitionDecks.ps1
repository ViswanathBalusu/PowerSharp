# Copyright (c) PowerSharp contributors. Licensed under the MIT license.
# Makes the transition decks with PowerPoint (T20.02.08): one slide for each effect, the settings, and transitions of a layout and a master. See README.md.
# Run through a script that passes a PowerPoint Application and an output folder: & make.ps1 $app $out
# The decks stay out of git (FR-TST-040); add them to the corpus with the manual tag feature:fixture-transitions.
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

# 1. every entry effect
$p = $app.Presentations.Add(0); $p.RemovePersonalInformation = -1
$codes = @(257,258,513,769,770,1025,1026) + (1281..1288) + 1537 + 1793 + (2049..2056) + 2305,2306 + (2561..2564) + (2817..2820) + 3073,3074 + (3329..3332) + (3844..3975)
foreach ($c in $codes) {
  $s = $p.Slides.Add($p.Slides.Count + 1, 12)
  try {
    $t = $s.SlideShowTransition; $t.EntryEffect = $c
    if ($t.EntryEffect -ne $c) { throw 'not taken' }
    $d0 = $t.Duration; $t.Speed = 1; $d1 = $t.Duration; $t.Speed = 2; $d2 = $t.Duration; $t.Speed = 3; $d3 = $t.Duration
    $t.EntryEffect = $c; $t.Duration = $d0
    $log.Add("effect $c slide $($p.Slides.Count) default $d0 slow $d1 medium $d2 fast $d3")
  } catch { $s.Delete(); $log.Add("effect $c refused") }
}
$p.SaveAs("$out\transitions-all.pptx", 24); $p.Close()

# 2. speeds, durations, advance, sounds
$p = $app.Presentations.Add(0); $p.RemovePersonalInformation = -1
$i = 0
foreach ($sp in 1,2,3) { $i++; $s = $p.Slides.Add($i, 12); $s.SlideShowTransition.EntryEffect = 3844+5; $s.SlideShowTransition.Speed = $sp }
$i++; $s = $p.Slides.Add($i,12); $s.SlideShowTransition.EntryEffect = 3853; $s.SlideShowTransition.Duration = 3.25
$i++; $s = $p.Slides.Add($i,12); $s.SlideShowTransition.EntryEffect = 257; $s.SlideShowTransition.AdvanceOnTime = -1; $s.SlideShowTransition.AdvanceTime = 7.5; $s.SlideShowTransition.AdvanceOnClick = 0
$i++; $s = $p.Slides.Add($i,12); $s.SlideShowTransition.EntryEffect = 3849; $s.SlideShowTransition.SoundEffect.ImportFromFile("$out\tone-a.wav"); $s.SlideShowTransition.LoopSoundUntilNext = -1
$i++; $s = $p.Slides.Add($i,12); $s.SlideShowTransition.EntryEffect = 3863; $s.SlideShowTransition.SoundEffect.ImportFromFile("$out\tone-a.wav")
$i++; $s = $p.Slides.Add($i,12); $s.SlideShowTransition.EntryEffect = 3849; try { $s.SlideShowTransition.SoundEffect.Type = 1 } catch { $log.Add('stop sound: ' + $_.Exception.Message) }
$i++; $s = $p.Slides.Add($i,12); $s.SlideShowTransition.AdvanceOnTime = -1; $s.SlideShowTransition.AdvanceTime = 5
$p.SaveAs("$out\transition-settings.pptx", 24); $p.Close()

# 3. inheritance
$p = $app.Presentations.Add(0); $p.RemovePersonalInformation = -1
$s = $p.Slides.Add(1,12)
try { $s.CustomLayout.SlideShowTransition.EntryEffect = 3853; $log.Add('layout transition set') } catch { $log.Add('layout transition: ' + $_.Exception.Message) }
try { $p.SlideMaster.SlideShowTransition.EntryEffect = 2817; $log.Add('master transition set') } catch { $log.Add('master transition: ' + $_.Exception.Message) }
$s2 = $p.Slides.AddSlide(2, $s.CustomLayout)
$log.Add("slide before $($s.SlideShowTransition.EntryEffect) added after $($s2.SlideShowTransition.EntryEffect)")
$p.SaveAs("$out\transition-master.pptx", 24); $p.Close()

# 4. strips and split
$p = $app.Presentations.Add(0); $p.RemovePersonalInformation = -1
foreach ($c in (2565..2568) + (3585..3588)) { $s = $p.Slides.Add($p.Slides.Count + 1, 12); $s.SlideShowTransition.EntryEffect = $c; $log.Add("effect $c slide $($p.Slides.Count)") }
$p.SaveAs("$out\transitions-more.pptx", 24); $p.Close()
[IO.File]::WriteAllLines("$out\log.txt", $log)
