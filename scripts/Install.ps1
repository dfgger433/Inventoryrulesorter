#Requires -Version 7.0
param(
    [string]$GameRoot = (Join-Path $PSScriptRoot '../../..'),
    [ValidateSet('Debug', 'Release')][string]$Configuration = 'Release',
    [switch]$Build
)
$ErrorActionPreference = 'Stop'
$root = (Resolve-Path -LiteralPath (Join-Path $PSScriptRoot '..')).Path
$GameRoot = (Resolve-Path -LiteralPath $GameRoot).Path
$source = Join-Path $root "dist/$Configuration/InventoryRuleSorter"
$destination = Join-Path $GameRoot 'BepInEx/plugins/InventoryRuleSorter'

foreach ($file in 'CasualtiesUnknown_Data/Managed/Assembly-CSharp.dll', 'BepInEx/core/BepInEx.dll', 'BepInEx/plugins/CUCoreLib.dll') {
    if (!(Test-Path -LiteralPath (Join-Path $GameRoot $file) -PathType Leaf)) {
        throw "Missing game or dependency file: $file"
    }
}
if ($Build) {
    & (Join-Path $PSScriptRoot 'Build.ps1') -GameRoot $GameRoot -Configuration $Configuration
}
if (Get-Process -Name CasualtiesUnknown -ErrorAction SilentlyContinue) { throw 'Close the game before installation.' }
if (!(Test-Path -LiteralPath (Join-Path $source 'InventoryRuleSorter.dll') -PathType Leaf)) {
    throw "Missing package at $source. Run Build.ps1 or pass -Build."
}

# An empty rules directory is also a saved player choice.
$hasSavedRules = Test-Path -LiteralPath (Join-Path $destination 'rules')
foreach ($directory in 'rules', 'rule-candidates') {
    $ruleFiles = @(Get-ChildItem -LiteralPath (Join-Path $source $directory) -File -Filter '*.json' -ErrorAction SilentlyContinue)
    if ($ruleFiles.Count -eq 0) { throw "Missing $directory files in $source. Run Build.ps1 or pass -Build." }
}
foreach ($file in Get-ChildItem -LiteralPath $source -File -Recurse) {
    $relative = [IO.Path]::GetRelativePath($source, $file.FullName)
    $folder = ($relative -split '[\\/]')[0]
    if ($folder -eq 'rules' -and $hasSavedRules) { continue }
    $target = Join-Path $destination $relative
    if ($folder -eq 'rule-candidates' -and (Test-Path -LiteralPath $target -PathType Leaf)) { continue }
    $null = New-Item -ItemType Directory -Path (Split-Path -Parent $target) -Force
    Copy-Item -LiteralPath $file.FullName -Destination $target -Force
}
Write-Output "Installed $Configuration in $destination"
