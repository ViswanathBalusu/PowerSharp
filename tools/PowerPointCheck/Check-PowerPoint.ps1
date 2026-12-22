# Copyright (c) PowerSharp contributors. Licensed under the MIT license.
# Opens every file that PowerPointCheck.cs prepared in PowerPoint and records whether it opened without a repair (TR-PPTX-003, TR-PPTX-009).
# Each file is opened read-only, without a window and with OpenAndRepair off, so a file that PowerPoint would have to repair fails to open.
#
#   $app = New-Object -ComObject PowerPoint.Application
#   ./Check-PowerPoint.ps1 $app <folder of PowerPointCheck> <report.tsv> [-First 0] [-Count 1000]
#
# Exit code 1 when a file failed to open or has another number of slides, or when the damaged control file opened.
param($app, [string] $folder, [string] $report, [int] $First = 0, [int] $Count = [int]::MaxValue)

$rows = @(Get-Content -LiteralPath (Join-Path $folder 'files.tsv') | Select-Object -Skip $First -First $Count)
$problems = 0
$refusedInputs = @{}
foreach ($row in $rows) {
    $name, $kind, $deck, $slides = $row -split "`t"
    $result = 'ok'
    $detail = ''
    try {
        $presentation = $app.Presentations.Open2007((Join-Path $folder $name), -1, 0, 0, 0)
        try {
            if ($presentation.Slides.Count -ne [int] $slides) {
                $result = 'slides'
                $detail = "$($presentation.Slides.Count) of $slides"
            }
        }
        finally {
            $presentation.Close()
        }
    }
    catch {
        $result = 'refused'
        $detail = ($_.Exception.Message -replace '\s+', ' ')
    }

    # A deck that PowerPoint refuses as it is says nothing about the outputs made of it: they are reported and not counted.
    if ($kind -eq 'input' -and $result -ne 'ok') { $refusedInputs[$deck] = $true }
    if ($refusedInputs.ContainsKey($deck)) { $result = "input-$result" }

    $expected = if ($kind -eq 'negative') { $result -eq 'refused' } else { $result -eq 'ok' -or $refusedInputs.ContainsKey($deck) }
    if (-not $expected) { $problems++ }
    Add-Content -LiteralPath $report -Value (($name, $kind, $deck, $result, $detail) -join "`t")
}

"$($rows.Count) files, $problems unexpected results"
if ($problems -gt 0) { exit 1 }