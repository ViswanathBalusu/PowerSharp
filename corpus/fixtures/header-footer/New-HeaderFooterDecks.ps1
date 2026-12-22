# Copyright (c) PowerSharp contributors. Licensed under the MIT license.
# Makes the header and footer parity decks with PowerPoint (T07.06.06, TR-DOM-003): one source deck and, from a copy of it, one deck for each
# "Apply to All" scenario. tests/PowerSharp.Conformance/DocumentModel/HeaderFooterParityTests.cs applies the same settings to the source.
# Run through a script that passes a PowerPoint Application and an output folder: & make.ps1 $app $out
# The decks stay out of git (FR-TST-040); add them to the corpus with the manual tag feature:fixture-header-footer.
param($app, $out)

function Save-Deck($p, $name) {
    $p.RemovePersonalInformation = -1
    $p.SaveAs("$out\$name", 24)
    $p.Close()
}

function Set-Items($hf, [bool]$header) {
    $hf.DateAndTime.Visible = -1
    $hf.DateAndTime.UseFormat = 0
    $hf.DateAndTime.Text = 'January 2026'
    $hf.Footer.Visible = -1
    $hf.Footer.Text = 'Parity footer'
    $hf.SlideNumber.Visible = -1
    if ($header) {
        $hf.Header.Visible = -1
        $hf.Header.Text = 'Parity header'
    }
}

# The source: a title slide and two content slides with notes.
$p = $app.Presentations.Add(0)
foreach ($layout in 1, 2, 2) {
    $s = $p.Slides.Add($p.Slides.Count + 1, $layout)
    $s.Shapes.Placeholders.Item(1).TextFrame.TextRange.Text = "Slide $($p.Slides.Count)"
    $s.NotesPage.Shapes.Placeholders.Item(2).TextFrame.TextRange.Text = "Note $($p.Slides.Count)"
}
[void]$p.NotesMaster
[void]$p.HandoutMaster
Save-Deck $p 'header-footer-source.pptx'

# What the dialog's "Apply to All" sets for slides: the master and every slide.
foreach ($scenario in @(@{ Name = 'header-footer-all'; Title = -1 }, @{ Name = 'header-footer-no-title'; Title = 0 })) {
    $p = $app.Presentations.Open("$out\header-footer-source.pptx", 0, 0, 0)
    $p.SlideMaster.HeadersFooters.DisplayOnTitleSlide = $scenario.Title
    Set-Items $p.SlideMaster.HeadersFooters $false
    foreach ($s in $p.Slides) {
        if ($scenario.Title -eq 0 -and $s.Layout -eq 1) { continue }
        Set-Items $s.HeadersFooters $false
    }
    Save-Deck $p "$($scenario.Name).pptx"
}

# The "Notes and Handouts" tab: the notes and handout masters. A window-less PowerPoint exposes no HeadersFooters for a notes page, so the pages are not set.
$p = $app.Presentations.Open("$out\header-footer-source.pptx", 0, 0, 0)
Set-Items $p.NotesMaster.HeadersFooters $true
Set-Items $p.HandoutMaster.HeadersFooters $true
Save-Deck $p 'header-footer-notes.pptx'
