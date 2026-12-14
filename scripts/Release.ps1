#Requires -Version 7.0
param(
    [string]$GameRoot = (Join-Path $PSScriptRoot '../../..'),
    [switch]$SkipInstall
)
$ErrorActionPreference = 'Stop'
$GameRoot = (Resolve-Path -LiteralPath $GameRoot).Path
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
    Write-Output "Checksum file: $zip.sha256 (SHA-256: $sha256)"
}
finally {
    if ((Split-Path -Parent $temporaryZip) -eq $dist -and (Test-Path -LiteralPath $temporaryZip -PathType Leaf)) {
        Remove-Item -LiteralPath $temporaryZip
    }
}

if ($SkipInstall) {
    Write-Output 'Installation skipped (-SkipInstall).'
    return
}

# Install the tested package without rebuilding. A failed install must not discard the ZIP.
$installer = Join-Path $PSScriptRoot 'Install.ps1'
try {
    $expected = @{}
    foreach ($name in 'InventoryRuleSorter.dll', 'InventoryContainerSorter.dll') {
        $expected[$name] = (Get-FileHash -LiteralPath (Join-Path $package $name) -Algorithm SHA256).Hash
    }
    & $installer -GameRoot $GameRoot -Configuration Release
    foreach ($name in $expected.Keys) {
        $installed = Join-Path $GameRoot "BepInEx/plugins/InventoryRuleSorter/$name"
        if ((Get-FileHash -LiteralPath $installed -Algorithm SHA256).Hash -ne $expected[$name]) {
            throw "Installed DLL differs from the Release build: $installed"
        }
        Write-Output "Verified installed $name SHA-256: $($expected[$name])"
    }
} catch {
    throw "Release archive saved: $zip. Installation failed: $($_.Exception.Message)`nRetry without rebuilding: pwsh -File `"$installer`" -GameRoot `"$GameRoot`" -Configuration Release"
}
