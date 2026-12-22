# Opens signed presentations in PowerPoint and records what its object model reports about each signature (T32.06.07, FR-SEC-148, TR-SEC-004).
#
# A script for the PowerPoint wrapper of the reference runner, which gives it a hidden Application object as its first parameter:
#
#   Invoke-PowerPoint.ps1 -ScriptPath verify-signature-in-powerpoint.ps1 -ArgumentList <folder of .pptx>, <report.json>
#
# Each presentation is opened read-only and without a window. report.json gets one object per file: file, opened, count, error and signatures, each
# with the members of the Office Signature object that could be read (a member that fails holds "error: ..."). The script never saves, never signs,
# never changes a file, a certificate store or an Office setting; it closes what it opened.
param($app, $folder, $reportPath)
$ErrorActionPreference = 'Continue'

function Read-Member($block) {
    try { return [string](& $block) } catch { return "error: $($_.Exception.Message)" }
}

$results = @()
foreach ($file in Get-ChildItem -LiteralPath $folder -Filter *.pptx | Sort-Object Name) {
    $result = [ordered]@{ file = $file.Name; opened = $false; count = -1; signatures = @(); error = '' }
    $presentation = $null
    try {
        $presentation = $app.Presentations.Open($file.FullName, -1, 0, 0)
        $result.opened = $true
        $set = $presentation.Signatures
        $result.count = [int]$set.Count
        for ($i = 1; $i -le $result.count; $i++) {
            $s = $set.Item($i)
            $result.signatures += [pscustomobject][ordered]@{
                signer               = Read-Member { $s.Signer }
                issuer               = Read-Member { $s.Issuer }
                signDate             = Read-Member { $s.SignDate.ToUniversalTime().ToString('s', [cultureinfo]::InvariantCulture) }
                isSigned             = Read-Member { $s.IsSigned }
                isValid              = Read-Member { $s.IsValid }
                isCertificateExpired = Read-Member { $s.IsCertificateExpired }
                isCertificateRevoked = Read-Member { $s.IsCertificateRevoked }
                detailsIsValid       = Read-Member { $s.Details.IsValid }
                contentResults       = Read-Member { $s.Details.ContentVerificationResults }
                certificateResults   = Read-Member { $s.Details.CertificateVerificationResults }
            }
        }
    }
    catch {
        $result.error = $_.Exception.Message
    }
    finally {
        if ($presentation) { try { $presentation.Close() } catch { } }
    }

    $results += [pscustomobject]$result
}

ConvertTo-Json -InputObject @($results) -Depth 5 | Set-Content -Encoding UTF8 -LiteralPath $reportPath
