#Requires -Version 7.0
param([string]$GameRoot = (Join-Path $PSScriptRoot '../../..'))
$ErrorActionPreference = 'Stop'
& (Join-Path $PSScriptRoot 'Build.ps1') -GameRoot $GameRoot -Configuration Release

$root = (Resolve-Path -LiteralPath (Join-Path $PSScriptRoot '..')).Path
$dist = Join-Path $root 'dist'
$package = Join-Path $dist 'Release/InventoryRuleSorter'
$dll = Get-Item -LiteralPath (Join-Path $package 'InventoryRuleSorter.dll')
$version = $dll.VersionInfo.ProductVersion.Split('+')[0]
$zipName = "InventoryRuleSorter-$version.zip"
$zip = Join-Path $dist $zipName
$temporaryZip = Join-Path $dist ('.release-' + [guid]::NewGuid().ToString('N') + '.zip')
try {
    Compress-Archive -LiteralPath $package -DestinationPath $temporaryZip
    $sha256 = (Get-FileHash -LiteralPath $temporaryZip -Algorithm SHA256).Hash.ToLowerInvariant()
    [IO.File]::Move($temporaryZip, $zip, $true)
    Set-Content -LiteralPath "$zip.sha256" -Value "$sha256  $zipName" -Encoding ascii
    Write-Output "Release archive: $zip"
    Write-Output "Checksum file: $zip.sha256"
}
finally {
    if ((Split-Path -Parent $temporaryZip) -eq $dist -and (Test-Path -LiteralPath $temporaryZip -PathType Leaf)) {
        Remove-Item -LiteralPath $temporaryZip
    }
}
