[CmdletBinding()]
param(
    [switch]$Build1916,
    [string]$GisRoot = (Join-Path $HOME 'OneDrive\Documents\GIS'),
    [string]$GameRoot = 'C:\Program Files (x86)\Steam\steamapps\common\Hearts of Iron IV'
)
$ErrorActionPreference='Stop'
$source = Join-Path $PSScriptRoot 'tools\hoi4_gen'
$files = @(Get-ChildItem -LiteralPath $source -File -Filter '*.cs' | Sort-Object Name)
if ($files.Count -lt 9) { throw 'Incomplete generator source' }
$changes = @()
foreach ($file in $files) {
    $ref = Join-Path $GisRoot ('tools\hoi4_gen\' + $file.Name)
    if (!(Test-Path -LiteralPath $ref) -or
        (Get-FileHash -LiteralPath $file.FullName).Hash -ne (Get-FileHash -LiteralPath $ref).Hash) {
        $changes += $file.Name
    }
}
if ($changes.Count) { Write-Warning ('Review differences from GIS in ' + ($changes -join ', ')) }
else { Write-Host "Source matches GIS ($($files.Count) files)." }
$csc = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
if (!(Test-Path -LiteralPath $csc)) { throw 'The .NET Framework C# compiler is missing.' }
# Every run gets a unique new directory. The generator recreates its target.
$stage = Join-Path ([IO.Path]::GetTempPath()) ('DesiaTest-' + [guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $stage | Out-Null
$exe = Join-Path $stage 'DesiaHoi4Gen.exe'
& $csc /nologo /optimize+ /platform:x64 /r:System.Drawing.dll /r:System.Web.Extensions.dll /r:System.IO.Compression.dll /r:System.IO.Compression.FileSystem.dll "/out:$exe" $files.FullName
if ($LASTEXITCODE -ne 0) { throw 'Generator compilation failed' }
Write-Host "Compiled a private copy in $stage"
if (!$Build1916) { return }
if (!(Test-Path -LiteralPath (Join-Path $GameRoot 'map\default.map'))) { throw 'Check GameRoot' }
$inputs = @('patria\00_initial.part.html','patria\01_population_density.part.html',
 'patria\03_hydro.part.html','patria\07_resources.part.html','patria\08_roads.part.html',
 'patria\09_rail.part.html','patria\10d_aviation_packed.js','patria\10e_maritime_packed.js',
 'patria\10f_energy_packed.js','world\13_dw_world_data.part.html')
foreach ($rel in $inputs) {
    $dest = Join-Path $stage ('data\' + $rel)
    [IO.Directory]::CreateDirectory([IO.Path]::GetDirectoryName($dest)) | Out-Null
    Copy-Item -LiteralPath (Join-Path $GisRoot ('data\' + $rel)) -Destination $dest
}
$log = Join-Path $stage 'generator.log'
& $exe $stage $GameRoot --profile 1916 > $log
if ($LASTEXITCODE -ne 0) { throw "Generator failed. Check $log" }
$out = Join-Path $stage 'hoi4_mod\desia_1916'
$states = @(Get-ChildItem -LiteralPath (Join-Path $out 'history\states') -Filter '*.txt').Count
$lines = @(Get-Content -LiteralPath (Join-Path $out 'map\definition.csv') | Where-Object {$_ -match '^[1-9][0-9]*;'}).Count
Write-Host "Generated $states states and $lines provinces."
if ($states -ne 326 -or $lines -ne 10732) {throw 'Baseline count changed. Review the export.'}
$live = Join-Path $GisRoot 'hoi4_mod\desia_1916'
if (Test-Path -LiteralPath $live) {
    function Get-DesiaHashes([string]$folder) {
        Get-ChildItem -LiteralPath $folder -File -Recurse | ForEach-Object {
            $_.FullName.Substring($folder.Length) + ' ' + (Get-FileHash -LiteralPath $_.FullName).Hash
        }
    }
    $before = @(Get-DesiaHashes $live)
    $after = @(Get-DesiaHashes $out)
    $differences = @(Compare-Object $before $after)
    if ($differences.Count) {
        $diffLog = Join-Path $stage 'export-differences.txt'
        $differences | ForEach-Object { $_.SideIndicator + ' ' + $_.InputObject } | Set-Content -LiteralPath $diffLog
        Write-Warning "Exports differ. Check $diffLog"
    } else { Write-Host "All $($after.Count) generated mod files match the current GIS export byte for byte." }
}
Write-Host "Isolated build passed the count checks. No deployment. Log at $log"
