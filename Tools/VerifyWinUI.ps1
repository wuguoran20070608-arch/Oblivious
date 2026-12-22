#requires -Version 7.2
<#
.SYNOPSIS
    Exercise a VerifyApp build using a disposable profile for every WinUI check.
.DESCRIPTION
    Supply an existing, successful integrated test as -Seed. Omit -Seed to run
    the online integrated test first. Explicit replay requires a successful seed.
    Never point -Seed at a personal profile.
    The offline cases use only the Wuhan forecast and secondary weather cache.
    -ReplayWorkflows also exercises both entry points and refresh with recorded
    Wuhan and Shanghai responses from the same QA session.
    -LocationResponses adds the offline R2 location, menu and graphics checks.
    It requires -Seed and a separate directory of recorded public QA forecasts.
#>
[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$Verifier,
    [string]$Seed,
    [switch]$ReplayWorkflows,
    [string]$LocationResponses,
    [string]$Directory = (Join-Path ([IO.Path]::GetTempPath()) ("Oblivious-UI-" + [Guid]::NewGuid().ToString("N")))
)

$ErrorActionPreference = "Stop"
$exe = Get-Item -LiteralPath $Verifier
if (!$IsWindows -or $exe.Name -ne "Oblivious.exe") { throw "Expected a local Windows Oblivious.exe" }
$assembly = [IO.File]::ReadAllBytes((Join-Path $exe.DirectoryName "Oblivious.dll"))
$metadata = [Text.Encoding]::ASCII.GetString($assembly)
if (($ReplayWorkflows -or $PSBoundParameters.ContainsKey('Seed')) -and [string]::IsNullOrWhiteSpace($Seed)) {
    throw 'Offline replay requires a successful -Seed. No online fallback.'
}
foreach ($method in "VerifyAsync", "AuditRecovery", "AuditResponsiveFocus", "AuditLaunch", "TryUseIsolatedWeather") {
    if (!$metadata.Contains($method)) { throw "Use a separate Release publish with -p:VerifyApp=true" }
}
if ($PSBoundParameters.ContainsKey('LocationResponses')) {
    if (!$Seed -or !$LocationResponses) { throw 'Location replay requires both -Seed and -LocationResponses. No online fallback.' }
    if (!$metadata.Contains('AuditLocationLayout') -or !$metadata.Contains('AuditGraphics')) { throw 'Expected an R2 verifier' }
    $locations = foreach ($key in '30.58333_114.26667','30.50257_114.33826','30.55670_114.31098','30.88455_114.37013') {
        $file = Get-Item -LiteralPath (Join-Path $LocationResponses "forecast-v2-$key.json")
        if ($file.PSIsContainer -or !$file.Length -or ($file.Attributes -band [IO.FileAttributes]::ReparsePoint)) {
            throw 'Invalid district QA sample'
        }
        $file.FullName
    }
}
if (Test-Path -LiteralPath $Directory) { throw "Please specify a new output directory" }
$root = (New-Item -ItemType Directory -Path $Directory).FullName
Write-Host "Test results in $root"
$results = [Collections.Generic.List[object]]::new()
$forecast = "forecast-v2-30.58333_114.26667.json"

