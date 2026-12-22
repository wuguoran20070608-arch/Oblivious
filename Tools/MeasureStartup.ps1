#requires -Version 7.2
<#
.SYNOPSIS
    Serial off-screen QA launches. Never use personal data as a seed.
    Use the successful integrated directory created by VerifyWinUI.ps1.
#>
[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$Verifier,
    [Parameter(Mandatory)][string]$Seed,
    [Parameter(Mandatory)][string]$Directory,
    [ValidateRange(1,100)][int]$Pairs = 30
)
$ErrorActionPreference = 'Stop'
$exe = Get-Item -LiteralPath $Verifier
$dll = Join-Path $exe.DirectoryName 'Oblivious.dll'
if ($exe.Name -ne 'Oblivious.exe' -or ![Text.Encoding]::ASCII.GetString([IO.File]::ReadAllBytes($dll)).Contains('AuditLifecycle')) {
    throw 'Expected a VerifyApp publish supporting lifecycle traces'
}
if ((Get-Content -LiteralPath "$Seed\check.log" -Tail 1) -notmatch '^PASS \d+ end-to-end assertions') {
    throw 'Expected an integrated QA profile'
}
$sample = Get-Item -LiteralPath "$Seed\Cache\forecast-v2-30.58333_114.26667.json"
$root = (New-Item -ItemType Directory -Path $Directory).FullName
$hash = (Get-FileHash $dll).Hash
$start = [DateTimeOffset]::Now
$csv = Join-Path $root 'startup.csv'
$matrix = @('cached','replay','replay','cached','empty','quick')
foreach ($i in 0..$Pairs) {
    foreach ($hourly in $false,$true) {
        $case = if (!$i) { if ($hourly) { 'empty' } else { 'cached' } } else { $matrix[($i-1)%$matrix.Length] }
        $name = '{0:D2}-{1}-{2}' -f $i,('normal','hourly')[[int]$hourly],$case
        $here = (New-Item -ItemType Directory -Path "$root\$name").FullName
        $info = [Diagnostics.ProcessStartInfo]::new($exe.FullName)
        $info.CreateNoWindow = $true
        $info.UseShellExecute = $false
        $info.WindowStyle = [Diagnostics.ProcessWindowStyle]::Hidden
        $info.WorkingDirectory = $here
        foreach ($key in @($info.Environment.Keys)) {
            if ($key -match '^(QING_|OB_)') { $null = $info.Environment.Remove($key) }
        }
        $info.Environment['QING_TEST'] = $here
        $info.Environment['OB_SUITES'] = 'lifecycle'
        if ($hourly) { $info.ArgumentList.Add('--hourly') }
        if ($case -eq 'quick') { $info.Environment['OB_FAST_CLOSE'] = '1' }
        if ($case -in 'replay','quick') {
            $info.Environment['OB_REPLAY'] = '1'
            $to = (New-Item -ItemType Directory -Path "$here\Responses").FullName
            Copy-Item -LiteralPath $sample.FullName -Destination $to
        } else {
            $info.Environment['OB_OFFLINE'] = '1'
            if ($case -eq 'cached') {
                $to = (New-Item -ItemType Directory -Path "$here\Cache").FullName
                Copy-Item -LiteralPath $sample.FullName -Destination $to
            } else { $info.Environment['OB_EXPECT_EMPTY'] = '1' }
        }
        $timer = [Diagnostics.Stopwatch]::StartNew()
        $proc = [Diagnostics.Process]::Start($info)
        try {
            if (!$proc.WaitForExit(45000)) { throw "Timeout $name (QA PID $($proc.Id))" }
            $elapsed = $timer.ElapsedMilliseconds
            $events = @{}
            if (Test-Path "$here\lifecycle.csv") {
                foreach ($line in Import-Csv "$here\lifecycle.csv" -Header 'Event','Ms') { $events[$line.Event] = $line.Ms }
            }
            $last = if (Test-Path "$here\check.log") { Get-Content "$here\check.log" -Tail 1 } else { 'no log' }
            $pass = $proc.ExitCode -eq 0 -and $last -match '^PASS lifecycle' -and $events.ContainsKey('closed') -and
                $events.ContainsKey('render') -and ($case -eq 'quick' -or $events.ContainsKey('interactive'))
            [pscustomobject]@{
                Run=$i; Hourly=$hourly; Scenario=$case; Pass=$pass; Exit=$proc.ExitCode
                Created=$events.created; Loaded=$events.loaded; Render=$events.render; Apply=$events.apply
                Callback=$events.callback; Ready=$events.interactive; QuickClose=$events.fast_close
                Closing=$events.closing; Closed=$events.closed; LateCallback=$events.callback_after_close
                ProcessMs=$elapsed; Last=$last
            } | Export-Csv -LiteralPath $csv -Append
            if (!$pass) { throw "Failure $name, inspect local profile before continuing" }
        } finally { $proc.Dispose() }
    }
    if ($i%5 -eq 0) { Write-Host "Completed pair $i / $Pairs" }
}
if ((Get-FileHash $dll).Hash -ne $hash) { throw 'Binary changed during measurement' }
[pscustomobject]@{Start=$start.ToString('o'); End=[DateTimeOffset]::Now.ToString('o'); SHA256=$hash; Pairs=$Pairs} |
    ConvertTo-Json | Set-Content -LiteralPath "$root\run.json"
