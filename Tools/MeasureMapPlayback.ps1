#requires -Version 7.2
<#
.SYNOPSIS
    Record a 30-minute Win2D map run on Windows. Pass -Live for public weather
    fixtures or -Seed with a successful isolated integrated verification directory.
    Seed runs use local cache only and verify the copied feed samples after playback.
    A missing GPU counter is a gap, never zero usage.
#>
[CmdletBinding(DefaultParameterSetName='Local')]
param(
    [Parameter(Mandatory)][string]$Verifier,
    [Parameter(Mandatory)][string]$Directory,
    [Parameter(Mandatory,ParameterSetName='Local')][string]$Seed,
    [Parameter(Mandatory,ParameterSetName='Network')][switch]$Live
)
$ErrorActionPreference='Stop'
$exe=Get-Item -LiteralPath $Verifier
$dll=Join-Path $exe.DirectoryName 'Oblivious.dll'
$metadata=[Text.Encoding]::ASCII.GetString([IO.File]::ReadAllBytes($dll))
if (!$Live -and !$metadata.Contains('TryUseIsolatedWeather')) {
    throw 'Offline playback requires an updated VerifyApp build with isolated secondary feeds.'
}
if ($exe.Name -ne 'Oblivious.exe' -or !$metadata.Contains('StressAtlas34')) {
    throw 'Expected a VerifyApp publish with the mapstress suite'
}
if (Get-Process -Name Oblivious -ErrorAction SilentlyContinue) { throw 'Run this benchmark with no other Oblivious window' }
$hash=(Get-FileHash -LiteralPath $dll).Hash
$root=(New-Item -ItemType Directory -Path $Directory).FullName
$info=[Diagnostics.ProcessStartInfo]::new($exe.FullName)
$info.WorkingDirectory=$root
$info.UseShellExecute=$false
$info.CreateNoWindow=$true
$info.WindowStyle=[Diagnostics.ProcessWindowStyle]::Hidden
foreach ($key in @($info.Environment.Keys)) {
    if ($key -match '^(QING_|OB_)') { $null=$info.Environment.Remove($key) }
}
$info.Environment['QING_TEST']=$root
$info.Environment['OB_SUITES']='mapstress'
$seedDigests=@{}
if (!$Live) {
    if ((Get-Content -LiteralPath "$Seed\check.log" -Tail 1) -notmatch '^PASS \d+ end-to-end assertions') {
        throw 'Expected an integrated QA seed'
    }
    $info.Environment['OB_OFFLINE']='1'
    $null=New-Item -ItemType Directory -Path "$root\Cache\Weather34"
    Copy-Item -LiteralPath "$Seed\Cache\forecast-v2-30.58333_114.26667.json" -Destination "$root\Cache"
    $samples=@(Get-ChildItem -LiteralPath "$Seed\Cache\Weather34" -File -Filter '*.bin' |
        Where-Object { $_.Name -match '^[0-9A-F]{64}\.bin$' -and !($_.Attributes -band [IO.FileAttributes]::ReparsePoint) })
    if (!$samples.Count) { throw 'Missing secondary data. Supply a successful independent -Seed.' }
    foreach ($sample in $samples) { $seedDigests[$sample.Name]=(Get-FileHash -LiteralPath $sample.FullName).Hash }
    Copy-Item -LiteralPath $samples.FullName -Destination "$root\Cache\Weather34"
}
$log="$root\check.log"
$csv="$root\memory.csv"
$start=$null
$timer=[Diagnostics.Stopwatch]::StartNew()
$p=[Diagnostics.Process]::Start($info)
try {
    while (!$p.WaitForExit(100) -and $timer.Elapsed.TotalMinutes -lt 3) {
        if (!(Test-Path -LiteralPath $log)) { continue }
        $line=Get-Content -LiteralPath $log | Where-Object { $_ -like 'STRESS_START *' } | Select-Object -First 1
        if ($line -match '^STRESS_START ([^ ]+) ') { $start=[DateTimeOffset]::Parse($Matches[1]); break }
    }
    if (!$start) { throw "No playback start. Inspect check.log. QA PID $($p.Id)" }
    $timer.Restart()
    $offset=([DateTimeOffset]::Now-$start).TotalSeconds
    for ($target=0; $target -le 1800; $target+=15) {
        $ms=[math]::Max(0,($target-$offset-$timer.Elapsed.TotalSeconds)*1000)
        if ($p.WaitForExit([int]$ms)) { break }
        $p.Refresh()
        $timestamp=[DateTimeOffset]::Now
        $privateBytes=$p.PrivateMemorySize64
        $ws=$p.WorkingSet64
        $handles=$p.HandleCount
        if ($p.HasExited) { break }
        $gpu=@()
        try {
            $gpu=@(Get-CimInstance -ClassName Win32_PerfRawData_GPUPerformanceCounters_GPUProcessMemory `
                -Filter "Name LIKE 'pid_$($p.Id)_%'" -OperationTimeoutSec 5 | Where-Object { $_.Name.StartsWith("pid_$($p.Id)_") })
        } catch { Write-Warning "GPU counters unavailable at $target s" }
        [pscustomobject]@{
            TargetSeconds=$target; Timestamp=$timestamp.ToString('o')
            ElapsedSeconds=[math]::Round(($timestamp-$start).TotalSeconds,3)
            PrivateBytes=$privateBytes; WorkingSet=$ws; Handles=$handles; GpuInstances=$gpu.Count
            GpuDedicated=if ($gpu.Count) { ($gpu | Measure-Object DedicatedUsage -Sum).Sum }
            GpuShared=if ($gpu.Count) { ($gpu | Measure-Object SharedUsage -Sum).Sum }
            GpuCommitted=if ($gpu.Count) { ($gpu | Measure-Object TotalCommitted -Sum).Sum }
        } | Export-Csv -LiteralPath $csv -Append
    }
    if (!$p.WaitForExit(120000)) { throw "Timeout after playback. Inspect check.log. QA PID $($p.Id)" }
    $last=Get-Content -LiteralPath $log -Tail 1
    if ($p.ExitCode -ne 0 -or $last -notmatch '^PASS \d+ stress') { throw $last }
    if ((Get-FileHash -LiteralPath $dll).Hash -ne $hash) { throw 'Verifier changed during benchmark' }
    if (!$Live) {
        if (!(Select-String -LiteralPath $log -SimpleMatch 'OFFLINE QA forecast and secondary transports disabled' -Quiet)) {
            throw 'Missing verification of local transport'
        }
        $saved=@(Get-ChildItem -LiteralPath "$root\Cache\Weather34" -File -Filter '*.bin')
        if ($saved.Count -ne $seedDigests.Count) { throw 'Unexpected change to local feed samples' }
        foreach ($sample in $saved) {
            if ((Get-FileHash -LiteralPath $sample.FullName).Hash -ne $seedDigests[$sample.Name]) {
                throw 'A secondary feed was replaced during offline playback'
            }
        }
    }
    $samples=@(Import-Csv -LiteralPath $csv)
    [pscustomobject]@{Start=$start.ToString('o'); End=[DateTimeOffset]::Now.ToString('o'); Live=$Live.IsPresent
        SeedFilesVerified=$seedDigests.Count; SHA256=$hash; Samples=$samples.Count; GPU=($samples | Where-Object {[int]$_.GpuInstances -gt 0} | Measure-Object).Count
        Result=$last} | ConvertTo-Json | Tee-Object -FilePath "$root\run.json"
    if ($samples.Count -lt 120) { throw 'Incomplete playback samples' }
} finally { $p.Dispose() }
