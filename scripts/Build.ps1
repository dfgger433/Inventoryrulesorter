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
$project = Join-Path $root 'src/InventoryContainerSorter/InventoryContainerSorter.csproj'
$tests = Join-Path $root 'tests/InventoryRuleSorter.Tests.csproj'

try {
    & dotnet build $project -c $Configuration -o $output "-p:GameRoot=$GameRoot" --nologo
    if ($LASTEXITCODE) { throw "Build failed with exit code $LASTEXITCODE." }
    & (Join-Path $PSScriptRoot 'Test-PublicApi.ps1') -AssemblyPath (Join-Path $output 'InventoryRuleSorter.dll') -GameRoot $GameRoot
    $previousApiAssembly = $env:INVENTORYRULESORTER_API_ASSEMBLY
    try {
        $env:INVENTORYRULESORTER_API_ASSEMBLY = Join-Path $output 'InventoryRuleSorter.dll'
        # An old test bin directory may still contain removed content files.
        & dotnet test $tests -c $Configuration --artifacts-path (Join-Path $staging 'test-artifacts') "-p:GameRoot=$GameRoot" --nologo
        if ($LASTEXITCODE) { throw "Tests failed with exit code $LASTEXITCODE." }
    } finally {
        $env:INVENTORYRULESORTER_API_ASSEMBLY = $previousApiAssembly
    }

    $required = @('InventoryRuleSorter.dll', 'README.md', 'docs/inventory-rule.schema.json',
        'Jint.dll', 'licenses/Jint.txt', 'Acornima.dll', 'System.Runtime.CompilerServices.Unsafe.dll', 'licenses/Acornima.txt', 'licenses/System.Runtime.CompilerServices.Unsafe.txt',
        'LICENSE', 'licenses/LGPL-3.0.txt', 'licenses/GPL-3.0.txt')
    foreach ($page in 'README', 'SYNTAX', 'RULE-JSON', 'DYNAMIC-TAGS', 'GRAPH-API', 'MATERIAL-PACK-STRUCTURE',
        'MATERIAL-RECIPE', 'VISUAL-SIMILARITY', 'VANILLA-CLASSIFICATION', 'VANILLA-GROUPS', 'THIRD_PARTY_NOTICES', 'CHANGELOG') {
        $required += "docs/en/$page.md", "docs/zh_cn/$page.md"
    }
    # Never publish a stale or accidentally added rule alongside the shipped presets.
    $ruleFiles = @('rules/mod-name.json', 'rules/visual-similarity.json',
        'rules/custom-names.json', 'rules/scripts/custom-names.json', 'rules/enabled.json',
        'rules/item-id.json', 'rules/id-cluster.json', 'rules/id-similarity.json')
    foreach ($tag in 'material', 'tool', 'equipment', 'container', 'liquid-container', 'fallback', 'vanilla', 'other', 'visual-similarity') {
        $ruleFiles += "rules/tags/defaults/$tag.json", "rules/scripts/$tag.js"
    }
    if (Test-Path -LiteralPath (Join-Path $output 'scripts')) { throw 'Root scripts/ is reserved for repository tooling.' }
    foreach ($directory in 'rule-candidates', 'default-tags') {
        if (Test-Path -LiteralPath (Join-Path $output $directory)) { throw "Unexpected legacy directory: $directory" }
    }
    foreach ($path in [IO.Directory]::EnumerateFiles((Join-Path $output 'rules'), '*', [IO.SearchOption]::AllDirectories)) {
        $relative = [IO.Path]::GetRelativePath($output, $path).Replace('\', '/')
        if ($relative -cnotin $ruleFiles) { throw "Unexpected packaged rule file: $relative" }
    }
    $required += $ruleFiles
    foreach ($language in 'en_us', 'zh_cn') {
        $required += "Lang/$language.json", "Lang/tags/$language.json", "Lang/rules/$language.json"
    }
    $required += 'InventoryContainerSorter.dll', 'licenses/Modernity-GTNH-Sorting.txt'
    foreach ($pack in 'default', 'modernity_dark') {
        $required += "resourcepacks/$pack/pack.json"
        $assets = "resourcepacks/$pack/assets"
        $required += "$assets/inventoryrulesorter/notice.txt", "$assets/inventorycontainersorter/notice.txt"
        $required += "$assets/inventoryrulesorter/screens/editors/rule_editor.json"
        $required += "$assets/inventoryrulesorter/textures/gui/editor/controls.png"
        $required += "$assets/inventoryrulesorter/textures/gui/editor/scrollbar.png"
        $required += "$assets/inventorycontainersorter/screens/containers/container.json"
        $required += "$assets/inventorycontainersorter/textures/gui/container/upgrade_sorting.png"
    }
    foreach ($file in $required) {
        if (!(Test-Path -LiteralPath (Join-Path $output $file) -PathType Leaf)) {
            throw "Missing package file: $file"
        }
    }
    foreach ($file in 'InventoryRuleSorter.pdb', 'InventoryRuleSorter.deps.json', 'InventoryContainerSorter.pdb', 'InventoryContainerSorter.deps.json') {
        $sidecar = [IO.Path]::GetFullPath((Join-Path $output $file))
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
