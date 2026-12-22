#Requires -Version 7.0
[CmdletBinding()]
param(
    [Parameter(Mandatory)] [string] $Build,
    [Parameter(Mandatory)] [string] $Destination,
    [switch] $WithoutStages
)
$ErrorActionPreference='Stop'
$source=(Resolve-Path -LiteralPath $Build).Path
$target=[IO.Path]::GetFullPath($Destination,(Get-Location).Path)
if ((Test-Path -LiteralPath $target) -or $target.StartsWith($source+[IO.Path]::DirectorySeparatorChar,[StringComparison]::OrdinalIgnoreCase)) {
    throw 'Choose a new, empty directory outside the build.'
}
if (!(Test-Path -LiteralPath (Join-Path $source 'Assets/Places/stages.json')) -or
    !(Test-Path -LiteralPath (Join-Path $source 'Oblivious.exe'))) { throw 'Need an intact published verifier.' }
[void](New-Item -ItemType Directory -Path $target)
$unavailable=@('420111.jpg','510108.jpg','510100.jpg')
foreach($file in Get-ChildItem -LiteralPath $source -File -Recurse) {
    $relative=[IO.Path]::GetRelativePath($source,$file.FullName)
    $output=Join-Path $target $relative
    [void][IO.Directory]::CreateDirectory([IO.Path]::GetDirectoryName($output))
    if($file.Directory.Name -eq 'Places') {
        if ($WithoutStages) {
            if($file.Name -eq 'stages.json'){continue}
        } else {
            if($file.Name -in $unavailable){continue}
            if($file.Name -eq '420106.jpg') {
                [IO.File]::WriteAllBytes($output,[byte[]](255,216,255,219,0,0,0,0,0,1))
                continue
            }
            if($file.Name -eq '310115.jpg') {
                # Leave a valid JPEG with a different content fingerprint.
                $bytes=[IO.File]::ReadAllBytes($file.FullName)
                [Array]::Resize([ref]$bytes,$bytes.Length+1)
                [IO.File]::WriteAllBytes($output,$bytes)
                continue
            }
            if($file.Name -eq 'stages.json') {
                $rows=[IO.File]::ReadAllLines($file.FullName)
                $edits=0
                for($i=0;$i -lt $rows.Length;$i++) {
                    if(!$rows[$i].Contains('"Code":"120106"')){continue}
                    $change=$rows[$i] -replace '"Contacts":\[\[[^\]]+\]', '"Contacts":[[50,50,82,25]'
                    if ($change -ne $rows[$i]){$edits++;$rows[$i]=$change}
                }
                if ($edits -ne 1) {throw 'Unrecognised scene index.'}
                [IO.File]::WriteAllLines($output,$rows,[Text.UTF8Encoding]::new($false))
                continue
            }
        }
    }
    [IO.File]::Copy($file.FullName,$output,$false)
}
Write-Output $target
