#Requires -Version 7.0
param(
    [string]$GameRoot = (Join-Path $PSScriptRoot '../../..'),
    [ValidateSet('Debug', 'Release')][string]$Configuration = 'Release'
)
$ErrorActionPreference = 'Stop'
$root = (Resolve-Path -LiteralPath (Join-Path $PSScriptRoot '..')).Path
$GameRoot = (Resolve-Path -LiteralPath $GameRoot).Path
$dist = Join-Path $root 'dist'
if (Test-Path -LiteralPath $dist) {
    $distItem = Get-Item -LiteralPath $dist -Force
    if (!$distItem.PSIsContainer -or ($distItem.Attributes -band [IO.FileAttributes]::ReparsePoint)) {
        throw "Expected a local output directory at $dist"
    }
}
$null = New-Item -ItemType Directory -Path $dist -Force
$package = Join-Path $dist $Configuration 'InventoryRuleSorter'
$staging = Join-Path $dist ('.staging-' + [guid]::NewGuid().ToString('N'))
$previous = Join-Path $staging 'previous'
$output = Join-Path $staging 'InventoryRuleSorter'
$project = Join-Path $root 'src/InventoryRuleSorter/InventoryRuleSorter.csproj'
$tests = Join-Path $root 'tests/InventoryRuleSorter.Tests.csproj'

try {
    & dotnet build $project -c $Configuration -o $output "-p:GameRoot=$GameRoot" --nologo
    if ($LASTEXITCODE) { throw "Build failed with exit code $LASTEXITCODE." }
    & (Join-Path $PSScriptRoot 'Test-PublicApi.ps1') -AssemblyPath (Join-Path $output 'InventoryRuleSorter.dll') -GameRoot $GameRoot
    $previousApiAssembly = $env:INVENTORYRULESORTER_API_ASSEMBLY
    try {
        $env:INVENTORYRULESORTER_API_ASSEMBLY = Join-Path $output 'InventoryRuleSorter.dll'
        & dotnet test $tests -c $Configuration "-p:GameRoot=$GameRoot" --nologo
        if ($LASTEXITCODE) { throw "Tests failed with exit code $LASTEXITCODE." }
    } finally {
        $env:INVENTORYRULESORTER_API_ASSEMBLY = $previousApiAssembly
    }

    $required = @('InventoryRuleSorter.dll', 'README.md', 'docs/MATERIAL-PACK-STRUCTURE.md', 'docs/RULE-JSON.md', 'docs/inventory-rule.schema.json', 'docs/VANILLA-CLASSIFICATION.md',
        'docs/DYNAMIC-TAGS.md', 'docs/GRAPH-API.md', 'Jint.dll', 'licenses/Jint.txt', 'Acornima.dll', 'System.Runtime.CompilerServices.Unsafe.dll', 'licenses/Acornima.txt', 'licenses/System.Runtime.CompilerServices.Unsafe.txt',
        'docs/MATERIAL-RECIPE.md', 'docs/VISUAL-SIMILARITY.md', 'rules/0000-material-recipe.json', 'rules/0001.json', 'rules/scripts/visual-similarity.js',
        'rule-candidates/material-recipe.json', 'rule-candidates/visual-similarity.json', 'rule-candidates/scripts/visual-similarity.js')
    foreach ($file in Get-ChildItem -LiteralPath (Join-Path $root 'rule-candidates') -Recurse -File -Include '*.json', '*.js') {
        $relative = [IO.Path]::GetRelativePath($root, $file.FullName).Replace('\', '/')
        $required += $relative
    }
    foreach ($pack in 'default', 'modernity_dark') {
        $required += "resourcepacks/$pack/pack.json"
        $required += "resourcepacks/$pack/assets/inventoryrulesorter/textures/gui/editor/controls.png"
    }
    foreach ($file in $required) {
        if (!(Test-Path -LiteralPath (Join-Path $output $file) -PathType Leaf)) {
            throw "Missing package file: $file"
        }
    }
    foreach ($extension in 'pdb', 'deps.json') {
        $sidecar = [IO.Path]::GetFullPath((Join-Path $output "InventoryRuleSorter.$extension"))
        if ((Split-Path -Parent $sidecar) -eq $output -and (Test-Path -LiteralPath $sidecar -PathType Leaf)) {
            Remove-Item -LiteralPath $sidecar
        }
    }

    $parent = Split-Path -Parent $package
    foreach ($path in $parent, $package) {
        if (Test-Path -LiteralPath $path) {
            $item = Get-Item -LiteralPath $path -Force
            if (!$item.PSIsContainer -or ($item.Attributes -band [IO.FileAttributes]::ReparsePoint)) {
                throw "Expected a local package directory at $path"
            }
        }
    }
    $null = New-Item -ItemType Directory -Path $parent -Force
    if (Test-Path -LiteralPath $package) {
        [IO.Directory]::Move($package, $previous)
    }
    try {
        [IO.Directory]::Move($output, $package)
    }
    catch {
        if (Test-Path -LiteralPath $previous) { [IO.Directory]::Move($previous, $package) }
        throw
    }
    Write-Output "Package directory: $package"
}
finally {
    if ((Test-Path -LiteralPath $staging -PathType Container) -and
        ((Split-Path -Parent $staging) -eq $dist) -and
        (!(Test-Path -LiteralPath $previous) -or (Test-Path -LiteralPath $package))) {
        Remove-Item -LiteralPath $staging -Recurse -Force
    }
}
