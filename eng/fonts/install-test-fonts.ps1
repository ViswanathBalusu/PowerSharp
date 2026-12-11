# Copyright (c) PowerSharp contributors. Licensed under the MIT license.

#Requires -Version 5.1
<#
.SYNOPSIS
    Installs the bundled PowerSharp test font set for the current Windows user (FR-TST-023, FR-TST-172).

.DESCRIPTION
    Reads corpus/fonts/test-font-set.json (the seven open-licensed Noto fonts and the OFL text of each) and
    corpus/manifest/public-web.json (the official source URL of each file), then:

      1. Obtains every file. A copy in the corpus store (POWERSHARP_CORPUS_STORE, a directory) is used when its SHA-256
         and size match. Otherwise the file is downloaded over HTTPS from its official URL, checked against the SHA-256
         and size of the set, and written to the store. A file that does not match stops the run before anything is
         installed from it.
      2. Copies the seven fonts into the per-user fonts folder and registers each one under
         HKCU\Software\Microsoft\Windows NT\CurrentVersion\Fonts. No administrator rights are needed: the reference
         runner uses a dedicated low-privilege account (T36.15.02). A font whose copy already matches is left alone.
      3. Verifies the installed set: every bundled font is present with the right SHA-256 and registered. Other fonts
         registered from the same folder are listed; with -Strict they fail the run.

    Windows picks up per-user fonts when a session starts, so start PowerPoint after the first install (or sign the
    account out and in). The script can run again at any time; a second run downloads nothing and changes nothing.

.PARAMETER Store
    The corpus store directory. Defaults to the POWERSHARP_CORPUS_STORE variable. An https store URL is not read here;
    missing files are then downloaded from their official URLs.

.PARAMETER FontDirectory
    The folder the fonts are copied to. Defaults to the per-user fonts folder.

.PARAMETER VerifyOnly
    Checks the installed set without downloading, copying or registering anything.

.PARAMETER SkipRegistration
    Copies and verifies the files but does not write the font registry. Lets the script run on a machine without
    changing its font registration.

.PARAMETER Strict
    Fails the verification when the fonts folder holds a registered font that is not part of the bundle.

.EXAMPLE
    pwsh -File eng/fonts/install-test-fonts.ps1
