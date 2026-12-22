# Copyright (c) PowerSharp contributors. Licensed under the MIT license.
# Makes legacy and threaded legacy comment decks with PowerPoint (TR-DOM-005). The first legacy comment is placed at 72 pt, 36 pt.
# Run through a script that passes a PowerPoint Application and an output folder: & make.ps1 $app $out
# The decks stay out of git (FR-TST-040); add them to the corpus with the manual tag feature:fixture-comment.
# A retail PowerPoint 2019 writes no modern (p188) comments; those decks need PowerPoint for Microsoft 365.
param($app, $out)

$p = $app.Presentations.Add(0)
$s = $p.Slides.Add(1, 12)
[void]$s.Comments.Add(72, 36, 'PowerSharp team', 'PT', 'At 72 by 36 points')
[void]$s.Comments.Add(300, 200, 'PowerSharp team', 'PT', "Two`rlines")
$p.RemovePersonalInformation = -1
$p.SaveAs("$out\comments-legacy.pptx", 24)
$p.Close()

$p = $app.Presentations.Add(0)
$s = $p.Slides.Add(1, 12)
try {
    $c = $s.Comments.Add2(72, 36, 'PowerSharp team', 'PT', 'Parent', 'None', 'team')
    [void]$c.Replies.Add2(72, 36, 'PowerSharp team', 'PT', 'First reply', 'None', 'team')
    [void]$c.Replies.Add2(72, 36, 'PowerSharp team', 'PT', 'Second reply', 'None', 'team')
    $p.RemovePersonalInformation = -1
    $p.SaveAs("$out\comments-threaded-legacy.pptx", 24)
}
catch { "threaded: $($_.Exception.Message)" }
$p.Close()
