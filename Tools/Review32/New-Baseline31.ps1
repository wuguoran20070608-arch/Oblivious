#Requires -Version 7.0
# Creates a NEW validation-only project from the exact 3.1 source archive.
# The archive, installed applications and regular settings are never modified.
[CmdletBinding()]
param(
    [Parameter(Mandatory)] [string] $Archive,
    [Parameter(Mandatory)] [string] $Destination
)
$ErrorActionPreference='Stop'
$zipPath=(Resolve-Path -LiteralPath $Archive).Path
$target=[IO.Path]::GetFullPath($Destination,(Get-Location).Path)
if(Test-Path -LiteralPath $target){throw 'Destination must be new'}
if((Get-FileHash -LiteralPath $zipPath).Hash -ne '9C05683FB68D0544746BED3FFCCA967B63318B8D247AC583D5705E5C5C8088D2'){
    throw 'Expected the 3.1 reference source ZIP. Different revisions require an independent review.'
}
$src=Join-Path $target 'src'
$zip=[IO.Compression.ZipFile]::OpenRead($zipPath)
try{
    $inputFiles=@($zip.Entries|Where-Object FullName -Match '^Oblivious-3\.1/src/')
    if($inputFiles.Count -ne 269){throw 'Unexpected project size'}
    foreach($part in $inputFiles){
        $leaf=$part.FullName.Substring('Oblivious-3.1/src/'.Length)
        $file=[IO.Path]::GetFullPath((Join-Path $src $leaf))
        if(!$file.StartsWith($src+'\',[StringComparison]::OrdinalIgnoreCase)){throw 'Entry outside project'}
        [void][IO.Directory]::CreateDirectory([IO.Path]::GetDirectoryName($file))
        [IO.Compression.ZipFileExtensions]::ExtractToFile($part,$file,$false)
    }
}finally{$zip.Dispose()}
$enc=[Text.UTF8Encoding]::new($false)
$ap=Join-Path $src 'Atmosphere.cs'
$body=[IO.File]::ReadAllText($ap).Replace("`r","")
$body=$body.Replace('    public Action<double,MotionQuality,string,bool>? FrameSample;',"    public Action<double,MotionQuality,string,bool>? FrameSample;`n    public Action<double,double>? DrawSample;")
$body=$body.Replace('            if(update && FrameSample!=null)FrameSample(Stopwatch.GetElapsedTime(previous,start).TotalMilliseconds,quality,input.Key,Blend.InFlight);',@'
            double gap=update?Stopwatch.GetElapsedTime(previous,start).TotalMilliseconds:0;
            if(update && FrameSample!=null)FrameSample(gap,quality,input.Key,Blend.InFlight);
'@)
$body=$body.Replace('            CpuDrawMilliseconds+=Stopwatch.GetElapsedTime(start).TotalMilliseconds;',@'
            double drawn=Stopwatch.GetElapsedTime(start).TotalMilliseconds;
            CpuDrawMilliseconds+=drawn;
#if VERIFY
            if(update && !Blend.InFlight)DrawSample?.Invoke(gap,drawn);
#endif
'@)
[IO.File]::WriteAllText($ap,$body.Replace("`r",""),$enc)
$pp=Join-Path $src 'Probe.cs'
$code=[IO.File]::ReadAllText($pp).Replace("`r","")
$code=$code.Replace('                if(suite is "places" or "gallery"',@'
                if(suite is "bench32" or "stress32"){await Bench32(suite=="stress32",Resize);return;}
                if(suite=="before")await Baseline(Resize);
                else if(suite is "places" or "gallery"
'@)
[IO.File]::WriteAllText($pp,$code.Replace("`r",""),$enc)
foreach($key in 'ProbeStats.cs','ProbeBench.cs','Compare31.cs'){
    $from=if($key -eq 'Compare31.cs'){Join-Path $PSScriptRoot 'Compare31.cs.txt'}else{Join-Path $PSScriptRoot "../../src/$key"}
    [IO.File]::WriteAllText((Join-Path $src $key),[IO.File]::ReadAllText($from).Replace("`r",""),$enc)
}
$expected=@{
    'Atmosphere.cs'='184ece0dbe7d0aeb371cec545e580774667fa212658f3e1964203e4c2e0d4271'
    'Probe.cs'='85a74faf77d58de16a13e26c5c3e981ab844de3abdf52c03e9e830485f259e8d'
    'ProbeStats.cs'='c032a613d0c0eabeff44a0a0c2f1e89e55e000d3f422efaef3c7f477e9b5754c'
    'ProbeBench.cs'='3c974ea04bfdc433b50a48ed32639bc36ee730b572e196bcee3634aec83a0eee'
    'Compare31.cs'='9e6d9873d214b2e071aca7183bc2dbb0b8b0ed47efbc5b96f7d302923cbc1cbe'
}
foreach($id in $expected.Keys){
    if((Get-FileHash -LiteralPath (Join-Path $src $id)).Hash -ne $expected[$id]){throw "Verify comparison code in $id"}
}
Write-Output (Join-Path $src 'Oblivious.csproj')
