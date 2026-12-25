# Copyright (c) PowerSharp contributors. Licensed under the MIT license.
#
# The Windows side of powersharp-reference-render (FR-TST-170): one PowerPoint for many files. It reads one JSON object a line from the standard input and answers each with one
# line. WindowsPowerPointSession.cs starts it; it is not meant to be run by hand.
#
#   {"op":"start"}                                        {"processId":1,"version":"16.0","build":"20625","osVersion":"..."}
#   {"op":"open","path":"..."}                            {"slides":3,"slideWidth":960,"readOnly":true}
#   {"op":"export","path":"<folder>","pageKind":"slide","width":1920}   {}
#   {"op":"close"}                                        {}
#   {"op":"end"}                                          {}
#
# An error is {"error":"refused|unsupported|foreign|unavailable","message":"..."}. The script starts its own PowerPoint and refuses to work beside a running one, because COM
# would attach to that. It sets nothing that PowerPoint keeps: AutomationSecurity holds for the process only, so that no macro of a file runs.
Set-StrictMode -Version 2
$ErrorActionPreference = 'Stop'
[Console]::OutputEncoding = New-Object System.Text.UTF8Encoding $false
$app = $null
$deck = $null

function Stop-With([string] $kind, [string] $message) {
    $exception = New-Object System.InvalidOperationException (($message -replace '\s+', ' ').Trim())
    $exception.Data['kind'] = $kind
    throw $exception
}

function Get-Height($deck, [int] $width) {
    [int] [Math]::Round($width * $deck.PageSetup.SlideHeight / $deck.PageSetup.SlideWidth, [MidpointRounding]::AwayFromZero)
}

while ($null -ne ($line = [Console]::In.ReadLine())) {
    $answer = @{}
    $ended = $false
    try {
        $request = $line | ConvertFrom-Json
        switch ($request.op) {
            'start' {
                if (@(Get-Process -Name POWERPNT -ErrorAction SilentlyContinue).Count -gt 0) { Stop-With 'foreign' 'PowerPoint runs already. The tool works only with one that it started.' }
                $app = New-Object -ComObject PowerPoint.Application
                $app.AutomationSecurity = 3 # msoAutomationSecurityForceDisable
                $process = @(Get-Process -Name POWERPNT)
                if ($process.Count -ne 1) { Stop-With 'foreign' 'A second PowerPoint started.' }
                $answer = @{ processId = $process[0].Id; version = [string] $app.Version; build = [string] $app.Build; osVersion = [Environment]::OSVersion.Version.ToString() }
            }
            'open' {
                if ($app.Presentations.Count -ne 0) { Stop-With 'foreign' 'A presentation is open.' }
                # ReadOnly, not Untitled, no window, OpenAndRepair off: a file that PowerPoint would have to repair fails to open.
                try { $deck = $app.Presentations.Open2007($request.path, -1, 0, 0, 0) } catch { Stop-With 'refused' $_.Exception.Message }
                $answer = @{ slides = $deck.Slides.Count; slideWidth = [double] $deck.PageSetup.SlideWidth; readOnly = ($deck.ReadOnly -ne 0) }
            }
            'export' {
                if ($request.pageKind -eq 'slide') {
                    $height = Get-Height $deck $request.width
                    foreach ($slide in $deck.Slides) { $slide.Export((Join-Path $request.path "page$($slide.SlideIndex).png"), 'PNG', $request.width, $height) }
                }
                elseif ($request.pageKind -eq 'notes') {
                    # A notes page has the size of the notes master, not of the slide.
                    $height = [int] [Math]::Round($request.width * $deck.NotesMaster.Height / $deck.NotesMaster.Width, [MidpointRounding]::AwayFromZero)
                    foreach ($slide in $deck.Slides) { $slide.NotesPage.Export((Join-Path $request.path "page$($slide.SlideIndex).png"), 'PNG', $request.width, $height) }
                }
                else { Stop-With 'unsupported' "PowerPoint exports a $($request.pageKind) page only as PDF, not as a picture." }
            }
            'close' {
                if ($null -ne $deck) {
                    $deck.Saved = -1
                    $deck.Close()
                    [void] [Runtime.InteropServices.Marshal]::ReleaseComObject($deck)
                    $deck = $null
                }
            }
            'end' {
                $ended = $true
                if ($null -ne $app) {
                    if ($app.Presentations.Count -eq 0) { $app.Quit() }
                    [void] [Runtime.InteropServices.Marshal]::ReleaseComObject($app)
                    $app = $null
                }
            }
            default { Stop-With 'unavailable' "Unknown operation '$($request.op)'." }
        }
    }
    catch {
        $kind = 'unavailable'
        for ($exception = $_.Exception; $null -ne $exception; $exception = $exception.InnerException) { if ($exception.Data.Contains('kind')) { $kind = $exception.Data['kind'] } }
        if ($kind -eq 'unavailable' -and $null -ne $deck) { $kind = 'refused' }
        $answer = @{ error = $kind; message = (($_.Exception.Message -replace '\s+', ' ').Trim()) }
    }

    [Console]::Out.WriteLine(($answer | ConvertTo-Json -Compress))
    if ($ended) { break }
}
