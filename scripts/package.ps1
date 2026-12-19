# Run after the x64 Release build and tests. Only the EXE and its checksum ship.
[CmdletBinding()]
param([string]$Tag = '')
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$bin = Join-Path $root 'src\AorusControl\bin\x64\Release'
$exe = Join-Path $bin 'AorusControl.exe'
if (Get-ChildItem -LiteralPath $bin -File -Filter '*.dll') {
    throw 'Unexpected DLL next to AorusControl.exe. Use a clean build.'
}
$version = (Get-Item -LiteralPath $exe).VersionInfo.ProductVersion
if (!$version -or ($Tag -and $Tag -cne "v$version")) {
    throw "Release tag '$Tag' must match v$version"
}
$out = Join-Path $root 'artifacts\release'
New-Item -Path $out -ItemType Directory -Force | Out-Null
$asset = Join-Path $out 'AorusControl.exe'
Copy-Item -LiteralPath $exe -Destination $asset -Force
$hash = (Get-FileHash -Algorithm SHA256 -LiteralPath $asset).Hash.ToLowerInvariant()
$manifest = Join-Path $out 'SHA256SUMS.txt'
[IO.File]::WriteAllText($manifest, "$hash  AorusControl.exe`n", [Text.Encoding]::ASCII)
if ((Get-FileHash -LiteralPath $exe -Algorithm SHA256).Hash -ne $hash) {
    throw 'Staged binary differs from the tested executable.'
}
Write-Output "v$version  $hash  AorusControl.exe"
