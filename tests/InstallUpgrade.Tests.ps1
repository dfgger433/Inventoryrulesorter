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
function Active { return @(Get-ChildItem (Join-Path $plugin 'rules') -File -Filter '*.json' | Sort-Object Name | ForEach-Object { (Get-Content $_.FullName -Raw | ConvertFrom-Json).kind }) -join ',' }
function New-Game([string]$name) {
    $script:game = Join-Path $temp $name
    $script:plugin = Join-Path $game 'BepInEx/plugins/InventoryRuleSorter'
    foreach ($path in 'BepInEx/plugins/CUCoreLib.dll','BepInEx/core/BepInEx.dll','CasualtiesUnknown_Data/Managed/Assembly-CSharp.dll') { Write-Text (Join-Path $game $path) 'fixture' }
}
function Install {
    # The fixture contains no game binary. Leave any game process outside this fixture alone.
    function Get-Process { param($Name, $ErrorAction) }
    $null = & $installer -GameRoot $game
}
function Passed([string]$name) { $script:passed++; Write-Output "PASS $name" }
function Assert-Visual([string]$expected = 'VisualSimilarity') {
    Assert ((Active) -ceq $expected) "Unexpected active rules in $game : $(Active)"
    $doc = Get-ChildItem (Join-Path $plugin 'rules') -File -Filter '*.json' |
        ForEach-Object { Read "rules/$($_.Name)" | ConvertFrom-Json } | Where-Object kind -ceq VisualSimilarity
    Assert (Exists "rules/$($doc.scriptFile)") 'Default visual script missing'
}
function Assert-Default {
    Assert-Visual 'MaterialRecipe,VisualSimilarity'
    Assert ((Read 'rules/0000-material-recipe.json') -ceq $material) 'Default material rule missing or changed'
}
function New-VersionFixture([string]$version) {
    # The Windows installer reads ProductVersion from the PE version resource.
    $project = Join-Path $temp 'version-fixtures/VersionFixture.csproj'
    $output = Join-Path $temp "version-fixtures/bin/$version"
    if (!(Test-Path -LiteralPath $project)) {
        Write-Text $project '<Project Sdk="Microsoft.NET.Sdk"><PropertyGroup><TargetFramework>net8.0</TargetFramework></PropertyGroup></Project>'
    }
    dotnet build $project -o $output "-p:InformationalVersion=$version+fixture" --nologo | Out-Host
    if ($LASTEXITCODE) { throw "Could not build version fixture $version." }
    $fixture = Join-Path $output 'VersionFixture.dll'
    Assert ([Diagnostics.FileVersionInfo]::GetVersionInfo($fixture).ProductVersion -ceq "$version+fixture") "Version fixture did not expose $version+fixture"
    return $fixture
}
try {
    [void][IO.Directory]::CreateDirectory($package)
    $packageDll = Join-Path $package 'InventoryRuleSorter.dll'
    Copy-Item -LiteralPath (New-VersionFixture '0.8.1') -Destination $packageDll
    Write-Text $installer ''
    Copy-Item -LiteralPath (Join-Path $repo 'scripts/Install.ps1') -Destination $installer -Force
    foreach ($folder in 'rules','rule-candidates') { Copy-Item -LiteralPath (Join-Path $repo $folder) -Destination $package -Recurse }
    $visual = [IO.File]::ReadAllText((Join-Path $package 'rules/scripts/visual-similarity.js'))
    $visualJson = [IO.File]::ReadAllText((Join-Path $package 'rules/0001.json'))
    $material = [IO.File]::ReadAllText((Join-Path $package 'rules/0000-material-recipe.json'))
    $previousVersionFixture = New-VersionFixture '0.8.0'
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
    Assert (!(Exists 'default-tags/dynamic-tools.json')) 'New install seeded a tag'
    $packageCandidates = @(Get-ChildItem -LiteralPath (Join-Path $package 'rule-candidates') -File -Filter '*.json' | Sort-Object Name | ForEach-Object Name) -join ','
    function Assert-StockCandidates {
        $directory = Join-Path $plugin 'rule-candidates'
        $candidates = @(Get-ChildItem -LiteralPath $directory -File -Filter '*.json' | Sort-Object Name | ForEach-Object Name) -join ','
        $scripts = @(Get-ChildItem -LiteralPath $directory -Recurse -File -Filter '*.js' | ForEach-Object Name) -join ','
        Assert ($candidates -ceq $packageCandidates) "Unexpected installed candidates: $candidates"
        Assert ($scripts -ceq 'visual-similarity.js') "Unexpected candidate scripts: $scripts"
    }
    Install; Assert-Default; Assert-StockCandidates; Passed 'fresh install and reinstall'

    $priorClassifier = @'
// A reusable recipe input can be fuel or fabric. Classify by the item's declared purpose.
function isTool(item) {
    const tags = item.tags.map(tag => tag.trim().toLowerCase());
    if (tags.includes('material')) return false;

    return item.category.trim().toLowerCase() === 'tool' || tags.includes('tool');
}
'@
    $priorVisual = $priorClassifier.TrimEnd("`r", "`n") + "`n`n" + $visual.Substring($visual.IndexOf('// Lower scores'))
    New-Game 'PriorVisual'
    Put 'rules/0001.json' ($visualJson.Replace('scripts/visual-similarity.js', 'scripts/0001.js'))
    Put 'rules/scripts/0001.js' $priorVisual
    Put 'rule-candidates/visual-similarity.json' $visualJson
    Put 'rule-candidates/scripts/visual-similarity.js' $priorVisual
    Put 'rules/tags/工具.json' '{"name":"工具","itemIds":["mytool"]}'
    Install; Assert-Visual
    foreach ($path in 'rules/scripts/0001.js', 'rule-candidates/scripts/visual-similarity.js') {
        Assert ((Read $path) -ceq $visual) "Prior bundled classifier was not updated at $path"
    }
    Assert ((Read 'rules/tags/工具.json') -ceq '{"name":"工具","itemIds":["mytool"]}') 'Player tool tag was overwritten'
    Passed 'upgrade prior bundled classifier and preserve tool override'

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
        $score = if ($case -ceq 'EditedScript080') { $visual + "`n// player edit" } else { $visual.TrimEnd("`r", "`n") }
        Put 'rules/0001.json' $json
        Put "rules/$script" $score
        Install; Install
        if ($case -cin 'Stock080', 'Saved080', 'CustomTag080') { Assert-Default }
        elseif ($case -ceq 'AlreadyMaterial080') {
            Assert-Visual 'MaterialRecipe,VisualSimilarity'
            Assert ((Read 'rules/0000-material-recipe.json') -ceq $customMaterial) 'Player material rule was overwritten'
        } elseif ($case -ceq 'Mixed080') { Assert-Visual 'ModName,VisualSimilarity' }
        else { Assert-Visual }
        Assert ((Read 'rules/0001.json') -ceq $json -and (Read "rules/$script") -ceq $score) "Visual rule changed in $case"
        if ($case -ceq 'CustomTag080') { Assert ((Read 'rules/tags/工具.json') -ceq $playerTag) 'Tool override was overwritten' }
        if ($case -cin 'Mixed080', 'HiddenStage080') { Assert ((Read 'rules/0000-other.json') -ceq $mod) 'Player priority was overwritten' }
        Passed $case
    }

    New-Game 'ExistingMaterialCandidate'; Put 'rule-candidates/material-recipe.json' $material
    Install; Assert-Default; Assert-StockCandidates
    Put 'rule-candidates/material-recipe.json' $customMaterial; Install
    Assert ((Read 'rule-candidates/material-recipe.json') -ceq $customMaterial) 'Player material candidate was overwritten'
    Passed 'old stock and custom same-name material candidates'

    New-Game 'OnlyIDs'; Put 'rules/0007.json' $stockId; Put 'rules/0020.json' '{"name":"按物品 ID 聚拢","kind":"IdCluster","descending":false}'
    Put 'rules/scripts/visual-similarity.js' $customVisual; Install; Assert-Default
    Assert ((Read 'rules/scripts/visual-similarity.js') -ceq $customVisual) 'Unattached script overwritten'; Passed 'ID-only upgrade and occupied script path'

    foreach ($body in $oldTag, $tag) {
        New-Game ('Saved-' + $body.Length); StockTags $body; Install
        foreach ($file in @($knownTags.Keys) + 'default-tags/scripts/dynamic-tools.js','rules/scripts/tag-0007.js') { Assert (!(Exists $file)) "Retired tag file remains: $file" }
        Passed "retired saved and shipped tag ($($body.Length) characters)"
    }

    New-Game 'EditedTag'; StockTags $tag; Put 'rules/scripts/tag-0007.js' ($tag + "`n// edited")
    Put 'rules/0042.json' $stockId; Put 'rule-candidates/0005.json' '{"name":"玩家","kind":"Id","descending":true}'; Install
    Assert ((Read 'rules/scripts/tag-0007.js') -ceq ($tag + "`n// edited") -and (Exists 'rules/tags/动态工具.json')) 'Edited tag lost'
    Assert (!(Exists 'default-tags/dynamic-tools.json') -and (Exists 'rule-candidates/0005.json')) 'Wrong candidate or default tag cleanup'; Passed 'edited same-name definition and custom ID candidate'

    New-Game 'UsedDefault'; Put 'default-tags/dynamic-tools.json' $knownTags['default-tags/dynamic-tools.json']; Put 'default-tags/scripts/dynamic-tools.js' $tag
    Put 'rules/0007.json' '{"kind":"Group","groups":[{"name":"nested","scriptFile":"scripts/my.js"}]}'
    Put 'rules/scripts/my.js' 'function matches(it, ctx) { return ctx.group("\u52a8\u6001\u5de5\u5177"); }'; Install
    Assert ((Exists 'default-tags/dynamic-tools.json') -and (Exists 'default-tags/scripts/dynamic-tools.js')) 'Referenced default tag lost'; Passed 'only default definition used via escaped JS literal'

    New-Game 'UsedPlayer'; StockTags $tag
    Put 'rule-candidates/players.json' '{"kind":"Group","groups":[{"name":"按自定义标签","match":{"CustomTag":["动态工具"]}}]}'
    Install; Assert ((Exists 'rules/tags/动态工具.json') -and !(Exists 'default-tags/dynamic-tools.json')) 'Shadowed/active definitions confused'; Passed 'saved tag used by a candidate'

    New-Game 'Shared'; StockTags $tag; Put 'rules/tags/另一个.json' '{"name":"另一个","scriptFile":"scripts/./tag-0007.js"}'
    Install; Assert (!(Exists 'rules/tags/动态工具.json') -and (Exists 'rules/scripts/tag-0007.js')) 'Shared rule script lost'; Passed 'shared script with alternate relative spelling'

    foreach ($score in $oldVisual, $customVisual) {
        New-Game ('SingleVisual-' + $score.Length); Put 'rules/0001.json' $mod
        $originalJson = $visualJson.Replace('scripts/visual-similarity.js','scripts/0002.js'); Put 'rules/0002.json' $originalJson; Put 'rules/scripts/0002.js' $score
        Install; Assert-Visual; Assert ((Read 'rules/0002.json') -ceq $originalJson) 'Visual rule rewritten'
        $expected = if ($score -ceq $oldVisual) { $visual } else { $score }
        Assert ((Read 'rules/scripts/0002.js') -ceq $expected) 'Wrong visual script after upgrade'; Install; Assert-Visual; Passed "single visual with stock ModName ($($score.Length) characters)"
    }

    New-Game 'Mixed'; Put 'rules/0001.json' $mod; Put 'rules/0002.json' $stockId
    $customRule = '{"kind":"Weight","name":"player", "descending":true}'; Put 'rules/0003.json' $customRule
    Put 'rules/0004.json' $visualJson; Put 'rules/scripts/visual-similarity.js' $customVisual; Install
    Assert ((Active) -eq 'ModName,Weight,VisualSimilarity' -and (Read 'rules/0003.json') -ceq $customRule -and (Read 'rules/scripts/visual-similarity.js') -ceq $customVisual) 'Custom rule or order changed'; Passed 'mixed profile retaining custom JSON and priority'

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
        $expected = if ($edited) { $score070 } else { $visual }
        foreach ($folder in 'rules','rule-candidates') {
            foreach ($name in 'visual-similarity','0042') {
                Assert ((Read "$folder/$name.json") -ceq $visualJson.Replace('scripts/visual-similarity.js',"scripts/$name.js")) "Rule changed: $folder/$name"
                Assert ((Read "$folder/scripts/$name.js") -ceq $expected) "Unexpected 0.7.0 migration: $folder/$name (edited=$edited)"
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
    Assert ((Read 'rules/scripts/0002.js') -ceq $visual) '0.7.0 numbered score failed to upgrade'
    Assert ((Read 'rule-candidates/0005.json') -ceq $stockId -and (Exists 'rules/tags/动态工具.json')) '0.7.0 player candidate or tag removed'
    Passed '0.7.0 player priorities and stock-looking candidate/tag preserved'

    if ($ArchiveDirectory) {
        foreach ($zip in Get-ChildItem -LiteralPath $ArchiveDirectory -File -Filter 'InventoryRuleSorter-0.*.zip' | Where-Object Name -Match '0\.[1-8]\.0\.zip$') {
            New-Game $zip.BaseName; [IO.Compression.ZipFile]::ExtractToDirectory($zip.FullName, (Join-Path $game 'BepInEx/plugins'))
            if (Exists 'default-tags/scripts/dynamic-tools.js') { StockTags (Read 'default-tags/scripts/dynamic-tools.js') }
            Install; Install
            if ($zip.Name -eq 'InventoryRuleSorter-0.7.0.zip') { Assert-Visual }
            else { Assert-Default }
            Assert-StockCandidates
            foreach ($file in 'default-tags/dynamic-tools.json','rules/tags/动态工具.json') { Assert (!(Exists $file)) "Archive upgrade left $file" }
            if ($zip.Name -eq 'InventoryRuleSorter-0.7.0.zip') {
                foreach ($folder in 'rules','rule-candidates') { Assert ((Read "$folder/scripts/visual-similarity.js") -ceq $visual) "0.7.0 archive score not upgraded: $folder" }
            }
            Passed $zip.Name
        }
    }
    if ($InstalledPlugin) {
        New-Game 'InstalledCopy'; [void][IO.Directory]::CreateDirectory($plugin)
        foreach ($folder in 'rules','rule-candidates','default-tags') { $path = Join-Path $InstalledPlugin $folder; if (Test-Path -LiteralPath $path) { Copy-Item -LiteralPath $path -Destination $plugin -Recurse } }
        $sourceDll = Get-Item -LiteralPath (Join-Path $InstalledPlugin 'InventoryRuleSorter.dll')
        Copy-Item -LiteralPath $sourceDll.FullName -Destination $plugin
        Assert-Visual 'ModName,VisualSimilarity'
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
        Assert-Visual 'ModName,VisualSimilarity'
        Assert-StockCandidates
        foreach ($relative in $before.Keys) { Assert ((Read $relative) -ceq $before[$relative]) "Actual player file was changed: $relative" }
        Assert ([IO.File]::ReadAllText((Join-Path $game $settings)) -ceq $settingsBefore) 'Outline setting changed'
        Passed "read-only copy of actual $($sourceDll.VersionInfo.ProductVersion) mixed installation and reinstall"
    }
    Write-Output "$passed installer scenarios passed."
} finally {
    if ((Split-Path $temp -Parent) -eq [IO.Path]::GetTempPath().TrimEnd('\','/') -and (Split-Path $temp -Leaf) -match '^InventoryRuleSorter-upgrade-[a-f0-9]{32}$' -and (Test-Path -LiteralPath $temp)) { Remove-Item -LiteralPath $temp -Recurse -Force }
}
