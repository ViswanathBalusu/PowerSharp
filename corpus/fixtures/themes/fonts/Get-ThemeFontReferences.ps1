# Records what PowerPoint did with the theme font decks of ThemeFontFixtureTests (T08.12.03): run that test once with
# POWERSHARP_FIXTURES_OUT set to $Decks, then this script through Invoke-PowerPoint.ps1 with that folder and an empty folder for the PDF
# files. It prints, for every deck, the fonts of the PDF export of PowerPoint; expected.json holds them as family names.
param($app, [string]$Decks, [string]$Out)
foreach ($deck in Get-ChildItem "$Decks\*.pptx" | Sort-Object Name) {
    $p = $app.Presentations.Open($deck.FullName, -1, 0, 0)
    $pdf = "$Out\$($deck.BaseName).pdf"
    $p.SaveAs($pdf, 32)  # ppSaveAsPDF
    $p.Close()
    $text = [Text.Encoding]::Latin1.GetString([IO.File]::ReadAllBytes($pdf))
    $fonts = [regex]::Matches($text, '/BaseFont\s*/(?:[A-Z]{6}\+)?([^\s/<>\[\]()]+)') | ForEach-Object { $_.Groups[1].Value } | Sort-Object -Unique
    "$($deck.BaseName): $($fonts -join ', ')"
}
