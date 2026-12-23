# Copyright (c) PowerSharp contributors. Licensed under the MIT license.
# Makes the decks of the reference frames with PowerPoint and exports each as a video (T20.28.01, docs/testing/animation-reference-frames.md).
# Run through a script that passes a PowerPoint Application, an output folder and the deck to make: & make.ps1 $app $out frames-transitions-1
# Decks, videos and frames stay out of git (FR-TST-040).
param($app, $out, [string] $deck)
if (-not $out -or -not (Test-Path -LiteralPath $out)) { throw 'The output folder is missing.' }
$log = New-Object System.Collections.Generic.List[string]
function Get-Rgb($r, $g, $b) { $r + 256 * $g + 65536 * $b }

# The numbers are those of PpEntryEffect, which the object model documents.
$transitions = [ordered]@{
  'frames-transitions-1' = @(258, 513, 769, 770, 1025, 1026) + (1281..1288) + 1537 + 1793 + (2049..2056) + 2305, 2306 + (2561..2568) + (2817..2820)
  'frames-transitions-2' = @(3073, 3074) + (3329..3332) + (3585..3588) + (3844..3872)
  'frames-transitions-3' = 3873..3912
  'frames-transitions-4' = 3913..3975
}

# Twelve boxes on a background; no two boxes of a page have one color, and the pages alternate.
function Set-Tiles($s, [int] $i) {
  $s.FollowMasterBackground = 0; $s.Background.Fill.Solid()
  $s.Background.Fill.ForeColor.RGB = $(if ($i % 2) { Get-Rgb 30 60 160 } else { Get-Rgb 240 170 40 })
  for ($r = 0; $r -lt 3; $r++) { for ($c = 0; $c -lt 4; $c++) {
    $x = $s.Shapes.AddShape(1, 30 + $c * 230, 30 + $r * 170, 200, 140); $x.Line.Visible = 0; $v = 40 + $c * 50; $w = 60 + $r * 70
    $x.Fill.ForeColor.RGB = $(if ($i % 2) { Get-Rgb $v 200 $w } else { Get-Rgb $w $v 200 })
  } }
}

# Effect, exit, direction and spokes of FR-ANI-177; the numbers are those of MsoAnimEffect and MsoAnimDirection.
$presets = @(@('appear', 1), @('fade', 10)) +
  @(1, 2, 3, 4, 6, 7, 8, 9 | ForEach-Object { , @("fly-$_", 2, 0, $_) }) + @(1, 2, 3, 4 | ForEach-Object { , @("wipe-$_", 22, 0, $_) }) + @(19, 20 | ForEach-Object { , @("zoom-$_", 23, 0, $_) }) +
  @(23, 24, 25, 26 | ForEach-Object { , @("split-$_", 16, 0, $_) }) + @(@('ascend', 39), @('descend', 42)) + @(1, 2, 3, 4, 8 | ForEach-Object { , @("wheel-$_", 21, 0, 0, $_) }) +
  @(16, 17 | ForEach-Object { , @("randombars-$_", 14, 0, $_) }) + @(@('disappear', 1, 1), @('fade-out', 10, 1)) + @(1, 2, 3, 4, 6, 7, 8, 9 | ForEach-Object { , @("fly-out-$_", 2, 1, $_) }) +
  @(1, 2, 3, 4 | ForEach-Object { , @("wipe-out-$_", 22, 1, $_) }) + @(19, 20 | ForEach-Object { , @("zoom-out-$_", 23, 1, $_) }) +
  @(@('spin', 61), @('grow', 59), @('transparency', 62), @('pulse', 75), @('teeter', 80), @('color-pulse', 76), @('fill-color', 54)) +
  @(@('line-down', 127), @('line-left', 120), @('line-right', 149), @('line-up', 148), @('arc-down', 122), @('arc-left', 136), @('arc-right', 143), @('arc-up', 129), @('circle', 86),
    @('turn-down', 135), @('turn-right', 121), @('turn-up', 128), @('turn-up-right', 142))

$p = $app.Presentations.Add(0); $p.RemovePersonalInformation = -1; $p.PageSetup.SlideWidth = 960; $p.PageSetup.SlideHeight = 540
try {
  if ($deck -like 'frames-transitions-*') {
    $s = $p.Slides.Add(1, 12); Set-Tiles $s 1; $s.Name = 'first'; $s.SlideShowTransition.AdvanceOnTime = -1; $s.SlideShowTransition.AdvanceTime = 0.4
    foreach ($code in $transitions[$deck]) {
      $n = $p.Slides.Count + 1; $s = $p.Slides.Add($n, 12); $t = $s.SlideShowTransition; try { $t.EntryEffect = $code } catch { }
      if ($t.EntryEffect -ne $code) { $s.Delete(); $log.Add("$code refused"); continue }
      Set-Tiles $s $n; $s.Name = "transition $code"; $t.Duration = 1.2; $t.AdvanceOnTime = -1; $t.AdvanceTime = 0.4
    }
  } else {
    foreach ($e in $presets) {
      $n = $p.Slides.Count + 1; $s = $p.Slides.Add($n, 12); $s.FollowMasterBackground = 0; $s.Background.Fill.Solid(); $s.Background.Fill.ForeColor.RGB = Get-Rgb 250 246 230
      # The square in the corner says where a slide begins.
      $m = $s.Shapes.AddShape(1, 0, 0, 48, 48); $m.Line.Visible = 0; $m.Fill.ForeColor.RGB = $(if ($n % 2) { 0 } else { Get-Rgb 128 128 128 }); $m.Name = 'Marker'
      $x = $s.Shapes.AddShape(1, 270, 150, 420, 240); $x.Name = 'Target'; $x.Fill.ForeColor.RGB = Get-Rgb 40 100 200; $x.Line.ForeColor.RGB = Get-Rgb 200 40 40; $x.Line.Weight = 12
      $x.TextFrame.TextRange.Text = 'MHM'; $x.TextFrame.TextRange.Font.Name = 'Arial'; $x.TextFrame.TextRange.Font.Size = 96; $x.TextFrame.TextRange.Font.Color.RGB = Get-Rgb 255 230 120
      $f = $s.TimeLine.MainSequence.AddEffect($x, $e[1], 0, 3); if ($e[2]) { $f.Exit = -1 }
      if ($e[3]) { $f.EffectParameters.Direction = $e[3] }; if ($e[4]) { $f.EffectParameters.Amount = $e[4] }
      $s.Name = $e[0]
      if ($e[1] -ne 1) { $f.Timing.Duration = 1.2 }
      $s.SlideShowTransition.AdvanceOnTime = -1; $s.SlideShowTransition.AdvanceTime = 1.6
      $log.Add("$($e[0]) type $($f.EffectType) duration $($f.Timing.Duration)")
    }
  }
  $p.SaveAs("$out\$deck.pptx", 24)
  $watch = [Diagnostics.Stopwatch]::StartNew()
  $p.CreateVideo("$out\$deck.mp4", -1, 1, 360, 30, 95)
  do { Start-Sleep -Milliseconds 500; $status = $p.CreateVideoStatus } while ($status -in 1, 2 -and $watch.Elapsed.TotalSeconds -lt 280)
  $log.Add("$deck slides $($p.Slides.Count) video status $status after $([int]$watch.Elapsed.TotalSeconds) s")
} finally { $p.Close(); [IO.File]::WriteAllLines("$out\$deck.log", $log) }