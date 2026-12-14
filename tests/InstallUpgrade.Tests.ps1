#Requires -Version 7.0
# Run with pwsh -File tests/InstallUpgrade.Tests.ps1. Optional inputs are copied read-only.
param([string]$ArchiveDirectory, [string]$InstalledPlugin)
$ErrorActionPreference = 'Stop'
$repo = (Resolve-Path (Join-Path $PSScriptRoot '..')).Path
$temp = Join-Path ([IO.Path]::GetTempPath()) ('InventoryRuleSorter-upgrade-' + [guid]::NewGuid().ToString('N'))
$package = Join-Path $temp 'dist/Release/InventoryRuleSorter'
$installer = Join-Path $temp 'scripts/Install.ps1'
$game = Join-Path $temp 'Game'
$plugin = Join-Path $game 'BepInEx/plugins/InventoryRuleSorter'
$passed = 0
function Assert($condition, [string]$message) { if (!$condition) { throw $message } }
function Write-Text([string]$path, [string]$value) {
    [void][IO.Directory]::CreateDirectory([IO.Path]::GetDirectoryName($path))
    [IO.File]::WriteAllText($path, $value)
}
function Put([string]$path, [string]$value) { Write-Text (Join-Path $plugin $path) $value }
function Read([string]$path) { return [IO.File]::ReadAllText((Join-Path $plugin $path)) }
function Exists([string]$path) { return [IO.File]::Exists((Join-Path $plugin $path)) }
function Active {
    if (Exists 'rules/enabled.json') {
        $names = (Read 'rules/enabled.json' | ConvertFrom-Json).enabled
        Assert ($names -is [array]) 'Missing enabled array'
        return @(foreach ($name in $names) { (Read "rules/$name" | ConvertFrom-Json).kind }) -join ','
    }
    $docs = Get-ChildItem -LiteralPath (Join-Path $plugin 'rules') -Force -File -Filter '*.json' |
        Sort-Object Name | ForEach-Object { Read "rules/$($_.Name)" | ConvertFrom-Json }
    return @($docs | Sort-Object -Stable -Property { if ($null -eq $_.order) { [long][int]::MaxValue + 1 } else { $_.order } } |
        ForEach-Object kind) -join ','
}
function New-Game([string]$name) {
    $script:game = Join-Path $temp $name
    $script:plugin = Join-Path $game 'BepInEx/plugins/InventoryRuleSorter'
    foreach ($path in 'BepInEx/plugins/CUCoreLib.dll','BepInEx/core/BepInEx.dll','CasualtiesUnknown_Data/Managed/Assembly-CSharp.dll') { Write-Text (Join-Path $game $path) 'fixture' }
}
function Install([switch]$KeepLegacyFiles) {
    # The fixture contains no game binary. Leave any game process outside this fixture alone.
    function Get-Process { param($Name, $ErrorAction) }
    $null = & $installer -GameRoot $game
    Assert ((Read 'InventoryContainerSorter.dll') -ceq 'container fixture') 'Container plugin missing after installation'
    Assert (Exists 'rules/enabled.json') 'Rule manifest missing'
    Assert (!(Test-Path -LiteralPath (Join-Path $plugin 'rule-candidates'))) 'Legacy candidate folder remains'
    if (!$KeepLegacyFiles) { Assert (!(Test-Path -LiteralPath (Join-Path $plugin 'default-tags'))) 'Legacy default tag folder remains' }
    foreach ($dir in 'scripts','default-tags/scripts') {
        $path = Join-Path $plugin $dir
        if (Test-Path -LiteralPath $path) { Assert (!(Get-ChildItem -LiteralPath $path -File -Filter '*.js')) "Old JS remains: $dir" }
    }
}
function Read-RuleScript([string]$path) {
    $file = (Read $path | ConvertFrom-Json).scriptFile
    Assert ($file -cmatch '^\./rules/scripts/[^/]+\.js$') "Wrong script reference in $path : $file"
    return Read $file
}
function Passed([string]$name) { $script:passed++; Write-Output "PASS $name" }
function Assert-Visual([string]$expected = 'VisualSimilarity') {
    Assert ((Active) -ceq $expected) "Unexpected active rules in $game : $(Active)"
    $doc = (Read 'rules/enabled.json' | ConvertFrom-Json).enabled |
        ForEach-Object { Read "rules/$_" | ConvertFrom-Json } | Where-Object kind -ceq VisualSimilarity
    if ($doc.scriptFile) { Assert (Exists $doc.scriptFile) 'Migrated visual script missing' }
    else { Assert-VisualTag $doc }
}
function Assert-VisualTag($doc) {
    Assert ($doc.customTag -ceq './rules/scripts/visual-similarity.js' -and !$doc.script -and !$doc.scriptFile) 'Expected a visual tag path'
    $definition = Read 'rules/tags/defaults/visual-similarity.json' | ConvertFrom-Json
    Assert ($definition.scriptFile -ceq $doc.customTag -and $definition.kind -ceq 'VisualSimilarity') 'Visual tag missing'
    Assert ((Read $definition.scriptFile) -ceq $visual) 'Default visual tag source differs from the package'
    foreach ($tag in 'material','tool','equipment','container','liquid-container','fallback','vanilla','other') {
        $ref = (Read "rules/tags/defaults/$tag.json" | ConvertFrom-Json).scriptFile
        Assert ($ref -ceq "./rules/scripts/$tag.js" -and (Exists $ref)) "Missing tag: $tag"
    }
}
function Assert-Default {
    Assert-Visual 'ModName,VisualSimilarity'
    Assert (((Read 'rules/mod-name.json' | ConvertFrom-Json) | ConvertTo-Json -Compress) -ceq
        (($packageMod | ConvertFrom-Json) | ConvertTo-Json -Compress)) 'Default source mod rule differs from the package'
    $modDoc = $packageMod | ConvertFrom-Json
    Assert ($null -eq $modDoc.order) 'Per-rule priority remains'
    Assert-StockVisual
}
function Assert-StockVisual {
    $doc = Read 'rules/visual-similarity.json' | ConvertFrom-Json
    Assert ($null -eq $doc.order) 'Per-rule priority remains'
    Assert-VisualTag $doc
}
function New-VersionFixture([string]$version) {
    # The Windows installer reads ProductVersion from the PE version resource.
    $project = Join-Path $temp 'version-fixtures/VersionFixture.csproj'
    $output = Join-Path $temp "version-fixtures/bin/$version"
    if (!(Test-Path -LiteralPath $project)) {
        Write-Text $project '<Project Sdk="Microsoft.NET.Sdk"><PropertyGroup><TargetFramework>net8.0</TargetFramework></PropertyGroup></Project>'
    }
    dotnet build $project -o $output "-p:InformationalVersion=$version+fixture" -p:IncludeSourceRevisionInInformationalVersion=false --nologo | Out-Host
    if ($LASTEXITCODE) { throw "Could not build version fixture $version." }
    $fixture = Join-Path $output 'VersionFixture.dll'
    Assert ([Diagnostics.FileVersionInfo]::GetVersionInfo($fixture).ProductVersion -ceq "$version+fixture") "Version fixture did not expose $version+fixture"
    return $fixture
}
try {
    [void][IO.Directory]::CreateDirectory($package)
    $packageDll = Join-Path $package 'InventoryRuleSorter.dll'
    Write-Text (Join-Path $package 'InventoryContainerSorter.dll') 'container fixture'
    Copy-Item -LiteralPath (New-VersionFixture '0.8.1') -Destination $packageDll
    Write-Text $installer ''
    Copy-Item -LiteralPath (Join-Path $repo 'scripts/Install.ps1') -Destination $installer -Force
    foreach ($folder in 'rules','resourcepacks','Lang') { Copy-Item -LiteralPath (Join-Path $repo $folder) -Destination $package -Recurse }
    $packageMod = [IO.File]::ReadAllText((Join-Path $package 'rules/mod-name.json'))
    $visual = [IO.File]::ReadAllText((Join-Path $package 'rules/scripts/visual-similarity.js'))
    $pathClassifier = @'
// Put source-specific overrides before the generic mod fallback.
function classifyItem(item, context) {
    if (context.group('./scripts/equipment.js')) return 'equipment';
    if (context.group('./scripts/tool.js')) return 'tool';
    if (item.isContainer) return 'container';
    if (item.isLiquidContainer) return 'liquid-container';
    if (!item.isVanilla) return 'fallback';
    if (item.materialGroup === null && item.vanillaGroup) return 'vanilla';
    if (item.isRecipeMaterial || context.group('./scripts/material.js')) return 'material';
    return 'other';
}
'@
    $pathVisual = $pathClassifier.TrimEnd("`r", "`n") + "`n`n" + $visual.Substring($visual.IndexOf('// Lower scores'))
    $previousVisual = $pathVisual.Replace('./scripts/tool.js','工具').Replace('./scripts/material.js','材料').Replace('./scripts/equipment.js','装备')
    $visualJson = '{"name":"视觉同类相邻（JS）","kind":"VisualSimilarity","descending":false,"scriptFile":"scripts/visual-similarity.js"}'
    $candidateVisualJson = [IO.File]::ReadAllText((Join-Path $package 'rules/visual-similarity.json'))
    $priorCandidateJson = $visualJson
    # Fixtures represent files from the last package, not the new defaults.
    $material = @'
{
  "name": "材料配方分组",
  "kind": "MaterialRecipe",
  "descending": true
}
'@
    $previousVersionFixture = New-VersionFixture '0.8.0'
    $priorVisual = @'
// Use the active profile's custom tags in priority order.
function classifyItem(item, context) {
    if (context.group('装备')) return 'equipment';
    if (context.group('工具')) return 'tool';
    if (context.group('材料')) return 'material';
    return 'other';
}

// Lower scores put two inventory entries closer together. Each distance is 0 to 1.
function score(distance) {
    return 12 * distance('Category')
        + 10 * distance('EquipmentSlot') + 4 * distance('Wearable')
        + 8 * distance('IconName') + 5 * distance('IconAspect')
        + 8 * distance('IconShape') + distance('WearableVisualOffset')
        + 6 * distance('Tags') + 4 * distance('Name')
        + 3 * distance('CraftingQualities') + 2 * distance('CraftingRoles')
        + 3 * distance('AmmoType') + 2 * distance('AmmoMaxRounds')
        + 3 * distance('BatteryType') + 2 * distance('BatteryMaxCharge')
        + 2 * distance('LiquidCapacity') + 2 * distance('LiquidQualities')
        + distance('LiquidContents') + distance('Weight') + 0.4 * distance('Value')
        + 0.3 * distance('ModId') + 0.2 * distance('ModName') + 0.2 * distance('IsVanilla')
        + 0.15 * distance('AmmoRounds') + 0.15 * distance('BatteryCharge')
        + 0.15 * distance('LiquidTotal') + 0.1 * distance('Condition')
        + 0.1 * distance('Count') + 0.05 * distance('RegistryOrder');
}
'@
    $oldVisual = @'
// Lower scores put two inventory entries closer together. Each distance is 0 to 1.
function score(distance) {
    return 12 * distance('Category')
        + 10 * distance('EquipmentSlot') + 4 * distance('Wearable')
        + 8 * distance('IconName') + 5 * distance('IconAspect')
        + 6 * distance('Tags') + 4 * distance('Name') + 3 * distance('Id')
        + 3 * distance('CraftingQualities') + 2 * distance('CraftingRoles')
        + 3 * distance('AmmoType') + 2 * distance('AmmoMaxRounds')
        + 3 * distance('BatteryType') + 2 * distance('BatteryMaxCharge')
        + 2 * distance('LiquidCapacity') + 2 * distance('LiquidQualities')
        + distance('LiquidContents') + distance('Weight') + 0.4 * distance('Value')
        + 0.3 * distance('ModId') + 0.2 * distance('ModName') + 0.2 * distance('IsVanilla')
        + 0.15 * distance('AmmoRounds') + 0.15 * distance('BatteryCharge')
        + 0.15 * distance('LiquidTotal') + 0.1 * distance('Condition')
        + 0.1 * distance('Count') + 0.05 * distance('RegistryOrder');
}
'@
    # v0.7.0 removed the Id distance from the previous stock score; keep this independent of the new preset.
    $visual070 = $oldVisual.Replace(" + 3 * distance('Id')", '')
    $customVisual = 'function score(distance) { return 9 * distance("Name"); }'
    $tag = @'
function matches(item, context) {
    if (item.roles.includes('material')) return false;

    const names = Object.keys(item.qualities).map(name => name.toLowerCase());
    const cutsAndHammers = names.includes('cutting') && names.includes('hammering');
    return item.roles.includes('tool') || cutsAndHammers;
}
'@
    $oldTag = @'
const v0 = !role("material");
return ((role("tool") && v0) || ((quality("cutting") && quality("hammering")) && v0));
'@
    $stockId = '{"name":"物品 ID","kind":"Id","descending":false}'
    $mod = '{"name":"来源模组","kind":"ModName","descending":false}'
    $knownTags = @{'default-tags/dynamic-tools.json'='{"name":"动态工具","scriptFile":"scripts/dynamic-tools.js"}';'rules/tags/动态工具.json'='{"name":"动态工具","scriptFile":"scripts/tag-0007.js"}'}
    function StockTags([string]$body) {
        foreach ($key in $knownTags.Keys) { Put $key $knownTags[$key] }
        Put 'default-tags/scripts/dynamic-tools.js' $body
        Put 'rules/scripts/tag-0007.js' $body
    }

    New-Game 'Fresh'; Install; Assert-Default
    Assert (!(Exists 'rules/tags/defaults/dynamic-tools.json')) 'New install seeded a retired tag'
    $packageCandidates = 'custom-names.json,enabled.json,id-cluster.json,id-similarity.json,item-id.json,mod-name.json,visual-similarity.json'
    function Assert-StockCandidates {
        $directory = Join-Path $plugin 'rules'
        $candidates = @(Get-ChildItem -LiteralPath $directory -File -Filter '*.json' | Sort-Object Name | ForEach-Object Name) -join ','
        foreach ($name in $packageCandidates.Split(',')) { Assert (Exists "rules/$name") "Missing definition $name in $candidates" }
        $stock = @(Get-ChildItem $directory -File -Filter 'visual-similarity*.json' | Where-Object {
            ((Read "rules/$($_.Name)" | ConvertFrom-Json) | ConvertTo-Json -Compress) -ceq (($candidateVisualJson | ConvertFrom-Json) | ConvertTo-Json -Compress)
        })
        Assert ($stock.Count -eq 1) "Expected exactly one bundled visual definition in $candidates"
        Assert-VisualTag ($candidateVisualJson | ConvertFrom-Json)
    }
    Install; Assert-Default; Assert-StockCandidates; Passed 'fresh install and reinstall'
    Assert (@(Get-ChildItem -LiteralPath $plugin -File -Recurse -Filter '*.js').Count -eq 9) 'Unexpected fresh script count'
    Assert (@(Get-ChildItem (Join-Path $plugin 'rules') -File -Filter '*.json').Count -eq 7) 'Duplicate packaged rules'
    Assert (@(Get-ChildItem (Join-Path $plugin 'rules/tags/defaults') -File -Filter '*.json').Count -eq 9) 'Unexpected fresh default tag count'

    New-Game 'Saved0151'
    $disabled = '{"enabled":[]}'
    $priorTool = '{"name":"Edited tool","scriptFile":"./rules/scripts/tool.js"}'
    $playerTool = '{"name":"My override","overrides":"./rules/scripts/tool.js","itemIds":["custom"]}'
    Put 'rules/enabled.json' $disabled
    Put 'rules/tags/tool.json' $playerTool
    Put 'rules/scripts/tool.js' $tag
    Put 'default-tags/tool.json' $priorTool
    Put 'default-tags/extra.json' '{"name":"Extra","scriptFile":"scripts/mine.js"}'
    Put 'default-tags/scripts/mine.js' '// old extra'
    Put 'rules/scripts/mine.js' '// current'
    Install; Install
    Assert ((Read 'rules/enabled.json') -ceq $disabled -and (Read 'rules/tags/tool.json') -ceq $playerTool) 'Saved manifest or override changed'
    Assert ((Read 'rules/tags/defaults/tool.json') -ceq $priorTool -and (Read 'rules/scripts/tool.js') -ceq $tag) 'Edited default changed'
    Assert ((Read-RuleScript 'rules/tags/defaults/extra.json') -ceq '// old extra' -and (Read 'rules/scripts/mine.js') -ceq '// current') 'Default tag script collision lost data'
    Passed '0.15.1 default tags, player override, disabled manifest, colliding script and reinstall'

    New-Game 'PartialTagMigration'
    $currentTool = '{"name":"Current tool","scriptFile":"./rules/scripts/tool.js"}'
    Put 'rules/tags/defaults/tool.json' $currentTool
    Put 'rules/tags/defaults/tool.json.legacy' 'previous backup'
    Put 'default-tags/tool.json' $priorTool
    Put 'default-tags/notes.txt' 'personal notes'
    Put 'default-tags/material.json' '{"name":"Renamed","scriptFile":"./rules/scripts/material.js"}'
    Put 'rules/tags/defaults/material.json' ([IO.File]::ReadAllText((Join-Path $package 'rules/tags/defaults/material.json')))
    Install -KeepLegacyFiles; Install -KeepLegacyFiles
    Assert ((Read 'rules/tags/defaults/tool.json') -ceq $currentTool -and (Read 'rules/tags/defaults/tool.json.legacy-1') -ceq $priorTool) 'Conflicting tags not preserved'
    Assert ((Read 'rules/tags/defaults/tool.json.legacy') -ceq 'previous backup' -and (Read 'default-tags/notes.txt') -ceq 'personal notes') 'Unrelated files changed'
    Assert (!(Exists 'default-tags/tool.json') -and !(Exists 'default-tags/material.json')) 'Moved definitions left in legacy directory'
    Assert ((Read 'rules/tags/defaults/material.json' | ConvertFrom-Json).name -ceq 'Renamed') 'Bundled copy masked a legacy edit'
    Passed 'partial tag migration keeps both edits, prior backup and unknown files'

    New-Game 'TagRollback'
    Put 'rules/enabled.json' $disabled
    Put 'default-tags/tool.json' $priorTool
    Put 'default-tags/scripts/extra.js' '// preserve on failure'
    Put 'rules/tags/defaults' 'blocked directory'
    $failed = $false
    try { Install } catch { $failed = $true }
    Assert ($failed -and !(Exists 'InventoryRuleSorter.dll')) 'Failed migration replaced the version marker'
    Assert ((Read 'default-tags/tool.json') -ceq $priorTool -and (Read 'default-tags/scripts/extra.js') -ceq '// preserve on failure') 'Failed migration lost old data'
    Assert (!(Exists 'rules/scripts/extra.js') -and (Read 'rules/enabled.json') -ceq $disabled) 'Partial migration left staged files'
    Passed 'failed default migration rolls back script moves and keeps the version marker'

    New-Game 'MergedLibrary'
    Put 'rules/first.json' '{"kind":"Id","order":-1}'
    Put 'rules/z.json' '{"kind":"Count","order":0}'
    Put 'rules/a.json' '{"kind":"Name","order":0}'
    Put 'rules/legacy.json' '{"kind":"Weight"}'
    Put 'rule-candidates/first.json' '{"kind":"Name","order":-10}'
    Put 'rule-candidates/custom.json' '{"kind":"Value"}'
    Put 'rule-candidates/custom-names.json' '{"en_us":{"rule.custom.Name.personal":"Personal"}}'
    Install; Install
    Assert ((Active) -ceq 'Id,Name,Count,Weight') 'Lost legacy order or enabled an inactive file'
    Assert ((Read 'rules/first-candidate-1.json' | ConvertFrom-Json).kind -eq 'Name') 'Conflicting candidate overwritten'
    Assert ((Read 'rules/custom-names.json').Contains('Personal')) 'Lost catalog during merge'
    Assert (Exists 'rules/custom.json') 'Inactive file lost'
    Put 'rules/enabled.json' '{"enabled":["custom.json","a.json"]}'
    Install; Assert ((Active) -ceq 'Value,Name') 'Reinstall reset player priority'
    Put 'rules/enabled.json' '{"enabled":[]}'
    Install; Assert ((Active) -ceq '') 'Reinstall enabled disabled rules'
    Passed 'merged library, priority ties, conflicting filenames and edited/empty manifests'

    New-Game 'SharedScriptNames'
    Put 'scripts/Build.ps1' '# keep tooling'
    Put 'scripts/tool.js' $tag
    Put 'scripts/visual-similarity.js' ($visual.Replace('./rules/scripts/', './scripts/'))
    Put 'rule-candidates/scripts/mine.js' '// candidate'
    Put 'rules/scripts/mine.js' '// active'
    Put 'rules/custom.json' '{"kind":"Group","groups":[{"name":"one","scriptFile":"scripts/mine.js"},{"name":"two","match":{"CustomTag":["./scripts/tool.js"]}}]}'
    Put 'rules/tags/override.json' '{"name":"Mine","overrides":"./scripts/tool.js","scriptFile":"scripts/mine.js"}'
    Install; Install
    $groups = (Read 'rules/custom.json' | ConvertFrom-Json).groups
    Assert ((Read $groups[0].scriptFile) -ceq '// active' -and (Read 'rules/scripts/mine-legacy-1.js') -ceq '// candidate') 'Colliding script lost'
    Assert ($groups[1].match.CustomTag -is [array] -and $groups[1].match.CustomTag[0] -ceq './rules/scripts/tool.js') 'Group path migration failed'
    Assert ((Read-RuleScript 'rules/tags/override.json') -ceq '// active') 'Shared tag script lost'
    Assert ((Read 'scripts/Build.ps1') -ceq '# keep tooling' -and (Read 'rules/scripts/tool.js') -ceq $tag) 'Tooling or player edit lost'
    Assert ((Read 'rules/scripts/visual-similarity.js') -ceq $visual) 'Old stock JS not updated'
    Passed 'shared script migration, collision, PS1 preservation and reinstall'

    New-Game 'Catalogs'; Install

    Assert (Exists 'rules/scripts/custom-names.json') 'Tag name catalog missing'
    Put 'rules/custom-names.json' 'unfinished JSON'
    Put 'rules/scripts/custom-names.json' '{"en_us":{"tag.custom.补给":"Supplies"}}'
    Install
    Assert ((Read 'rules/custom-names.json') -ceq 'unfinished JSON') 'Rule name catalog parsed as a rule or overwritten'
    Assert ((Read 'rules/scripts/custom-names.json') -ceq '{"en_us":{"tag.custom.补给":"Supplies"}}') 'Tag translations lost'
    Passed 'preserve player name catalogs on reinstall'

    New-Game 'LegacyNames'
    Put 'rules/old.json' '{"name":"来源模组","kind":"ModName","order":42,"descending":true,"orderedValues":["local"]}'
    Put 'rule-candidates/id-cluster.json' '{"name":"我的分组","kind":"IdCluster"}'
    Put 'default-tags/tool.json' '{"name":"工具","scriptFile":"./scripts/tool.js"}'
    Put 'default-tags/material.json' '{"name":"原料","scriptFile":"./scripts/material.js"}'
    Install; Install
    $stage = Read 'rules/old.json' | ConvertFrom-Json
    Assert ($stage.name -ceq 'rule.name.ModName' -and $null -eq $stage.order -and $stage.descending -and $stage.orderedValues[0] -eq 'local') 'Stock rule label migration damaged settings'
    Assert ((Read 'rules/tags/defaults/tool.json' | ConvertFrom-Json).name -ceq 'tag.name.tool') 'Stock tag label not migrated'
    Assert ((Read 'rules/tags/defaults/material.json' | ConvertFrom-Json).name -ceq '原料') 'Renamed tag overwritten'
    Assert ((Read 'rules/id-cluster.json' | ConvertFrom-Json).name -ceq '我的分组') 'Renamed candidate overwritten'
    Passed 'migrate stock labels only and preserve order on reinstall'

    New-Game 'OldPacks'
    foreach ($pack in 'default','modernity_dark') {
        Put "resourcepacks/$pack/assets/inventoryrulesorter/NOTICE.txt" 'old credits'
    }
    Put 'resourcepacks/custom/assets/inventorycontainersorter/textures/gui/container/upgrade_sorting.png' 'my texture'
    Install; Install
    foreach ($pack in 'default','modernity_dark') {
        $assets = Join-Path $plugin "resourcepacks/$pack/assets"
        $files = @(Get-ChildItem -LiteralPath $assets -File -Recurse | ForEach-Object { [IO.Path]::GetRelativePath($assets, $_.FullName).Replace('\','/') })
        Assert ($files -ccontains 'inventoryrulesorter/notice.txt' -and $files -cnotcontains 'inventoryrulesorter/NOTICE.txt') "Old notice casing: $pack"
        Assert ($files -ccontains 'inventoryrulesorter/textures/gui/editor/controls.png') "Missing editor atlas: $pack"
        Assert ($files -ccontains 'inventorycontainersorter/textures/gui/container/upgrade_sorting.png') "Missing container icon: $pack"
    }
    Assert ((Read 'resourcepacks/custom/assets/inventorycontainersorter/textures/gui/container/upgrade_sorting.png') -ceq 'my texture') 'Custom pack changed'
    Passed 'both resource namespaces, old notice casing and custom pack on upgrade and reinstall'

    New-Game 'Edited090'
    Put 'default-tags/visual-similarity.json' '{"name":"视觉同类相邻","kind":"VisualSimilarity","scriptFile":"scripts/visual-similarity.js"}'
    Put 'default-tags/scripts/visual-similarity.js' $customVisual
    Put 'rules/visual.json' '{"name":"My Layout","kind":"VisualSimilarity","customTag":"视觉同类相邻","order":-3,"descending":true}'
    Put 'scripts/tool.js' $tag
    Install; Install
    $upgraded = Read 'rules/visual.json' | ConvertFrom-Json
    Assert ($upgraded.customTag -ceq './rules/scripts/visual-similarity.js' -and $null -eq $upgraded.order -and $upgraded.descending -and $upgraded.name -ceq 'My Layout') 'Lost 0.9 rule settings'
    Assert ((Read 'rules/scripts/visual-similarity.js') -ceq $customVisual -and (Read 'rules/scripts/tool.js') -ceq $tag) 'Lost edited tag script'
    Passed '0.9 custom script and existing root script survive migration and reinstall'

    # Historical development builds used both a static and a scripted cutting/hammering candidate.
    $oldCutting = @'
{
  "name": "制作性质：切割、捶打与可撕碎",
  "kind": "Group",
  "groups": [
    {
      "name": "同时提供切割和捶打",
      "match": { "Quality": ["cutting"], "Tag": ["tool"] }
    },
    {
      "name": "提供切割",
      "match": { "Quality": ["cutting"] }
    },
    {
      "name": "提供捶打",
      "match": { "Quality": ["hammering"] }
    },
    {
      "name": "可撕碎",
      "match": { "Quality": ["rippable"] }
    }
  ]
}
'@
    $scriptedCutting = $oldCutting.Replace('"match": { "Quality": ["cutting"], "Tag": ["tool"] }', '"scriptFile": "scripts/cutting-and-hammering.js"')
    $oldCuttingScript = @'
function matches(item, context) {
    return 'cutting' in item.qualities && 'hammering' in item.qualities;
}
'@
    foreach ($case in 'Static', 'HistoricalScript', 'MissingScript', 'EditedScript', 'SharedScript', 'OrphanScript', 'EditedCandidate') {
        New-Game "Retired-$case"
        $candidate = 'rule-candidates/0012.json'
        $scriptPath = 'rule-candidates/scripts/cutting-and-hammering.js'
        $body = if ($case -eq 'EditedScript') { $oldCuttingScript + "`n// player edit" } else { $oldCuttingScript }
        $json = if ($case -eq 'Static') { $oldCutting } else { $scriptedCutting }
        if ($case -eq 'EditedCandidate') { $json = $json.Replace('提供切割','自定义切割') }
        if ($case -ne 'OrphanScript') { Put $candidate $json }
        if ($case -notin 'Static', 'MissingScript') { Put $scriptPath $body }
        if ($case -eq 'SharedScript') { Put 'rule-candidates/custom.json' $scriptedCutting.Replace('制作性质：切割、捶打与可撕碎', '自定义制作性质') }
        Install; Install
        $candidate = 'rules/0012.json'
        $scriptPath = 'rules/scripts/cutting-and-hammering.js'
        if ($case -in 'EditedScript', 'EditedCandidate') {
            Assert ((Read $candidate | ConvertFrom-Json).groups[0].scriptFile -ceq "./$scriptPath" -and (Read $scriptPath) -ceq $body) "Custom candidate or script lost: $case"
        } else {
            Assert (!(Exists $candidate)) "Old built-in candidate remains: $case"
            if ($case -eq 'SharedScript') {
                Assert ((Exists 'rules/custom.json') -and (Read $scriptPath) -ceq $body) 'Shared candidate script lost'
            } else { Assert-StockCandidates }
        }
        Passed "retired candidate cleanup ($case)"
    }

    $priorClassifier = @'
// A reusable recipe input can be fuel or fabric. Classify by the item's declared purpose.
function isTool(item) {
    const tags = item.tags.map(tag => tag.trim().toLowerCase());
    if (tags.includes('material')) return false;

    return item.category.trim().toLowerCase() === 'tool' || tags.includes('tool');
}
'@
    $legacyVisual = $priorClassifier.TrimEnd("`r", "`n") + "`n`n" + $priorVisual.Substring($priorVisual.IndexOf('// Lower scores'))
    New-Game 'PriorVisual'
    Put 'rules/0001.json' ($visualJson.Replace('scripts/visual-similarity.js', 'scripts/0001.js'))
    Put 'rules/scripts/0001.js' $legacyVisual
    Put 'rule-candidates/visual-similarity.json' $priorCandidateJson
    Put 'rule-candidates/scripts/visual-similarity.js' $legacyVisual
    Put 'rules/tags/工具.json' '{"name":"工具","itemIds":["mytool"]}'
    Install; Assert-Visual
    Assert (!(Exists 'rules/scripts/0001.js')) 'Prior bundled active classifier was not migrated'
    Assert-StockCandidates
    Assert ((Read 'rules/tags/工具.json') -ceq '{"name":"工具","itemIds":["mytool"]}') 'Player tool tag was overwritten'
    Passed 'upgrade prior bundled classifier and preserve tool override'

    $firstTierHeader = @'
// Equipment and tools come first, followed by first-tier recipe families and other materials.
function classifyItem(item, context) {
    if (context.group('装备')) return 'equipment';
    if (context.group('工具')) return 'tool';
    if (item.materialRecipe) return 'material-recipe';
    if (context.group('材料')) return 'material';
    return 'other';
}
'@
    $firstTierVisual = $firstTierHeader.Replace("`r`n", "`n") + "`n`n" + $visual.Substring($visual.IndexOf('// Lower scores'))
    foreach ($edited in $false, $true) {
        New-Game "FirstTierVisual-$edited"
        $scriptBody = if ($edited) { $firstTierVisual + "`n// player edit" } else { $firstTierVisual }
        Put 'rules/visual-similarity.json' $visualJson
        Put 'rules/scripts/visual-similarity.js' $scriptBody
        Put 'rule-candidates/visual-similarity.json' $priorCandidateJson
        Put 'rule-candidates/scripts/visual-similarity.js' $firstTierVisual
        Install; Assert-Visual; Assert-StockCandidates
        if ($edited) { Assert ((Read-RuleScript 'rules/visual-similarity.json') -ceq $scriptBody) 'Edited first-tier script changed' }
        else { Assert-VisualTag (Read 'rules/visual-similarity.json' | ConvertFrom-Json) }
        Passed "first-tier material classifier upgrade (edited=$edited)"
    }

    $dependencyHeader = @'
// Equipment and tools come first, then connected recipe families. Materials without a
// resolvable recipe dependency stay in the ungrouped band at the end.
function classifyItem(item, context) {
    if (context.group('装备')) return 'equipment';
    if (context.group('工具')) return 'tool';
    if (item.isRecipeMaterial || context.group('材料')) return 'material';
    return 'other';
}
'@
    $dependencyVisual = $dependencyHeader + "`n`n" + $priorVisual.Substring($priorVisual.IndexOf('// Lower scores'))
    foreach ($edited in $false, $true) {
        New-Game "DependencyVisual-$edited"
        $body = if ($edited) { $dependencyVisual + "`n// player edit" } else { $dependencyVisual }
        Put 'rules/visual-similarity.json' $visualJson
        Put 'rules/scripts/visual-similarity.js' $body
        Put 'rule-candidates/scripts/visual-similarity.js' $dependencyVisual
        Install; Assert-Visual; Assert-StockCandidates
        if ($edited) { Assert ((Read-RuleScript 'rules/visual-similarity.json') -ceq $body) 'Edited recipe-group script changed' }
        else { Assert-VisualTag (Read 'rules/visual-similarity.json' | ConvertFrom-Json) }
        Passed "vanilla purpose groups preset upgrade (edited=$edited)"
    }

    New-Game 'Empty'; [void][IO.Directory]::CreateDirectory((Join-Path $plugin 'rules')); Install
    Assert ((Active) -eq '') 'Empty profile was seeded'; Passed 'intentionally empty profile'

    $customMaterial = '{"name":"自定义材料顺序","kind":"MaterialRecipe","descending":false,"orderedValues":["wood"]}'
    foreach ($case in 'Stock080', 'Saved080', 'Empty080', 'EditedName080', 'EditedDirection080', 'EditedScript080',
        'CustomTag080', 'Mixed080', 'HiddenStage080', 'AlreadyMaterial080', 'Visual081') {
        if ($case -ceq 'HiddenStage080' -and !$IsWindows) { continue }
        New-Game $case
        [void][IO.Directory]::CreateDirectory($plugin)
        $oldDll = if ($case -ceq 'Visual081') { $packageDll } else { $previousVersionFixture }
        Copy-Item -LiteralPath $oldDll -Destination (Join-Path $plugin 'InventoryRuleSorter.dll')
        if ($case -ceq 'Empty080') {
            [void][IO.Directory]::CreateDirectory((Join-Path $plugin 'rules'))
            Install; Install
            Assert ((Active) -eq '') '0.8.0 empty profile was seeded'
            Passed $case
            continue
        }
        $script = if ($case -ceq 'Stock080') { 'scripts/visual-similarity.js' } else { 'scripts/0001.js' }
        $json = $visualJson.Replace('scripts/visual-similarity.js', $script)
        if ($case -ceq 'EditedName080') { $json = $json.Replace('视觉同类相邻（JS）', '我的视觉排序') }
        if ($case -ceq 'EditedDirection080') { $json = $json.Replace('false', 'true') }
        $playerTag = '{"name":"工具","itemIds":["mytool"]}'
        if ($case -ceq 'CustomTag080') { Put 'rules/tags/工具.json' $playerTag }
        if ($case -cin 'Mixed080', 'HiddenStage080') { Put 'rules/0000-other.json' $mod }
        if ($case -ceq 'HiddenStage080') {
            $hiddenRule = Get-Item -LiteralPath (Join-Path $plugin 'rules/0000-other.json')
            $hiddenRule.Attributes = $hiddenRule.Attributes -bor [IO.FileAttributes]::Hidden
        }
        if ($case -ceq 'AlreadyMaterial080') { Put 'rules/0000-material-recipe.json' $customMaterial }
        $score = if ($case -ceq 'EditedScript080') { $priorVisual + "`n// player edit" } else { $priorVisual }
        Put 'rules/0001.json' $json
        Put "rules/$script" $score
        Install; Install
        $renamed = $case -cin 'Stock080', 'Saved080', 'CustomTag080', 'Visual081'
        if ($renamed) { Assert-Visual; Assert-StockVisual; Assert (!(Exists 'rules/0001.json')) 'Old stock rule still present' }
        elseif ($case -ceq 'AlreadyMaterial080') {
            Assert-Visual 'MaterialRecipe,VisualSimilarity'
            Assert ((Read 'rules/0000-material-recipe.json') -ceq $customMaterial) 'Player material rule was overwritten'
        } elseif ($case -cin 'Mixed080', 'HiddenStage080') { Assert-Visual 'ModName,VisualSimilarity' }
        else { Assert-Visual }
        if ($case -ceq 'EditedScript080') {
            Assert ((Read-RuleScript 'rules/0001.json') -ceq $score) 'Edited 0.8.0 script changed'
        } elseif (!$renamed) {
            $doc = Read 'rules/0001.json' | ConvertFrom-Json
            Assert-VisualTag $doc
            Assert ($doc.descending -eq ($case -ceq 'EditedDirection080') -and $null -eq $doc.order) "Priority changed in $case"
            if ($case -ceq 'EditedName080') { Assert ($doc.name -ceq '我的视觉排序') 'Custom name changed' }
        }
        if ($case -ceq 'CustomTag080') { Assert ((Read 'rules/tags/工具.json') -ceq $playerTag) 'Tool override was overwritten' }
        if ($case -cin 'Mixed080', 'HiddenStage080') { Assert ((Read 'rules/0000-other.json') -ceq $mod) 'Player priority was overwritten' }
        Passed $case
    }

    New-Game 'StockMaterialAndVisual'
    Put 'rules/0001.json' $mod
    Put 'rules/0002.json' $material
    Put 'rules/0003.json' ($visualJson.Replace('scripts/visual-similarity.js', 'scripts/0003.js'))
    Put 'rules/scripts/0003.js' $priorVisual
    Install; Install
    Assert-Visual 'ModName,VisualSimilarity'
    Assert (!(Exists 'rules/0002.json') -and (Read 'rules/0001.json') -ceq $mod -and
        !(Exists 'rules/scripts/0003.js')) 'Stock rule pair did not merge in place'
    Assert-VisualTag (Read 'rules/0003.json' | ConvertFrom-Json)
    Passed 'merge adjacent stock material and visual rules'

    New-Game 'StockMaterialWithoutVisual'
    Put 'rules/0001.json' $mod
    Put 'rules/0002.json' $material
    Install; Install
    Assert-Visual 'ModName,VisualSimilarity'
    Assert ((Read 'rules/0001.json') -ceq $mod -and !(Read 'rules/0002.json' | ConvertFrom-Json).PSObject.Properties['order'] -and
        (Exists 'rules/scripts/visual-similarity.js')) 'Stock material priority was not migrated in place'
    Assert-VisualTag (Read 'rules/0002.json' | ConvertFrom-Json)
    Passed 'replace a saved stock material rule at its existing priority'

    New-Game 'OrderedMaterialWithoutVisual'
    Put 'rules/z-custom.json' '{"name":"source","kind":"ModName","order":-2}'
    Put 'rules/a-material.json' (($material | ConvertFrom-Json -AsHashtable) + @{ order = 5 } | ConvertTo-Json)
    Put 'rules/m-custom.json' '{"kind":"Name","order":10}'
    Install; Install
    Assert-Visual 'ModName,VisualSimilarity,Name'
    Assert ($null -eq (Read 'rules/a-material.json' | ConvertFrom-Json).order) 'Explicit priority not migrated'
    Passed 'preserve explicit priority when replacing a stock material rule'

    New-Game 'ExistingMaterialCandidate'; Put 'rule-candidates/material-recipe.json' $material
    Install; Assert-Default; Assert-StockCandidates
    Put 'rule-candidates/material-recipe.json' $customMaterial; Install
    Assert ((Read 'rules/material-recipe.json') -ceq $customMaterial) 'Player material candidate was overwritten'
    Passed 'old stock and custom same-name material candidates'

    New-Game 'OnlyIDs'; Put 'rules/0007.json' $stockId; Put 'rules/0020.json' '{"name":"按物品 ID 聚拢","kind":"IdCluster","descending":false}'
    Put 'rules/scripts/visual-similarity.js' $customVisual; Install; Assert-Default
    Assert ((Read 'rules/scripts/visual-similarity-legacy-1.js') -ceq $customVisual) 'Unattached script overwritten'; Passed 'ID-only upgrade and occupied script path'

    foreach ($body in $oldTag, $tag) {
        New-Game ('Saved-' + $body.Length); StockTags $body; Install
        foreach ($file in @($knownTags.Keys) + 'rules/tags/defaults/dynamic-tools.json','rules/scripts/dynamic-tools.js','rules/scripts/tag-0007.js') { Assert (!(Exists $file)) "Retired tag file remains: $file" }
        Passed "retired saved and shipped tag ($($body.Length) characters)"
    }

    New-Game 'EditedTag'; StockTags $tag; Put 'rules/scripts/tag-0007.js' ($tag + "`n// edited")
    Put 'rules/0042.json' $stockId; Put 'rule-candidates/0005.json' '{"name":"玩家","kind":"Id","descending":true}'; Install
    Assert ((Read-RuleScript 'rules/tags/动态工具.json') -ceq ($tag + "`n// edited")) 'Edited tag lost'
    Assert (!(Exists 'rules/tags/defaults/dynamic-tools.json') -and (Exists 'rules/0005.json')) 'Wrong candidate or default tag cleanup'; Passed 'edited same-name definition and custom ID candidate'

    New-Game 'UsedDefault'; Put 'default-tags/dynamic-tools.json' $knownTags['default-tags/dynamic-tools.json']; Put 'default-tags/scripts/dynamic-tools.js' $tag
    Put 'rules/0007.json' '{"kind":"Group","groups":[{"name":"nested","scriptFile":"scripts/my.js"}]}'
    Put 'rules/scripts/my.js' 'function matches(it, ctx) { return ctx.group("\u52a8\u6001\u5de5\u5177"); }'; Install
    Assert ((Read-RuleScript 'rules/tags/defaults/dynamic-tools.json') -ceq $tag) 'Referenced default tag lost'; Passed 'only default definition used via escaped JS literal'

    New-Game 'UsedPlayer'; StockTags $tag
    Put 'rule-candidates/players.json' '{"kind":"Group","groups":[{"name":"按自定义标签","match":{"CustomTag":["动态工具"]}}]}'
    Install; Assert ((Exists 'rules/tags/动态工具.json') -and !(Exists 'rules/tags/defaults/dynamic-tools.json')) 'Shadowed/active definitions confused'; Passed 'saved tag used by a candidate'

    New-Game 'Shared'; StockTags $tag; Put 'rules/tags/另一个.json' '{"name":"另一个","scriptFile":"scripts/./tag-0007.js"}'
    Install; Assert (!(Exists 'rules/tags/动态工具.json') -and (Read-RuleScript 'rules/tags/另一个.json') -ceq $tag) 'Shared rule script lost'; Passed 'shared script with alternate relative spelling'

    foreach ($score in $oldVisual, $customVisual) {
        New-Game ('SingleVisual-' + $score.Length); Put 'rules/0001.json' $mod
        $originalJson = $visualJson.Replace('scripts/visual-similarity.js','scripts/0002.js'); Put 'rules/0002.json' $originalJson; Put 'rules/scripts/0002.js' $score
        Install; Assert-Visual
        if ($score -ceq $oldVisual) { Assert-StockVisual }
        else { Assert ((Read-RuleScript 'rules/0002.json') -ceq $score) 'Custom visual changed' }
        Install; Assert-Visual; Passed "single visual with stock ModName ($($score.Length) characters)"
    }

    New-Game 'Mixed'; Put 'rules/0001.json' $mod; Put 'rules/0002.json' $stockId
    $customRule = '{"kind":"Weight","name":"player", "descending":true}'; Put 'rules/0003.json' $customRule
    Put 'rules/0004.json' $visualJson; Put 'rules/scripts/visual-similarity.js' $customVisual; Install
    Assert ((Active) -eq 'ModName,Weight,VisualSimilarity' -and (Read 'rules/0003.json') -ceq $customRule -and (Read-RuleScript 'rules/0004.json') -ceq $customVisual) 'Custom rule or order changed'; Passed 'mixed profile retaining custom JSON and priority'

    Assert ($visual -cne $visual070 -and $visual.Contains('function classifyItem(')) 'Package still has the 0.7.0 score'
    foreach ($edited in $false, $true) {
        New-Game "Visual070-$edited"
        $score070 = $visual070.Replace("`r`n", "`n").Replace("`n", "`r`n") + "`r`n"
        if ($edited) { $score070 += '// player tweak' }
        foreach ($folder in 'rules','rule-candidates') {
            foreach ($name in 'visual-similarity','0042') {
                Put "$folder/$name.json" ($visualJson.Replace('scripts/visual-similarity.js',"scripts/$name.js"))
                Put "$folder/scripts/$name.js" $score070
            }
        }
        Install; Install
        foreach ($name in 'visual-similarity','0042') {
            if ($edited) {
                Assert ((Read-RuleScript "rules/$name.json") -ceq $score070) "Edited rule lost: $name"
            } else {
                Assert-VisualTag (Read "rules/$name.json" | ConvertFrom-Json)
                if ($name -ne 'visual-similarity') { Assert (!(Exists "rules/scripts/$name.js")) "Stale script: $name" }
            }
        }
        Passed "0.7.0 named and numbered active/candidate score scripts (edited=$edited)"
    }

    New-Game 'ModernPriority'
    [void][IO.Directory]::CreateDirectory($plugin)
    Copy-Item -LiteralPath (New-VersionFixture '0.7.0') -Destination (Join-Path $plugin 'InventoryRuleSorter.dll')
    Put 'rules/0001.json' $mod; Put 'rules/0002.json' ($visualJson.Replace('scripts/visual-similarity.js','scripts/0002.js'))
    Put 'rules/scripts/0002.js' $visual070; Put 'rule-candidates/0005.json' $stockId; StockTags $tag
    Install; Install
    Assert ((Active) -eq 'ModName,VisualSimilarity' -and (Read 'rules/0001.json') -ceq $mod) '0.7.0 player priority changed'
    Assert-VisualTag (Read 'rules/0002.json' | ConvertFrom-Json)
    Assert ((Read 'rules/0005.json') -ceq $stockId -and (Exists 'rules/tags/动态工具.json')) '0.7.0 player candidate or tag removed'
    Passed '0.7.0 player priorities and stock-looking candidate/tag preserved'

    New-Game 'Saved0131'
    Put 'rules/layout.json' '{"name":"视觉同类相邻","kind":"VisualSimilarity","customTag":"./scripts/visual-similarity.js","order":42,"descending":true}'
    Put 'default-tags/visual-similarity.json' '{"name":"视觉同类相邻","kind":"VisualSimilarity","scriptFile":"./scripts/visual-similarity.js"}'
    Put 'scripts/visual-similarity.js' $pathVisual
    Put 'Lang/tags/it_it.json' '{"tag.name.tool":"Utensili"}'
    Install; Install
    Assert-Visual
    $saved = Read 'rules/layout.json' | ConvertFrom-Json
    Assert ($saved.name -ceq 'rule.name.VisualSimilarity' -and $null -eq $saved.order -and $saved.descending) 'Lost the saved rule priority, direction or label'
    Assert ((Read 'rules/tags/defaults/visual-similarity.json' | ConvertFrom-Json).name -ceq 'tag.name.visual-similarity') 'Tag rename failed'
    Assert ((Read 'Lang/tags/it_it.json') -ceq '{"tag.name.tool":"Utensili"}') 'Lost custom language'
    foreach ($id in 'en_us','zh_cn') {
        foreach ($section in 'Lang','Lang/tags','Lang/rules') { Assert (Exists "$section/$id.json") "Missing $section/$id.json" }
    }
    $edited = $pathVisual + "`n// Player override"
    Put 'scripts/visual-similarity.js' $edited
    Install
    Assert ((Read 'rules/scripts/visual-similarity.js') -ceq $edited) 'Edited path-based script overwritten'
    Passed '0.13.1 path-based upgrade, language files, edited classifier and reinstall'

    if ($ArchiveDirectory) {
        foreach ($zip in Get-ChildItem -LiteralPath $ArchiveDirectory -File -Filter 'InventoryRuleSorter-0.*.zip' | Where-Object Name -Match '0\.([1-8]\.0|9\.[01]|14\.[0-5]|15\.[01])\.zip$') {
            New-Game $zip.BaseName; [IO.Compression.ZipFile]::ExtractToDirectory($zip.FullName, (Join-Path $game 'BepInEx/plugins'))
            if (Exists 'default-tags/scripts/dynamic-tools.js') { StockTags (Read 'default-tags/scripts/dynamic-tools.js') }
            Install; Install
            if ($zip.Name -in 'InventoryRuleSorter-0.7.0.zip', 'InventoryRuleSorter-0.8.0.zip') { Assert-Visual }
            else { Assert-Default }
            Assert-StockCandidates
            foreach ($file in 'rules/tags/defaults/dynamic-tools.json','rules/tags/动态工具.json') { Assert (!(Exists $file)) "Archive upgrade left $file" }
            if ($zip.Name -eq 'InventoryRuleSorter-0.7.0.zip') { Assert-StockVisual }
            Passed $zip.Name
        }
    }
    if ($InstalledPlugin) {
        New-Game 'InstalledCopy'; [void][IO.Directory]::CreateDirectory($plugin)
        foreach ($folder in 'rules','rule-candidates','default-tags','scripts') { $path = Join-Path $InstalledPlugin $folder; if (Test-Path -LiteralPath $path) { Copy-Item -LiteralPath $path -Destination $plugin -Recurse } }
        $sourceDll = Get-Item -LiteralPath (Join-Path $InstalledPlugin 'InventoryRuleSorter.dll')
        Copy-Item -LiteralPath $sourceDll.FullName -Destination $plugin
        $beforeKinds = Active
        Assert ($beforeKinds -match '(^|,)(MaterialRecipe|VisualSimilarity)(,|$)') "Unexpected live-copy profile: $beforeKinds"
        $before = @{}
        foreach ($entry in Get-ChildItem -LiteralPath (Join-Path $plugin 'rules') -File -Recurse) {
            $relative = [IO.Path]::GetRelativePath($plugin, $entry.FullName)
            $before[$relative] = Read $relative
        }
        $settings = 'BepInEx/config/casualtiesunknown.inventoryrulesorter.cfg'
        $installedSettings = Join-Path $InstalledPlugin '../../config/casualtiesunknown.inventoryrulesorter.cfg'
        $settingsBefore = if (Test-Path -LiteralPath $installedSettings) { [IO.File]::ReadAllText($installedSettings) } else { "[Debug]`nShowGroupOutlines = true`n" }
        Write-Text (Join-Path $game $settings) $settingsBefore
        Install; Install
        Assert-Visual ($beforeKinds.Replace('MaterialRecipe','VisualSimilarity'))
        Assert-StockCandidates
        foreach ($relative in $before.Keys) {
            if ($relative.Replace('\','/') -eq 'rules/scripts/visual-similarity.js' -and $before[$relative] -cin $visual,$previousVisual) {
                Assert ((Read $relative) -ceq $visual) 'Bundled script not updated'
                continue
            }
            if ($relative.Replace('\','/') -eq 'rules/visual-similarity.json') {
                $old = $before[$relative] | ConvertFrom-Json
                $new = Read $relative | ConvertFrom-Json
                Assert-VisualTag $new
                Assert ($null -eq $new.order -and $old.descending -eq $new.descending) 'Visual priority changed'
                continue
            }
            if ($beforeKinds -ceq 'ModName,MaterialRecipe' -and (Split-Path $relative -Parent) -eq 'rules' -and
                $relative -like '*.json' -and (ConvertFrom-Json -InputObject $before[$relative]).kind -ceq 'MaterialRecipe') { continue }
            if ($relative -like '*.json' -and ($before[$relative].Contains('./scripts/') -or $before[$relative].Contains('"order"') -or $before[$relative].Contains('./rule-candidates/scripts/'))) {
                $expected = $before[$relative].Replace('./scripts/','./rules/scripts/').Replace('./rule-candidates/scripts/','./rules/scripts/') | ConvertFrom-Json -AsHashtable
                $expected.Remove('order')
                $expectedJson = $expected | ConvertTo-Json -Depth 100 -Compress
                Assert (((Read $relative | ConvertFrom-Json) | ConvertTo-Json -Depth 100 -Compress) -ceq $expectedJson) "Unexpected player JSON change: $relative"
            } else { Assert ((Read $relative) -ceq $before[$relative]) "Actual player file was changed: $relative" }
        }
        Assert ([IO.File]::ReadAllText((Join-Path $game $settings)) -ceq $settingsBefore) 'Outline setting changed'
        Passed "read-only copy of actual $($sourceDll.VersionInfo.ProductVersion) mixed installation and reinstall"
    }
    Write-Output "$passed installer scenarios passed."
} finally {
    if ((Split-Path $temp -Parent) -eq [IO.Path]::GetTempPath().TrimEnd('\','/') -and (Split-Path $temp -Leaf) -match '^InventoryRuleSorter-upgrade-[a-f0-9]{32}$' -and (Test-Path -LiteralPath $temp)) { Remove-Item -LiteralPath $temp -Recurse -Force }
}