#>
[CmdletBinding()]
param(
    [string]$Store = $env:POWERSHARP_CORPUS_STORE,
    [string]$FontDirectory = (Join-Path $env:LOCALAPPDATA 'Microsoft\Windows\Fonts'),
    [switch]$VerifyOnly,
    [switch]$SkipRegistration,
    [switch]$Strict
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

if ($env:OS -ne 'Windows_NT') {
    throw 'PSFONT001 this script installs fonts for Windows; Linux containers use eng/fonts/install-test-fonts.sh'
}

$repoRoot = Split-Path -Parent (Split-Path -Parent $PSScriptRoot)
$registryKey = 'HKCU:\Software\Microsoft\Windows NT\CurrentVersion\Fonts'

function Get-BundleFiles {
    # Every file of the set: each font and its license text, with the official URL from the manifest.
    $set = Get-Content -LiteralPath (Join-Path $repoRoot 'corpus/fonts/test-font-set.json') -Raw -Encoding UTF8 | ConvertFrom-Json
    $manifest = Get-Content -LiteralPath (Join-Path $repoRoot 'corpus/manifest/public-web.json') -Raw -Encoding UTF8 | ConvertFrom-Json
    $entries = @{}
    foreach ($entry in $manifest.entries) {
        $entries[$entry.id] = $entry
    }

    foreach ($font in $set.fonts) {
        foreach ($pair in @(@($font, $true), @($font.licenseFile, $false))) {
            $item = $pair[0]
            $isFont = $pair[1]
            $entry = $entries[$item.id]
            if ($null -eq $entry) {
                throw "PSFONT002 $($item.id) is in corpus/fonts/test-font-set.json but not in corpus/manifest/public-web.json"
            }
            if ($entry.sha256.ToLowerInvariant() -ne $item.sha256 -or [long]$entry.size -ne [long]$item.size) {
                throw "PSFONT002 $($item.id): corpus/manifest/public-web.json and corpus/fonts/test-font-set.json disagree on SHA-256 or size"
            }
            if (-not $entry.source.StartsWith('https://', [StringComparison]::Ordinal)) {
                throw "PSFONT002 $($item.id): the official source is not an https URL"
            }
            [pscustomobject]@{
                Id       = [string]$item.id
                Sha256   = [string]$item.sha256
                Size     = [long]$item.size
                Source   = [string]$entry.source
                IsFont   = $isFont
                Font     = $font
            }
        }
    }
}

function Test-BundleFile {
    param([string]$Path, $File)
    if (-not (Test-Path -LiteralPath $Path -PathType Leaf)) {
        return $false
    }
    if ((Get-Item -LiteralPath $Path).Length -ne $File.Size) {
        return $false
    }
    return (Get-FileHash -LiteralPath $Path -Algorithm SHA256).Hash.ToLowerInvariant() -eq $File.Sha256
}

function Get-BundleFileSource {
    # Returns a path with the verified content of a file: the store copy, or a download that is then stored.
    param($File, [string]$StoreDirectory, [string]$TempDirectory)

    $storePath = $null
    if ($StoreDirectory) {
        $storePath = Join-Path (Join-Path $StoreDirectory $File.Sha256.Substring(0, 2)) $File.Sha256
        if (Test-BundleFile -Path $storePath -File $File) {
            Write-Host "  store     $($File.Id)"
            return $storePath
        }
        if (Test-Path -LiteralPath $storePath) {
            Write-Warning "PSFONT003 the store copy of $($File.Id) does not match its SHA-256 or size; it is replaced by a verified download"
        }
    }

    $download = Join-Path $TempDirectory ([guid]::NewGuid().ToString('N'))
    Write-Host "  download  $($File.Id) from $($File.Source)"
    Invoke-WebRequest -Uri $File.Source -OutFile $download -UseBasicParsing
    if (-not (Test-BundleFile -Path $download -File $File)) {
        Remove-Item -LiteralPath $download -Force -ErrorAction SilentlyContinue
        throw "PSFONT004 $($File.Id): the download from $($File.Source) does not match the SHA-256 or size in corpus/fonts/test-font-set.json; nothing was installed from it"
    }

    if (-not $storePath) {
        return $download
    }
    New-Item -ItemType Directory -Force -Path (Split-Path -Parent $storePath) | Out-Null
    Move-Item -LiteralPath $download -Destination $storePath -Force
    return $storePath
}

function Get-RegistryName {
    # The display name Windows uses for a font: family, style and the outline kind.
    param($Font)
    $kind = if ($Font.outlines -eq 'cff') { 'OpenType' } else { 'TrueType' }
    return "$($Font.family) $($Font.style) ($kind)"
}

function Get-RegisteredPath {
    param([string]$Name)
    $item = Get-ItemProperty -LiteralPath $registryKey -ErrorAction SilentlyContinue
    if ($null -eq $item) {
        return $null
    }
    $property = $item.PSObject.Properties[$Name]
    if ($null -eq $property) {
        return $null
    }
    return [string]$property.Value
}

$bundle = @(Get-BundleFiles)
$fonts = @($bundle | Where-Object { $_.IsFont })
$fontFolder = [IO.Path]::GetFullPath($FontDirectory)
$storeDirectory = $null
if ($Store) {
    if (Test-Path -LiteralPath $Store -PathType Container) {
        $storeDirectory = (Resolve-Path -LiteralPath $Store).Path
    }
    else {
        Write-Warning "POWERSHARP_CORPUS_STORE '$Store' is not a directory; the files are downloaded from their official URLs"
    }
}

if (-not $VerifyOnly) {
    $tempDirectory = Join-Path ([IO.Path]::GetTempPath()) ('powersharp-fonts-' + [guid]::NewGuid().ToString('N'))
    New-Item -ItemType Directory -Force -Path $tempDirectory | Out-Null
    try {
        Write-Host "Obtaining $($bundle.Count) files (fonts and license texts)"
        $sources = @{}
        foreach ($file in $bundle) {
            $sources[$file.Id] = Get-BundleFileSource -File $file -StoreDirectory $storeDirectory -TempDirectory $tempDirectory
        }

        New-Item -ItemType Directory -Force -Path $fontFolder | Out-Null
        Write-Host "Installing $($fonts.Count) fonts into $fontFolder"
        foreach ($font in $fonts) {
            $target = Join-Path $fontFolder (Split-Path -Leaf $font.Id)
            if (Test-BundleFile -Path $target -File $font) {
                Write-Host "  kept      $target"
            }
            else {
                Copy-Item -LiteralPath $sources[$font.Id] -Destination $target -Force
                Write-Host "  copied    $target"
            }
            if (-not $SkipRegistration) {
                New-ItemProperty -Path $registryKey -Name (Get-RegistryName -Font $font.Font) -PropertyType String -Value $target -Force | Out-Null
            }
        }
    }
    finally {
        Remove-Item -LiteralPath $tempDirectory -Recurse -Force -ErrorAction SilentlyContinue
    }
}

Write-Host 'Verifying the installed set'
$problems = New-Object System.Collections.Generic.List[string]
$bundledFileNames = @{}
$brokenFonts = 0
foreach ($font in $fonts) {
    $leaf = Split-Path -Leaf $font.Id
    $bundledFileNames[$leaf] = $true
    $target = Join-Path $fontFolder $leaf
    $fontProblemCount = $problems.Count
    if (-not (Test-BundleFile -Path $target -File $font)) {
        $problems.Add("missing or changed: $target")
    }
    if (-not $SkipRegistration) {
        $name = Get-RegistryName -Font $font.Font
        if ((Get-RegisteredPath -Name $name) -ne $target) {
            $problems.Add("not registered as '$name' for $target")
        }
    }
    if ($problems.Count -gt $fontProblemCount) {
        $brokenFonts++
    }
    $shortHash = '-'
    if (Test-Path -LiteralPath $target -PathType Leaf) {
        $shortHash = (Get-FileHash -LiteralPath $target -Algorithm SHA256).Hash.Substring(0, 12).ToLowerInvariant()
    }
    "{0,-22} {1,-8} {2,-9} {3,-40} {4}" -f $font.Font.family, $font.Font.style, $font.Font.outlines, $leaf, $shortHash | Write-Host
}

# Registered fonts from the same folder that are not part of the bundle.
$extras = @()
if (-not $SkipRegistration) {
    $registered = Get-ItemProperty -LiteralPath $registryKey -ErrorAction SilentlyContinue
    if ($null -ne $registered) {
        foreach ($property in $registered.PSObject.Properties) {
            if ($property.Name.StartsWith('PS', [StringComparison]::Ordinal) -or $property.Value -isnot [string]) {
                continue
            }
            $path = [string]$property.Value
            if ($path.StartsWith($fontFolder, [StringComparison]::OrdinalIgnoreCase) -and -not $bundledFileNames.ContainsKey((Split-Path -Leaf $path))) {
                $extras += "$($property.Name) -> $path"
            }
        }
    }
}

Write-Host "Bundled fonts verified: $($fonts.Count - $brokenFonts) of $($fonts.Count) (PowerShell $($PSVersionTable.PSVersion))"
if ($extras.Count -gt 0) {
    $message = "PSFONT005 $($extras.Count) registered font(s) in $fontFolder are not part of the bundle: " + ($extras -join '; ')
    if ($Strict) {
        $problems.Add($message)
    }
    else {
        Write-Warning $message
    }
}
if ($problems.Count -gt 0) {
    throw ('PSFONT006 font verification failed: ' + ($problems -join '; '))
}
