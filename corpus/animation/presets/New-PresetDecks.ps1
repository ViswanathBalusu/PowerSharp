# Copyright (c) PowerSharp contributors. Licensed under the MIT license.
# Makes one deck for each effect of the preset catalog, and each of its options, with PowerPoint (T20.10.03). See README.md.
# Run through a script that passes a PowerPoint Application and an output folder: & make.ps1 $app $out
# The decks stay out of git (FR-TST-040); add them to the corpus with the manual tag feature:fixture-animation-presets.
param($app, $out)
if (-not $out -or -not (Test-Path -LiteralPath $out)) { throw 'The output folder is missing.' }
$log = New-Object System.Collections.Generic.List[string]

# A blank slide of 960 x 540 points with one rectangle that has two paragraphs, and the effect that starts on a click.
# $effect and $direction are numbers of MsoAnimEffect and MsoAnimDirection, which the object model documents.
function New-Deck($name, $effect, $exit = 0, $direction = $null, $spokes = $null, $path = $null, $width = 240, $height = 120) {
  $p = $app.Presentations.Add(0); $p.RemovePersonalInformation = -1
  try {
    $s = $p.Slides.Add(1, 12); $sh = $s.Shapes.AddShape(1, 200, 150, $width, $height); $sh.TextFrame.TextRange.Text = "One`rTwo"
    $x = $s.TimeLine.MainSequence.AddEffect($sh, $effect, 0, 1)
    if ($exit) { $x.Exit = -1 }
    if ($null -ne $direction) { $x.EffectParameters.Direction = $direction; if ($x.EffectParameters.Direction -ne $direction) { $log.Add("$name direction $direction became $($x.EffectParameters.Direction)") } }
    if ($null -ne $spokes) { $x.EffectParameters.Amount = $spokes }
    if ($null -ne $path) { $x.Behaviors(1).MotionEffect.Path = $path }
    $p.SaveAs("$out\$name.pptx", 24); $log.Add("$name type $($x.EffectType) duration $($x.Timing.Duration)")
  } catch { $log.Add("$name failed: " + $_.Exception.Message) } finally { $p.Close() }
}

$corners = [ordered]@{ top = 1; right = 2; bottom = 3; left = 4; topleft = 6; topright = 7; bottomright = 8; bottomleft = 9 }
foreach ($exit in 0, 1) {
  $c = ('entr', 'exit')[$exit]
  New-Deck "$c-appear" 1 $exit
  New-Deck "$c-fade" 10 $exit
  foreach ($k in $corners.Keys) { New-Deck "$c-fly-$k" 2 $exit $corners[$k] }
  foreach ($k in 'top', 'right', 'bottom', 'left') { New-Deck "$c-wipe-$k" 22 $exit $corners[$k] }
  $zoom = if ($exit) { [ordered]@{ out = 20; in = 19; inslightly = 29; inbottom = 31; outslightly = 32; outcenter = 33 } } else { [ordered]@{ in = 19; out = 20; inslightly = 29; incenter = 30; outslightly = 32; outbottom = 34 } }
  foreach ($k in $zoom.Keys) { New-Deck "$c-zoom-$k" 23 $exit $zoom[$k] }
  if ($exit) { New-Deck 'exit-fadedzoom-out' 48 1 20; New-Deck 'exit-fadedzoom-outcenter' 48 1 33 } else { New-Deck 'entr-fadedzoom-in' 48 0 19; New-Deck 'entr-fadedzoom-incenter' 48 0 30 }
}
New-Deck 'entr-split-horizontalin' 16 0 23; New-Deck 'entr-split-horizontalout' 16 0 24; New-Deck 'entr-split-verticalin' 16 0 25; New-Deck 'entr-split-verticalout' 16 0 26
New-Deck 'entr-ascend' 39; New-Deck 'entr-descend' 42
foreach ($n in 1, 2, 3, 4, 8) { New-Deck "entr-wheel-$n" 21 0 $null $n }
New-Deck 'entr-randombars-horizontal' 14 0 16; New-Deck 'entr-randombars-vertical' 14 0 17

New-Deck 'emph-spin' 61; New-Deck 'emph-growshrink' 59; New-Deck 'emph-transparency' 62; New-Deck 'emph-flashbulb' 75; New-Deck 'emph-teeter' 80; New-Deck 'emph-flicker' 76
# The object model refuses a direction for this effect, so that only its default option (gradual) is made.
New-Deck 'emph-changefillcolor' 54

$paths = [ordered]@{ down = 127; left = 120; right = 149; up = 148; arcdown = 122; arcleft = 136; arcright = 143; arcup = 129; circle = 86; turndown = 135; turnright = 121; turnup = 128; turnupright = 142 }
foreach ($k in $paths.Keys) { New-Deck "path-$k" $paths[$k] }
foreach ($k in 'right', 'arcdown', 'circle', 'turndown') { New-Deck "path-$k-large" $paths[$k] 0 $null $null $null 480 240 }
New-Deck 'path-custom' 149 0 $null $null 'M 0 0 L 0.1 0.2 L 0.3 0.1 E'
[IO.File]::WriteAllLines("$out\log.txt", $log)