function Invoke-ObliviousCheck([string]$Suite, [string]$Scale, [switch]$Replay, [switch]$HourlyEntry, [switch]$LocalPlaces) {
    $name = if ($Scale) { "$Suite-$Scale" } else { $Suite }
    if ($Replay) { $name = "replay-$name" }
    if ($HourlyEntry) { $name += "-hourly-entry" }
    $profile = (New-Item -ItemType Directory -Path (Join-Path $root $name)).FullName
    $start = [Diagnostics.ProcessStartInfo]::new($exe.FullName)
    $start.WorkingDirectory = $profile
    $start.UseShellExecute = $false
    $start.CreateNoWindow = $true
    $start.WindowStyle = [Diagnostics.ProcessWindowStyle]::Hidden
    foreach ($key in @($start.Environment.Keys)) {
        if ($key -match "^(OB_|QING_)") { $null = $start.Environment.Remove($key) }
    }
    $start.Environment["QING_TEST"] = $profile
    $start.Environment["OB_SUITES"] = $Suite
    if ($Scale) { $start.Environment["OB_TEXT"] = $Scale }
    if ($Replay) {
        $start.Environment["OB_REPLAY"] = "1"
        if ($HourlyEntry) { $start.ArgumentList.Add("--hourly") }
        $null = [IO.Directory]::CreateDirectory("$profile/Responses/Weather34")
        if ($LocalPlaces) {
            Copy-Item -LiteralPath $locations -Destination "$profile/Responses"
        } else {
            Copy-Item -LiteralPath $sample, $shanghai -Destination "$profile/Responses"
            foreach ($file in $secondary) {
                Copy-Item -LiteralPath $file.FullName -Destination "$profile/Responses/Weather34"
            }
        }
    } elseif ($Suite -ne "integrated") {
        $start.Environment["OB_OFFLINE"] = "1"
        if ($Suite -eq "empty") {
            Copy-Item -LiteralPath $sample -Destination "$profile/fixture.json"
        } else {
            $null = [IO.Directory]::CreateDirectory("$profile/Cache/Weather34")
            Copy-Item -LiteralPath $sample -Destination "$profile/Cache"
            foreach ($file in $secondary) {
                Copy-Item -LiteralPath $file.FullName -Destination "$profile/Cache/Weather34"
            }
        }
    }
    $process = [Diagnostics.Process]::Start($start)
    try {
        if (!$process.WaitForExit(360000)) {
            $process.Kill()
            throw "$name timed out. Check $profile/check.log"
        }
        $last = Get-Content -LiteralPath "$profile/check.log" -Tail 1
        $passed = $process.ExitCode -eq 0 -and $last -match "^PASS\b"
        if ($Replay -and !(Select-String -LiteralPath "$profile/check.log" -Quiet -SimpleMatch 'REPLAY QA provider responses from local files')) {
            $passed = $false
        }
        if (!$Replay -and $Suite -ne 'integrated' -and
            !(Select-String -LiteralPath "$profile/check.log" -Quiet -SimpleMatch 'OFFLINE QA forecast and secondary transports disabled')) {
            $passed = $false
        }
        $results.Add([pscustomobject]@{ Suite = $name; Passed = $passed; Exit = $process.ExitCode; Result = $last })
        $results | Export-Csv -LiteralPath "$root/results.csv" -Encoding utf8
        Write-Host "$name  $last"
        if (!$passed) { throw "Check failed. See $profile/check.log" }
    } finally {
        $process.Dispose()
    }
}

if (!$Seed) {
    Invoke-ObliviousCheck "integrated"
    $Seed = Join-Path $root "integrated"
}
$Seed = (Get-Item -LiteralPath $Seed).FullName
if ((Get-Content -LiteralPath "$Seed/check.log" -Tail 1) -notmatch "^PASS \d+ end-to-end assertions") {
    throw "Expected the output of a successful integrated test"
}
$sample = (Get-Item -LiteralPath "$Seed/Cache/$forecast").FullName
$secondary = @(Get-ChildItem -LiteralPath "$Seed/Cache/Weather34" -File -Filter "*.bin" |
    Where-Object { $_.Name -match "^[0-9A-F]{64}\.bin$" })
if (!$secondary) { throw "Missing secondary cache. Use a fresh integrated test." }
if ($ReplayWorkflows) {
    $shanghai = (Get-Item -LiteralPath "$Seed/Cache/forecast-v2-31.22222_121.45806.json").FullName
    Invoke-ObliviousCheck "integrated" -Replay
    Invoke-ObliviousCheck "integrated" -Replay -HourlyEntry
    Invoke-ObliviousCheck "edge33" -Replay
}
foreach ($suite in "launch", "empty", "responsive-focus", "audit", "place-list", "meters", "area", "display", "recovery") {
    Invoke-ObliviousCheck $suite
}
foreach ($scale in "150", "200", "225", "contrast") {
    Invoke-ObliviousCheck "audit-text" $scale
}

if ($LocationResponses) {
    Invoke-ObliviousCheck 'graphics'
    foreach ($suite in 'locate','locate-close','locate-layout','locate-speed','places','focus-path','panels','sidebar') {
        Invoke-ObliviousCheck $suite -Replay -LocalPlaces
    }
    Invoke-ObliviousCheck 'focus-path' -Replay -LocalPlaces -HourlyEntry
}
