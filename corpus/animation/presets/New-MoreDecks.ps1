# Copyright (c) PowerSharp contributors. Licensed under the MIT license.
# Makes the decks of the motion paths, the options of the emphasis effects and the media commands with PowerPoint (T20.15). See README.md.
# Run through a script that passes a PowerPoint Application, an output folder, the folder of the preset sources and a WAV file that it made: & New-MoreDecks.ps1 $app $out $presets $wav
# The decks stay out of git (FR-TST-040); add them to the corpus with the manual tag feature:fixture-animation-presets.
param($app, $out, $presets, $wav)
if (-not $out -or -not (Test-Path -LiteralPath $out)) { throw 'The output folder is missing.' }
$log = New-Object System.Collections.Generic.List[string]
[xml]$pathSource = Get-Content -Raw -LiteralPath "$presets\path.xml"
[xml]$emphasisSource = Get-Content -Raw -LiteralPath "$presets\emphasis.xml"

# A blank slide of 960 x 540 points with one rectangle that has two paragraphs, and the effect that starts on a click.
function New-EffectSlide($p, $name, $effect, [scriptblock]$change = $null) {
  $s = $p.Slides.Add($p.Slides.Count + 1, 12); $sh = $s.Shapes.AddShape(1, 200, 150, 240, 120); $sh.TextFrame.TextRange.Text = "One`rTwo"
  try {
    $x = $s.TimeLine.MainSequence.AddEffect($sh, $effect, 0, 1)
    if ($change) { & $change $x }
    $s.Name = $name; $log.Add("$name type $($x.EffectType) duration $($x.Timing.Duration)")
  } catch { $log.Add("$name failed: " + $_.Exception.Message); $s.Delete() }
}

function New-Deck($name, $block) {
  $p = $app.Presentations.Add(0); $p.RemovePersonalInformation = -1
  try { & $block $p; $p.SaveAs("$out\$name.pptx", 24); $log.Add("$name $($p.Slides.Count) slides") } finally { $p.Close() }
}

# The motion paths are MsoAnimEffect 86 to 149; their preset numbers are the value minus 85, but for the last two, which are swapped.
New-Deck 'animations-paths-all' { param($p)
  foreach ($n in 86..149) {
    $id = if ($n -eq 148) { 64 } elseif ($n -eq 149) { 63 } else { $n - 85 }
    $name = ($pathSource.presets.preset | Where-Object { $_.id -eq "$id" }).name
    New-EffectSlide $p $name $n
  }
}

# The options of the emphasis effects: every option of MsoAnimDirection for fonts and color changes (35 to 44) that the effect takes, another color and font.
$directions = [ordered]@{ bold = 35; italic = 36; underline = 37; strikethrough = 38; shadow = 39; allcaps = 40; instant = 41; gradual = 42; cycleclockwise = 43; cyclecounterclockwise = 44 }
New-Deck 'animations-emphasis-options' { param($p)
  foreach ($n in 54..82) {
    $id = if ($n -ge 54 -and $n -le 63) { $n - 53 } elseif ($n -in 64, 65, 66) { $n - 50 } elseif ($n -le 77) { $n - 49 } else { $n - 48 }
    $name = ($emphasisSource.presets.preset | Where-Object { $_.id -eq "$id" }).name
    $s = $p.Slides.Add($p.Slides.Count + 1, 12); $sh = $s.Shapes.AddShape(1, 200, 150, 240, 120); $sh.TextFrame.TextRange.Text = 'One'
    $options = @(); $colored = $false; $font = $false
    try {
      $x = $s.TimeLine.MainSequence.AddEffect($sh, $n, 0, 1)
      $default = $null; try { $default = $x.EffectParameters.Direction } catch { }
      $log.Add("$name default direction $default")
      foreach ($k in $directions.Keys) { try { $x.EffectParameters.Direction = $directions[$k]; if ($x.EffectParameters.Direction -eq $directions[$k] -and $directions[$k] -ne $default) { $options += $k } } catch { } }
      try { $x.EffectParameters.Color2.RGB = 255; $colored = $true } catch { }
      try { $x.EffectParameters.FontName = 'Arial'; $font = $true } catch { }
    } catch { $log.Add("$name refused") } finally { $s.Delete() }
    foreach ($k in $options) { New-EffectSlide $p "$name-$k" $n { param($x) $x.EffectParameters.Direction = $directions[$k] } }
    if ($colored) { New-EffectSlide $p "$name-color" $n { param($x) $x.EffectParameters.Color2.RGB = 255 } }
    if ($font) { New-EffectSlide $p "$name-font" $n { param($x) $x.EffectParameters.FontName = 'Arial' } }
  }
}

# The media commands, and what PowerPoint writes for the verbs of an OLE object.
New-Deck 'animations-media-verbs' { param($p)
  $commands = [ordered]@{ mediaPlay = 83; mediaPause = 84; mediaStop = 85 }
  foreach ($k in $commands.Keys) {
    $s = $p.Slides.Add($p.Slides.Count + 1, 12); $m = $s.Shapes.AddMediaObject2($wav, 0, -1, 50, 50)
    try { $null = $s.TimeLine.MainSequence.AddEffect($m, $commands[$k], 0, 1); $s.Name = $k; $log.Add("$k added") } catch { $log.Add("$k failed: " + $_.Exception.Message); $s.Delete() }
  }
  foreach ($verb in 0..2) {
    $s = $p.Slides.Add($p.Slides.Count + 1, 12)
    try {
      $o = $s.Shapes.AddOLEObject(200, 150, 240, 120, 'MSGraph.Chart.8')
      $names = @(); foreach ($v in $o.OLEFormat.ObjectVerbs) { $names += $v }
      $log.Add("verbs: " + ($names -join ', '))
      if ($verb -ge $names.Count) { $s.Delete(); continue }
      $settings = $o.AnimationSettings; $settings.Animate = -1; $settings.PlaySettings.ActionVerb = $names[$verb]; $settings.PlaySettings.PlayOnEntry = -1
      # Animate also gives the object an entrance; the slide keeps the verb alone.
      $sequence = $s.TimeLine.MainSequence; if ($sequence.Count -gt 1) { $sequence.Item(1).Delete() }
      $s.Name = "verb-$verb"; $log.Add("verb-$verb $($names[$verb]) effects $($s.TimeLine.MainSequence.Count)")
    } catch { $log.Add("verb-$verb failed: " + $_.Exception.Message); $s.Delete() }
  }
}
[IO.File]::WriteAllLines("$out\log-more.txt", $log)
