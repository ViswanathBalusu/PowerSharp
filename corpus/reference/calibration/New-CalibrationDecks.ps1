# Copyright (c) PowerSharp contributors. Licensed under the MIT license.
#
# Makes the layout calibration deck (T12.25.01, TR-LYT-006) in PowerPoint and exports it to PDF: one slide with one text box per case of
# tools/LayoutCalibration (the "cases" command). The script gets a running PowerPoint application, the case file and an output folder.
# The deck and the PDF are not committed (FR-TST-040): they belong in the corpus store.
param($app, [string]$cases, [string]$out)

$ErrorActionPreference = 'Stop'
$list = Get-Content -Raw -LiteralPath $cases | ConvertFrom-Json
$deck = $app.Presentations.Add(0)
try {
    $deck.PageSetup.SlideWidth = [single]720
    $deck.PageSetup.SlideHeight = [single]540
    $number = 0
    foreach ($case in $list) {
        $number++
        $slide = $deck.Slides.Add($number, 12)   # ppLayoutBlank
        $box = $slide.Shapes.AddTextbox(1, [single]$case.Left, [single]$case.Top, [single]$case.Width, [single]$case.Height)
        $frame = $box.TextFrame2
        $frame.AutoSize = 0
        $frame.WordWrap = -1
        $box.Height = [single]$case.Height
        $frame.VerticalAnchor = @{ top = 1; middle = 3; bottom = 4 }[[string]$case.Anchor]
        $range = $frame.TextRange
        $range.Text = ($case.Paragraphs -join "`r")
        $range.LanguageID = 1033
        $font = $range.Font
        $font.Name = [string]$case.Font
        $font.Size = [single]$case.Size
        $font.Bold = if ($case.Bold) { -1 } else { 0 }
        $font.Kerning = [single]0.01
        if ($case.SmallCaps) { $font.Smallcaps = -1 }
        $format = $range.ParagraphFormat
        $format.Alignment = if ($case.Justify) { 4 } else { 1 }
        $format.LineRuleWithin = if ($case.LineSpacingInPoints) { 0 } else { -1 }
        $format.SpaceWithin = [single]$case.LineSpacing
        $format.LineRuleBefore = if ($case.SpaceBeforeInPoints) { 0 } else { -1 }
        $format.SpaceBefore = [single]$case.SpaceBefore
        $format.SpaceAfter = [single]0
        if ($case.BaselineShift -ne 0) {
            $start = 1
            foreach ($text in $case.Paragraphs) {
                $first = $text.IndexOf(' ') + 1
                $second = $text.IndexOf(' ', $first)
                $range.Characters($start + $first, $second - $first).Font.BaselineOffset = [single]$case.BaselineShift
                $start += $text.Length + 1
            }
        }
    }

    $deck.RemovePersonalInformation = -1
    $deck.SaveAs((Join-Path $out 'calibration.pptx'), 24)
    $deck.SaveAs((Join-Path $out 'calibration.pdf'), 32)
}
finally {
    $deck.Saved = -1
    $deck.Close()
}
