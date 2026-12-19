# Opens password-protected presentations in PowerPoint and reports whether they opened (T32.01.09, T32.02.06).
#
# A script for the PowerPoint wrapper of the reference runner, which gives it a hidden Application object as its first parameter:
#
#   Invoke-PowerPoint.ps1 -ScriptPath open-encrypted-in-powerpoint.ps1 -ArgumentList <jobs.json>, <report.json>
#
# jobs.json is an array of { "file": "<absolute path>", "password": "<password>" }; the passwords are the made-up test values of the corpus manifests and
# of the tests, never real ones. Each presentation is opened read-only and without a window with Presentations.Open("<file>::<password>::"), the
# file-name form that carries the read password, and, when that fails, with ProtectedViewWindows.Open(file, password). report.json gets one object per job:
# file, opened, method, slides, title (the text of the first shape of the first slide) and error. The script never saves, never changes a file and
# never changes an Office setting; it closes what it opened.
param($app, $jobsPath, $reportPath)
$ErrorActionPreference = 'Continue'

$jobs = @(Get-Content -Raw -Encoding UTF8 -LiteralPath $jobsPath | ConvertFrom-Json)
$results = @()
foreach ($job in $jobs) {
    $result = [ordered]@{ file = $job.file; opened = $false; method = ''; slides = 0; title = ''; error = '' }
    $presentation = $null
    $protectedView = $null
    try {
        $presentation = $app.Presentations.Open("$($job.file)::$($job.password)::", -1, 0, 0)
        $result.method = 'Presentations.Open with FileName::password::'
    }
    catch {
        $result.error = "Presentations.Open: $($_.Exception.Message)"
        try {
            $protectedView = $app.ProtectedViewWindows.Open($job.file, $job.password)
            $presentation = $protectedView.Presentation
            $result.method = 'ProtectedViewWindows.Open with ReadPassword'
            $result.error = ''
        }
        catch {
            $result.error += "; ProtectedViewWindows.Open: $($_.Exception.Message)"
        }
    }

    if ($presentation) {
        try {
            $result.slides = [int]$presentation.Slides.Count
            $result.opened = $true
            $result.title = [string]$presentation.Slides.Item(1).Shapes.Item(1).TextFrame.TextRange.Text
        }
        catch {
            if (-not $result.opened) { $result.error = "Reading the presentation: $($_.Exception.Message)" }
        }
        try { if ($protectedView) { $protectedView.Close() } else { $presentation.Close() } } catch { }
    }
    $results += [pscustomobject]$result
}
ConvertTo-Json -InputObject @($results) -Depth 4 | Set-Content -Encoding UTF8 -LiteralPath $reportPath
