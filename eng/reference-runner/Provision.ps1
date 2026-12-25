# Copyright (c) PowerSharp contributors. Licensed under the MIT license.

#Requires -Version 5.1
<#
.SYNOPSIS
    Prepares and verifies the Windows reference runner, the computer on which PowerPoint makes the truth baselines (T36.15.02, FR-TST-172, FR-TST-504).

.DESCRIPTION
    Three steps, because two accounts are involved. Office is installed and activated before by the person who holds the license; the script does neither.

      Account   As administrator: creates the local account of the runner, without administrator rights. The person types its password at the prompt.
      Profile   As the account of the runner: installs the bundled test fonts (eng/fonts/install-test-fonts.ps1), writes the settings profile of PowerPoint for this account, and
                registers the GitHub runner when -RunnerFolder is given. The registration token is read from a prompt and is not written anywhere.
      Verify    As the account of the runner: checks everything and prints the record for the pull request: Windows, PowerPoint, fonts, add-ins, settings and the image version.
                Exit code 1 when something differs. The nightly job runs it before PowerPoint starts.

    The settings profile (spec 36 section 6.9, step 1) holds for the account of the runner only:
      - no start screen, so that no template gallery waits for a click;
      - no hardware graphics acceleration, so that the pictures do not depend on the graphics card;
      - macros disabled without notification; nothing is allowed that is not allowed by default;
      - add-ins of the account do not load.

.PARAMETER Step
    Account, Profile or Verify.

.PARAMETER ImageVersion
    The version of the runner image, for example 2026.12-1. Profile records it, Verify prints it, and the baselines name it (FR-TST-171).

.PARAMETER AccountName
    The name of the local account.

.PARAMETER RunnerFolder
    The folder of an unpacked GitHub Actions runner, to register it. The person downloads it and checks its hash as GitHub's page for new runners says.

.PARAMETER RepositoryUrl
    The repository that the runner is registered for.

.EXAMPLE
    powershell -File eng/reference-runner/Provision.ps1 -Step Verify
#>
[CmdletBinding(SupportsShouldProcess)]
param(
    [Parameter(Mandatory)] [ValidateSet('Account', 'Profile', 'Verify')] [string]$Step,
    [string]$ImageVersion,
    [ValidatePattern('^[A-Za-z0-9_-]{1,20}$')] [string]$AccountName = 'powersharp-ref',
    [string]$RunnerFolder,
    [string]$RepositoryUrl
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

if ($env:OS -ne 'Windows_NT') {
    throw 'PSREF001 the reference runner is a Windows computer (FR-TST-170)'
}

$repoRoot = Split-Path -Parent (Split-Path -Parent $PSScriptRoot)
$fontScript = Join-Path $repoRoot 'eng\fonts\install-test-fonts.ps1'
$office = 'HKCU:\Software\Microsoft\Office\16.0'
$imageFile = Join-Path $env:LOCALAPPDATA 'PowerSharp\reference-runner.json'

# Path, name, value: the settings profile. All are of the current account.
$settings = @(
    @("$office\PowerPoint\Options", 'DisableBootToOfficeStart', 1),
    @("$office\Common\Graphics", 'DisableHardwareAcceleration', 1),
    @("$office\PowerPoint\Security", 'VBAWarnings', 4)
)

function Test-Administrator {
    $principal = New-Object Security.Principal.WindowsPrincipal ([Security.Principal.WindowsIdentity]::GetCurrent())
    return $principal.IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)
}

function Get-Setting([string]$Path, [string]$Name) {
    $item = Get-ItemProperty -LiteralPath $Path -Name $Name -ErrorAction SilentlyContinue
    if ($null -eq $item) { return $null }
    return $item.$Name
}

function Get-AddIns {
    # Every add-in that PowerPoint would load at its start: COM add-ins with LoadBehavior bit 0 or 1, and registered PowerPoint add-ins with AutoLoad.
    foreach ($hive in 'HKCU:\Software', 'HKLM:\Software', 'HKLM:\Software\WOW6432Node') {
        foreach ($key in @(Get-ChildItem -LiteralPath "$hive\Microsoft\Office\PowerPoint\Addins" -ErrorAction SilentlyContinue)) {
            $load = Get-Setting $key.PSPath 'LoadBehavior'
            if ($null -ne $load -and ($load -band 3) -ne 0) {
                [pscustomobject]@{ Name = $key.PSChildName; Path = $key.PSPath; Value = 'LoadBehavior'; OfAccount = $hive -eq 'HKCU:\Software' }
            }
        }
    }
    foreach ($key in @(Get-ChildItem -LiteralPath "$office\PowerPoint\AddIns" -ErrorAction SilentlyContinue)) {
        if ((Get-Setting $key.PSPath 'AutoLoad')) {
            [pscustomobject]@{ Name = $key.PSChildName; Path = $key.PSPath; Value = 'AutoLoad'; OfAccount = $true }
        }
    }
}

function Get-PowerPointVersion {
    $path = (Get-ItemProperty -LiteralPath 'HKLM:\Software\Microsoft\Windows\CurrentVersion\App Paths\powerpnt.exe' -ErrorAction SilentlyContinue).'(default)'
    if (-not $path -or -not (Test-Path -LiteralPath $path.Trim('"'))) { return $null }
    return (Get-Item -LiteralPath $path.Trim('"')).VersionInfo.FileVersion
}

