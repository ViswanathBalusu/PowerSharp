# Copyright (c) PowerSharp contributors. Licensed under the MIT license.
# Makes one deck per hyperlink action with PowerPoint (TR-DOM-007): a shape and a text run for each trigger.
# Run through a script that passes a PowerPoint Application and an output folder: & make.ps1 $app $out
# The decks stay out of git (FR-TST-040); add them to the corpus with the manual tag feature:fixture-hyperlink.
param($app, $out)

$actions = [ordered]@{
    'next-slide'   = { param($a) $a.Action = 1 }
    'prev-slide'   = { param($a) $a.Action = 2 }
    'first-slide'  = { param($a) $a.Action = 3 }
    'last-slide'   = { param($a) $a.Action = 4 }
    'last-viewed'  = { param($a) $a.Action = 5 }
    'end-show'     = { param($a) $a.Action = 6 }
    'url'          = { param($a) $a.Action = 7; $a.Hyperlink.Address = 'https://example.com/a?b=1#c'; $a.Hyperlink.ScreenTip = 'Tip' }
    'mail'         = { param($a) $a.Action = 7; $a.Hyperlink.Address = 'mailto:team@example.com?subject=Hi' }
    'slide'        = { param($a) $a.Action = 7; $a.Hyperlink.SubAddress = "$script:targetId,2,Target" }
    'open-file'    = { param($a) $a.Action = 7; $a.Hyperlink.Address = 'notes.txt' }
    'open-pres'    = { param($a) $a.Action = 7; $a.Hyperlink.Address = 'other.pptx' }
    'custom-show'  = { param($a) $a.Action = 10; $a.SlideShowName = 'Short'; $a.ShowAndReturn = -1 }
    'macro'        = { param($a) $a.Run = 'Macro1' }
    'program'      = { param($a) $a.Run = 'notepad.exe'; $a.Action = 9 }
}

foreach ($name in $actions.Keys) {
    $p = $app.Presentations.Add(0)
    $s = $p.Slides.Add(1, 12)
    $target = $p.Slides.Add(2, 12)
    $script:targetId = $target.SlideID
    if ($name -eq 'custom-show') { [void]$p.SlideShowSettings.NamedSlideShows.Add('Short', [int[]]@($target.SlideID)) }
    foreach ($trigger in 1, 2) {
        try {
            $shape = $s.Shapes.AddShape(1, 50 + 250 * ($trigger - 1), 50, 200, 80)
            & $actions[$name] $shape.ActionSettings.Item($trigger)
        }
        catch { "${name}: shape trigger $trigger failed: $($_.Exception.Message)" }
        try {
            $box = $s.Shapes.AddTextbox(1, 50 + 250 * ($trigger - 1), 250, 200, 40)
            $box.TextFrame.TextRange.Text = 'Link text'
            & $actions[$name] $box.TextFrame.TextRange.ActionSettings.Item($trigger)
        }
        catch { "${name}: run trigger $trigger failed: $($_.Exception.Message)" }
    }
    $p.RemovePersonalInformation = -1
    $p.SaveAs("$out\hyperlink-$name.pptx", 24)
    $p.Close()
}
