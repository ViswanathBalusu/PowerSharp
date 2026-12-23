# Copyright (c) PowerSharp contributors. Licensed under the MIT license.
# Makes a deck for each class of effects with PowerPoint (T20.10.03, T20.14): a slide for each effect and each of its options, whose name is the name of both. See README.md.
# Run through a script that passes a PowerPoint Application, an output folder and the classes to make: & make.ps1 $app $out entrance,exit,emphasis,paths
# The decks stay out of git (FR-TST-040); add them to the corpus with the manual tag feature:fixture-animation-presets.
param($app, $out, $classes = 'entrance,exit,emphasis,paths')
if (-not $out -or -not (Test-Path -LiteralPath $out)) { throw 'The output folder is missing.' }
$log = New-Object System.Collections.Generic.List[string]

# The numbers are those of MsoAnimEffect and MsoAnimDirection, which the object model documents.
$effects = [ordered]@{
  appear = 1; fly = 2; blinds = 3; box = 4; checkerboard = 5; circle = 6; crawl = 7; diamond = 8; dissolve = 9; fade = 10; flashonce = 11; peek = 12; plus = 13; randombars = 14; spiral = 15; split = 16
  stretch = 17; strips = 18; swivel = 19; wedge = 20; wheel = 21; wipe = 22; zoom = 23; randomeffects = 24; boomerang = 25; bounce = 26; colorreveal = 27; credits = 28; easein = 29; float = 30
  growandturn = 31; lightspeed = 32; pinwheel = 33; riseup = 34; swish = 35; thinline = 36; unfold = 37; whip = 38; ascend = 39; centerrevolve = 40; fadedswivel = 41; descend = 42; sling = 43
  spinner = 44; stretchy = 45; zip = 46; arcup = 47; fadedzoom = 48; glide = 49; expand = 50; flip = 51; shimmer = 52; fold = 53
}
$directions = [ordered]@{
  top = 1; right = 2; bottom = 3; left = 4; topleft = 6; topright = 7; bottomright = 8; bottomleft = 9; horizontal = 16; vertical = 17; across = 18; in = 19; out = 20; clockwise = 21; counterclockwise = 22
  horizontalin = 23; horizontalout = 24; verticalin = 25; verticalout = 26; slightly = 27; center = 28; inslightly = 29; incenter = 30; inbottom = 31; outslightly = 32; outcenter = 33; outbottom = 34
}
# These emphasis effects have a slide each, with the default options: the object model refuses a direction for the changes of a color.
$emphasis = [ordered]@{
  changefillcolor = 54; changefont = 55; changefontcolor = 56; changefontsize = 57; changefontstyle = 58; growshrink = 59; changelinecolor = 60; spin = 61; transparency = 62; boldflash = 63; blast = 64; boldreveal = 65
  brushoncolor = 66; brushonunderline = 67; colorblend = 68; colorwave = 69; complementarycolor = 70; complementarycolor2 = 71; contrastingcolor = 72; darken = 73; desaturate = 74; flashbulb = 75; flicker = 76
  growwithcolor = 77; lighten = 78; styleemphasis = 79; teeter = 80; verticalgrow = 81; wave = 82
}
$paths = [ordered]@{ down = 127; left = 120; right = 149; up = 148; arcdown = 122; arcleft = 136; arcright = 143; arcup = 129; circle = 86; turndown = 135; turnright = 121; turnup = 128; turnupright = 142 }

# A blank slide of 960 x 540 points with one rectangle that has two paragraphs, and the effect that starts on a click.
function New-EffectSlide($p, $name, $effect, $exit = 0, $direction = $null, $spokes = $null, $path = $null, $width = 240, $height = 120) {
  $s = $p.Slides.Add($p.Slides.Count + 1, 12); $sh = $s.Shapes.AddShape(1, 200, 150, $width, $height); $sh.TextFrame.TextRange.Text = "One`rTwo"
  try {
    $x = $s.TimeLine.MainSequence.AddEffect($sh, $effect, 0, 1)
    if ($exit) { $x.Exit = -1 }
    if ($null -ne $direction) { $x.EffectParameters.Direction = $direction }
    if ($null -ne $spokes) { $x.EffectParameters.Amount = $spokes }
    if ($null -ne $path) { $x.Behaviors(1).MotionEffect.Path = $path }
    $s.Name = $name; $log.Add("$name type $($x.EffectType) duration $($x.Timing.Duration)")
  } catch { $log.Add("$name failed: " + $_.Exception.Message); $s.Delete() }
}

# The options of an effect: every direction that it takes, and keeps.
function Get-Directions($p, $effect, $exit) {
  $s = $p.Slides.Add($p.Slides.Count + 1, 12); $sh = $s.Shapes.AddShape(1, 200, 150, 240, 120)
  try {
    $x = $s.TimeLine.MainSequence.AddEffect($sh, $effect, 0, 1); if ($exit) { $x.Exit = -1 }
    try { $log.Add("effect $effect exit $exit default direction $($x.EffectParameters.Direction)") } catch { }
    # The shapes of Box, Circle, Diamond and Plus go in or out; the object model takes every direction for them.
    $keys = if ($effect -in 4, 6, 8, 13) { 'in', 'out' } else { $directions.Keys }
    foreach ($k in $keys) { try { $x.EffectParameters.Direction = $directions[$k]; if ($x.EffectParameters.Direction -eq $directions[$k]) { $k } } catch { } }
  } catch { $log.Add("effect $effect exit $exit refused") } finally { $s.Delete() }
}

function New-Deck($class, $block) {
  $p = $app.Presentations.Add(0); $p.RemovePersonalInformation = -1
  try { & $block $p; $p.SaveAs("$out\animations-$class.pptx", 24); $log.Add("animations-$class $($p.Slides.Count) slides") } finally { $p.Close() }
}

foreach ($class in $classes -split ',') {
  switch ($class) {
    { $_ -in 'entrance', 'exit' } {
      $exit = [int]($class -eq 'exit')
      New-Deck $class { param($p)
        foreach ($e in $effects.Keys) {
          if ($e -eq 'wheel') { foreach ($n in 1, 2, 3, 4, 8) { New-EffectSlide $p "wheel-$n" 21 $exit $null $n }; continue }
          $options = @(Get-Directions $p $effects[$e] $exit)
          if ($options.Count -eq 0) { New-EffectSlide $p $e $effects[$e] $exit }
          foreach ($k in $options) { New-EffectSlide $p "$e-$k" $effects[$e] $exit $directions[$k] }
        }
      }
    }
    'emphasis' { New-Deck $class { param($p) foreach ($k in $emphasis.Keys) { New-EffectSlide $p $k $emphasis[$k] } } }
    'paths' {
      New-Deck $class { param($p)
        foreach ($k in $paths.Keys) { New-EffectSlide $p $k $paths[$k] }
        foreach ($k in 'right', 'arcdown', 'circle', 'turndown') { New-EffectSlide $p "$k-large" $paths[$k] 0 $null $null $null 480 240 }
        New-EffectSlide $p 'custom' 149 0 $null $null 'M 0 0 L 0.1 0.2 L 0.3 0.1 E'
      }
    }
  }
}
[IO.File]::WriteAllLines("$out\log-$($classes -replace ',', '-').txt", $log)