function Invoke-Account {
    if (-not (Test-Administrator)) { throw 'PSREF002 the step Account needs an administrator' }
    if (Get-LocalUser -Name $AccountName -ErrorAction SilentlyContinue) {
        Write-Host "The account $AccountName exists."
    }
    elseif ($PSCmdlet.ShouldProcess($AccountName, 'Create a local account without administrator rights')) {
        $secret = Read-Host -AsSecureString "Password for the new account $AccountName"
        New-LocalUser -Name $AccountName -Password $secret -Description 'PowerSharp reference renders (FR-TST-504)' | Out-Null
        # The group by its SID, because its name is translated.
        Add-LocalGroupMember -SID 'S-1-5-32-545' -Member $AccountName
    }
    Write-Host "Sign in as $AccountName and run the step Profile."
}

function Invoke-Profile {
    if (Test-Administrator) { throw 'PSREF003 run the step Profile as the account of the runner, which has no administrator rights (FR-TST-504)' }
    if (-not $ImageVersion) { throw 'PSREF004 give -ImageVersion' }
    if (Get-Process -Name POWERPNT -ErrorAction SilentlyContinue) { throw 'PSREF005 close PowerPoint first: it writes its settings when it ends' }

    & $fontScript -Strict

    foreach ($setting in $settings) {
        if ($PSCmdlet.ShouldProcess("$($setting[0])\$($setting[1])", "Set $($setting[2])")) {
            if (-not (Test-Path -LiteralPath $setting[0])) { New-Item -Path $setting[0] -Force | Out-Null }
            Set-ItemProperty -LiteralPath $setting[0] -Name $setting[1] -Value $setting[2] -Type DWord
        }
    }
    foreach ($addIn in @(Get-AddIns | Where-Object OfAccount)) {
        if ($PSCmdlet.ShouldProcess($addIn.Name, 'Do not load the add-in for this account')) {
            Set-ItemProperty -LiteralPath $addIn.Path -Name $addIn.Value -Value 0 -Type DWord
        }
    }

    if ($PSCmdlet.ShouldProcess($imageFile, "Record the image version $ImageVersion")) {
        New-Item -ItemType Directory -Path (Split-Path -Parent $imageFile) -Force | Out-Null
        @{ imageVersion = $ImageVersion } | ConvertTo-Json | Set-Content -LiteralPath $imageFile -Encoding UTF8
    }

    if ($RunnerFolder) {
        if (-not $RepositoryUrl) { throw 'PSREF006 give -RepositoryUrl with -RunnerFolder' }
        $config = Join-Path $RunnerFolder 'config.cmd'
        if (-not (Test-Path -LiteralPath $config)) { throw "PSREF006 $config does not exist" }
        if ($PSCmdlet.ShouldProcess($RepositoryUrl, 'Register the runner')) {
            # config.cmd asks for the token itself, so it is in no variable, no history and no log. PowerPoint needs a desktop: the runner is started by hand or at sign-in, not as
            # a service.
            & $config --url $RepositoryUrl --labels powerpoint --name "$env:COMPUTERNAME-powerpoint"
            if ($LASTEXITCODE -ne 0) { throw "PSREF006 config.cmd ended with $LASTEXITCODE" }
        }
    }

    Write-Host 'Sign out and in once, so that PowerPoint sees the fonts. Then run the step Verify.'
}

function Invoke-Verify {
    $problems = New-Object System.Collections.Generic.List[string]
    if (Test-Administrator) { $problems.Add('the account has administrator rights (FR-TST-504)') }

    $powerPoint = Get-PowerPointVersion
    if (-not $powerPoint) { $problems.Add('PowerPoint is not installed') }

    $image = $null
    if (Test-Path -LiteralPath $imageFile) { $image = (Get-Content -LiteralPath $imageFile -Raw | ConvertFrom-Json).imageVersion }
    if (-not $image) { $problems.Add('no image version is recorded; run the step Profile') }

    foreach ($setting in $settings) {
        $value = Get-Setting $setting[0] $setting[1]
        if ($value -ne $setting[2]) { $problems.Add("$($setting[0])\$($setting[1]) is '$value', not $($setting[2])") }
    }
    $addIns = @(Get-AddIns)
    foreach ($addIn in $addIns) { $problems.Add("PowerPoint loads the add-in $($addIn.Name)") }

    try { & $fontScript -VerifyOnly -Strict }
    catch { $problems.Add("fonts: $($_.Exception.Message)") }

    $windows = Get-ItemProperty -LiteralPath 'HKLM:\Software\Microsoft\Windows NT\CurrentVersion'
    Add-Type -AssemblyName System.Drawing
    $families = (New-Object System.Drawing.Text.InstalledFontCollection).Families | ForEach-Object { $_.Name }

    Write-Output "Image version:    $image"
    Write-Output "Windows:          $($windows.DisplayVersion) build $($windows.CurrentBuildNumber).$($windows.UBR)"
    Write-Output "PowerPoint:       $powerPoint"
    Write-Output "Culture:          $((Get-Culture).Name), display language $((Get-UICulture).Name)"
    Write-Output "Add-ins:          $($addIns.Count)"
    Write-Output "Font families:    $(@($families).Count)"
    $families | ForEach-Object { Write-Output "  $_" }
    if ($problems.Count -gt 0) {
        $problems | ForEach-Object { Write-Output "PROBLEM: $_" }
        exit 1
    }
    Write-Output 'The runner is ready.'
}

switch ($Step) {
    'Account' { Invoke-Account }
    'Profile' { Invoke-Profile }
    'Verify' { Invoke-Verify }
}
