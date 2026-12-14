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
    if (!(Test-Path -LiteralPath (Join-Path $GameRoot $file) -PathType Leaf)) { throw "Missing game or dependency file: $file" }
}
if ($Build) { & (Join-Path $PSScriptRoot 'Build.ps1') -GameRoot $GameRoot -Configuration $Configuration }
if (Get-Process -Name CasualtiesUnknown -ErrorAction SilentlyContinue) { throw 'Close the game before installation.' }
$modRule = 'mod-name.json'
$legacyVisualScript = 'scripts/visual-similarity.js'
$visualScript = "rules/$legacyVisualScript"
$visualRule = 'visual-similarity.json'
$packageRules = @("rules/$modRule", "rules/$visualRule", 'rules/enabled.json',
    'rules/custom-names.json', 'rules/scripts/custom-names.json',
    'rules/item-id.json', 'rules/id-cluster.json', 'rules/id-similarity.json')
$defaults = 'rules/tags/defaults'
foreach ($tag in 'material', 'tool', 'equipment', 'container', 'liquid-container', 'fallback', 'vanilla', 'other', 'visual-similarity') {
    $packageRules += "$defaults/$tag.json", "rules/scripts/$tag.js"
}
foreach ($file in @('InventoryRuleSorter.dll', 'InventoryContainerSorter.dll') + $packageRules) {
    if (!(Test-Path -LiteralPath (Join-Path $source $file) -PathType Leaf)) { throw "Missing package file $file in $source. Run Build.ps1 or pass -Build." }
}
if (Test-Path -LiteralPath (Join-Path $source 'scripts')) { throw 'Unexpected root scripts/ in package. Rebuild before installing.' }
foreach ($folder in 'rule-candidates', 'default-tags') {
    if (Test-Path -LiteralPath (Join-Path $source $folder)) { throw "Unexpected legacy directory in package: $folder" }
}
foreach ($file in [IO.Directory]::EnumerateFiles((Join-Path $source 'rules'), '*', [IO.SearchOption]::AllDirectories)) {
    $relative = [IO.Path]::GetRelativePath($source, $file).Replace('\', '/')
    if ($relative -cnotin $packageRules) { throw "Unexpected package file $relative in $source. Run Build.ps1 or pass -Build." }
}
$activeDir = Join-Path $destination 'rules'
$candidateDir = Join-Path $destination 'rule-candidates'
$legacyTagDir = Join-Path $destination 'default-tags'
$defaultDir = Join-Path $destination $defaults
$hasSavedRules = Test-Path -LiteralPath $activeDir -PathType Container
$manifest = Join-Path $activeDir 'enabled.json'
$hasManifest = [IO.File]::Exists($manifest)
foreach ($dir in $destination, $candidateDir, $activeDir, (Join-Path $activeDir 'scripts'), (Join-Path $candidateDir 'scripts'),
    $legacyTagDir, (Join-Path $legacyTagDir 'scripts'), (Join-Path $activeDir 'tags'), $defaultDir) {
    if ([IO.Directory]::Exists($dir) -and (Get-Item -LiteralPath $dir -Force).LinkType) { throw "Cannot migrate linked directory: $dir" }
}
# FileVersion is 1.0.0.0 in historical builds; ProductVersion contains the actual SemVer.
$previousDll = Join-Path $destination 'InventoryRuleSorter.dll'
$migrateLegacyProfile = ![IO.File]::Exists($previousDll)
$version = $null
if (!$migrateLegacyProfile) {
    $version = [Diagnostics.FileVersionInfo]::GetVersionInfo($previousDll).ProductVersion
    $migrateLegacyProfile = $version -match '^(\d+\.\d+\.\d+)(?:[.+-]|$)' -and [version]$Matches[1] -lt [version]'0.7.0'
}
$stockModBytes = [IO.File]::ReadAllBytes((Join-Path $source "rules/$modRule"))
$stockVisualRule = [IO.File]::ReadAllText((Join-Path $source "rules/$visualRule"))
$stockVisualDoc = ConvertFrom-Json -AsHashtable -InputObject $stockVisualRule
$stockTag = ConvertFrom-Json -AsHashtable -InputObject ([IO.File]::ReadAllText((Join-Path $source "$defaults/$visualRule")))
if ($stockTag.kind -cne 'VisualSimilarity' -or $stockTag.scriptFile -cne "./$visualScript" -or
    $stockVisualDoc.kind -cne 'VisualSimilarity' -or $stockVisualDoc.customTag -cne $stockTag.scriptFile) {
    throw 'Rebuild the package with the stock VisualSimilarity rule.'
}

# Fingerprints include the complete JS (including the layout in both historical graph versions).
# The package and Save() can use different line endings or omit the final newline.
function Get-TextHash([string]$text) {
    $bytes = [Text.Encoding]::UTF8.GetBytes($text.Replace("`r`n", "`n").TrimEnd("`r", "`n"))
    $sha = [Security.Cryptography.SHA256]::Create()
    try { return [BitConverter]::ToString($sha.ComputeHash($bytes)).Replace('-', '') } finally { $sha.Dispose() }
}
$tagHashes = @(
    'CF3BFB08A7DAAF27020CEC32B62931669C1F87DBBFED99F6CF493B196F4C7EE2', # 0.6.0
    'CA31DC52D0FF845F6008E8222F88A8F49C8E5406280281FDAB36FF1678ED88FE', # 0.5.0
    '0A9D825CB30039F84A341099470DA1644C8BCF13E1E4776FA112F34CA02A974A', # 0.3/0.4
    'FBE39E0BB8B56EEC4C880F8B806D4E39B9E34757C96923EA0E6553A79B610B57'  # earlier graph
)
$previousVisualHash = '367025AEB5427C7FEE3F709A166D4F6F87E58B64533D9AC90C38B90F780536BB' # 0.13.1 path-based classifier
$visualHashes = @(
    $previousVisualHash
    '3585707230E3983A10FBEAA175E867D818A9F9C1D0C77D9AF099DBA03A8FA277', # 0.8.6 / 0.9.x name-based classifier
    '6A878504D60979A594AAC67E1DA1AAE92FF7A1FCD8D09118C9D09CAD64BF918A', # vanilla purpose groups preset
    '333B5443139BA4FBC79BCAB40D9674EB473956E372D083E3ADD438F38FE3A2D1', # recipe dependency groups preset
    '381AF659B9FEE399B7367A23F90947E734CE2DA3260F0693CBFB0BDE1F185D47', # first-tier material preset
    '496E8330E9D6A41F9BDE9F852A4051201B0BAFDC8C2445CA4A80BCCEC944159B', # tag-based 0.8.0/0.8.1 preset
    '0BA296E9F583DE68180150E21151DC4AEFA87BB1C37A709AF8A691D2404CE5EA', # prior isTool preset
    'EF4AC60246A7B01EE15E0DC22D47583CAB612398A4F0E63CC83BA472CB319335', # v0.7.0 active and candidate score
    '857852F4EB6702EDDCC9CF3BB93690C47F9115326476B19AD0617BE3D4ABF9BC',
    '58ABF67557E4044E5F3673AA4DAE1810BD75EA074E246B44F050B5C5F695F659'
)
$stockVisualPath = Join-Path $source $visualScript
$stockVisualHash = Get-TextHash ([IO.File]::ReadAllText($stockVisualPath))
# Recognize old named presets independently of their current label.
$legacyCandidates = @{
    'item-id.json' = '8DC9920BCFE2DF533CBE1210DA49AB8260F0AE930714433E01433C1334E16CE2'
    'id-cluster.json' = '99AB01B22CFF10020AC958A96F545308F9D9BA6EEA85EF07CB3A712D1985941B'
    'id-similarity.json' = '9DB16086A42CFD92CEA70E96D675B4ABAC52A2C779D8623B1EA9B26EBE6CB516'
}
# Recognize unchanged files from older packages, including builds with reused numbers.
$retiredCandidates = @{
    '0001.json' = '116B17A53A13B79519F016AB067CDFD5EAC391DB7EB174C0756D74B988525E25'
    '0002.json' = 'DDBD7E519ADB6D71AE0DB1F4A20710A4FD4D55087A2C2774C2E1E4AF817F66D0'
    '0003.json' = '980DF6F4189959EFE1D2BD8CAEC0811B58A88AB40E67A1218BCEF06F53E7822E'
    '0004.json' = '91487132A7398E2C26B8838176541F807981E644FAB5C0371AFC5D208F7F50DF'
    '0005.json' = '8DC9920BCFE2DF533CBE1210DA49AB8260F0AE930714433E01433C1334E16CE2'
    '0006.json' = '78092A7828096C865F0EFA53C5377FB00D0961FA78C5C8F1BDF74EC9A9E084F1'
    '0007.json' = '2486BA4553628A478D05C40FE919C9EFEFD80A6829421A9EC5EC7C3A20F8BA0A'
    '0008.json' = '99B60D07A48CA98479E5E9F052FF1476EA7B257E66960CBCE20879B4A550D66C'
    '0009.json' = '75346CEB35FBCCC5EC70CDE3B1CC30AC811DAF04DB3DC45F9470F503343D31D0'
    '0010.json' = '18EFCBC0F8E09410BDA97BD9E776527EED5B7FB2A727AB98ACF9550C72B166BC'
    '0011.json' = 'AC0F90EE1E67EE1716C70B3B59AD3A9202E083AA3EBEE7A055FB374FDF0EB8E0', '5B2B0BC436A9AFAB36752A0AE29426FCB0B6F5D49C0190B85D08F65BF5CF83AA'
    '0012.json' = '88856C7188770A9BBA6D9781785EAD34F0DF03EC86C515ADBEF187D20818EE65', 'AFD27E8CD7EE94B1A8776843E1729A021E1D3D8DECE3CB0EB29232632F8BB32D', 'A7B4F8E84A48872DCCBCF86B9195E1F8DFBF73DF405334587A259DB650D48E44'
    '0013.json' = '1E8940C6408B6D7A808CF33EA862B5847C45A5F9B145529519FB5019116D2DD5', '4A673354CC44FA80571A5650A8D6C99C4B0DE088D70FDBD9CA9EF3C896DCC298'
    '0014.json' = '43258A3D33AB90C322D8F20A0C0352242C5B58676E8A9D0C99D46B3A83B4BE61', 'A8589BE44D806C931E6403690CFA940908E0D5A2E9544CD90C57D45DA424ACD3'
    '0015.json' = 'DD3734E97C0A4B57D9242E986EE54131B6A25A650346F0C673760C66BF63EA6F', '080A2D8358514F49AB8B0A14087FE1DAA5228841E490D1599E18C8D0282D70D4'
    '0016.json' = '53694BF974671F12E7BBAB9CDCEB63F517B85486AA88763BCA4897EBF7FC55D2'
    '0017.json' = '4D2B5E26CC612073A1EA9A388A95669836C89CCD4AA255F0ECBFDBC078EF52FF'
    '0018.json' = '1E62BE6DB97C1934596885FDB2A7001378D921B11F454AF92B505CCC1992DAE8'
    '0019.json' = '27DAF4F4C7CEC35A28F3B7363E637CFE41F7B221CC333287EF0A3E4670C1C176'
    '0020.json' = '38AAB2535197CE50EC908019C24ADC81F5CE94FA3994A110983401D35119D002'
    '0021.json' = '4A2B9CBE52F4D36877BDDF9401508816AFED98CA3BAF49D1A3D012D842E8D9F9'
    '0022.json' = 'E862E1F460880EDFE6E5FE0CD0C2F91B80F715AD71279524F44DF1EF77DA69BB'
    '0023.json' = '47280F007F3FEAAC5EB40F6A33050F4CE28062B70A602F9CB2DC2D13CED49922', '6A5EE92BD9A5693492B21071ACA09BCD47FE7B948C87504FDBD7A2ADA8416A77'
    '0024.json' = '501190765B94505D946A0B8D4C9B3CFEFFD5737734797C80A4B26BA06F5289FF', 'F673C8B55828489DF8DBF77E0F3BAE09E488AA85B357F417379EFA02ED6D49AB'
    '0025.json' = '99AB01B22CFF10020AC958A96F545308F9D9BA6EEA85EF07CB3A712D1985941B'
    '0026.json' = '204BE7DA76B440EFFACCEBC61356839CC298F5C47327295005642507B659445A', '9DB16086A42CFD92CEA70E96D675B4ABAC52A2C779D8623B1EA9B26EBE6CB516'
    '0027.json' = '066394246092217C2C5041655DAE666A73D2A4C7573109CBEEF3DBB1D9D145C0'
}
$retiredScripts = @{
    'scripts/cutting-and-hammering.js' = '1CFAD447CB4DFD72AF50360F51105A786C0A9C8DED1CE10631C0FB308EA659AB', '70CA2347A81D1654B2EDDE3B19379739E8BE25C5050E868B13B79C8D35DDCD3C'
    'scripts/pure-materials.js' = '86E7E383AD6338E0DD05E3270D75A5D2BBF3B1924A098025AC732090D4306A83'
    'scripts/pure-tools.js' = 'E4A1E7A110E11EBF4D374F6253B770A8B0EB391BC1D02BB7471D70F861BBFF93'
}
$tagName = '动态工具'
$oldRuleNames = @{ Category = '物品类别'; EquipmentSlot = '装备槽位'; ModName = '来源模组'; Name = '显示名称'; Id = '物品 ID'; IdCluster = '按物品 ID 聚拢'; IdSimilarity = '物品 ID 相似度' }
$oldValues = @{
    Category = 'container custom drug food medical tool trash unobtainable utility water'
    EquipmentSlot = 'arms back balaclava bandolier belt blindfold eyes feet hands hat knees mouth neck outertorso thigh thighback torso torsofront wraps'
}
function Get-StockKind($doc) {
    if ($doc.kind -isnot [string] -or !$oldRuleNames.ContainsKey($doc.kind)) { return }
    $kind = $doc.kind
    if ($doc.kind -cnotin $oldRuleNames.Keys -or $doc.name -cne $oldRuleNames[$kind] -or $doc.descending -isnot [bool] -or $doc.descending) { return }
    if ($oldValues.ContainsKey($kind)) {
        if ($doc.Count -eq 4 -and $doc.orderedValues -is [array] -and
            (ConvertTo-Json -InputObject $doc.orderedValues -Compress) -ceq (ConvertTo-Json -InputObject ($oldValues[$kind] -split ' ') -Compress)) { return $kind }
    } elseif ($doc.Count -eq 3) { return $kind }
}

# Legacy default tags use their old directory for local scripts until their references are migrated.
$documents = @(foreach ($folder in 'rules', 'rules/tags', 'rule-candidates', 'default-tags') {
    # A unified library can contain disabled, incomplete definitions. Never reinterpret it as a legacy profile.
    if ($hasManifest -and $folder -in 'rules','rules/tags') { continue }
    $scriptRoot = if ($folder -eq 'rules/tags') { $activeDir } else { Join-Path $destination $folder }
    $directory = Join-Path $destination $folder
    if (![IO.Directory]::Exists($directory)) { continue }
    $paths = [IO.Directory]::GetFiles($directory, '*.json')
    [Array]::Sort($paths, [StringComparer]::OrdinalIgnoreCase)
    foreach ($path in $paths) {
        if ($folder -in 'rules','rule-candidates' -and [IO.Path]::GetFileName($path) -eq 'custom-names.json') { continue }
        if ($folder -eq 'default-tags' -and (Get-Item -LiteralPath $path -Force).LinkType) { throw "Cannot migrate linked tag: $path" }
        $doc = ConvertFrom-Json -AsHashtable -InputObject ([IO.File]::ReadAllText($path))
        $base = if ($folder -eq 'default-tags' -and $doc.scriptFile -cmatch '^\./((rules|rule-candidates)/)?scripts/') { $destination } else { $scriptRoot }
        [pscustomobject]@{ Path = $path; Folder = $folder; Root = $base; Doc = $doc; StockKind = if ($migrateLegacyProfile) { Get-StockKind $doc } }
    }
})
$idKinds = 'Id', 'IdCluster', 'IdSimilarity'
function Get-RuleOrder($doc) {
    if ($doc.order -is [long] -or $doc.order -is [int]) {
        if ($doc.order -ge [int]::MinValue -and $doc.order -le [int]::MaxValue) { return [long]$doc.order }
    }
    return [long][int]::MaxValue + 1
}
# The files were already ordered by ordinal, case-insensitive filename; use that to break ties.
$active = @($documents | Where-Object Folder -eq 'rules' | Sort-Object -Stable -Property { Get-RuleOrder $_.Doc })
$signature = ($active | ForEach-Object { [string]$_.StockKind }) -join ','
$fullDefault = $signature -in 'Category,EquipmentSlot,ModName,Name,Id', 'Category,EquipmentSlot,ModName,IdSimilarity,Name,Id'
$onlyOldIds = $active.Count -gt 0 -and @($active | Where-Object { $_.StockKind -notin $idKinds }).Count -eq 0
$seedDefaults = !$hasSavedRules -or ($migrateLegacyProfile -and ($fullDefault -or $onlyOldIds))
# A player who added a visual stage to stock stages already has their own rule and script path.
# Keep that stage, including custom weights, and discard the superseded stock priorities.
$visualWithStock = @($active | Where-Object { $_.Doc.kind -eq 'VisualSimilarity' }).Count -eq 1 -and
    @($active | Where-Object { !$_.StockKind -and $_.Doc.kind -ne 'VisualSimilarity' }).Count -eq 0

# Map absolute paths to replacement bytes (null means delete). Apply the config together, so
# a locked file cannot leave a half-converted default profile on the next installer run.
$changes = [ordered]@{}
foreach ($rule in $documents) {
    if (($rule.Folder -eq 'rules' -and ($fullDefault -or ($visualWithStock -and $rule.StockKind))) -or
        ($rule.Folder -eq 'rules' -and $rule.StockKind -in $idKinds)) { $changes[$rule.Path] = $null }
}

function Resolve-ScriptFile([string]$directory, [string]$relative) {
    if (![string]::IsNullOrWhiteSpace($relative)) {
        if ($relative -cmatch '^\./(?:rules|rule-candidates)/scripts/[^/:\\]+\.js$') { $directory = $destination }
        $path = [IO.Path]::GetFullPath([IO.Path]::Combine($directory, $relative))
        if ($path.StartsWith($directory + [IO.Path]::DirectorySeparatorChar, [StringComparison]::OrdinalIgnoreCase)) { return $path }
    }
}
# Save() could renumber the old rule. Match its stock fields independently of formatting.
function Test-StockMaterialRule($doc) {
    return @($doc.Keys | Where-Object { $_ -cnotin 'name', 'kind', 'descending', 'order' }).Count -eq 0 -and
        $doc.name -ceq '材料配方分组' -and $doc.kind -ceq 'MaterialRecipe' -and
        $doc.descending -is [bool] -and $doc.descending
}

# References can occur inside a group, a per-tag file or legacy tags/definitions.json.
function Get-References($node, [string]$directory) {
    if ($node -is [Collections.IDictionary]) {
        foreach ($key in $node.Keys) {
            $value = $node[$key]
            switch ($key) {
                'scriptFile' { if ($value -is [string]) { [pscustomobject]@{ Path = Resolve-ScriptFile $directory $value; Text = $null } } }
                'script'     { if ($value -is [string]) { [pscustomobject]@{ Path = $null; Text = $value } } }
                'CustomTag'  { if ($tagName -in $value) { [pscustomobject]@{ Path = $null; Text = $tagName } } }
                default      { Get-References $value $directory }
            }
        }
    } elseif ($node -is [array]) { foreach ($child in $node) { Get-References $child $directory } }
}
function Test-RetiredCandidateScript([string]$path, [switch]$AllowMissing) {
    $relative = [IO.Path]::GetRelativePath($candidateDir, $path).Replace('\', '/')
    if (!$retiredScripts.ContainsKey($relative)) { return $false }
    if (![IO.File]::Exists($path)) { return $AllowMissing.IsPresent }
    return (Get-TextHash ([IO.File]::ReadAllText($path))) -in $retiredScripts[$relative]
}
foreach ($entry in $documents | Where-Object Folder -eq 'rule-candidates') {
    $name = [IO.Path]::GetFileName($entry.Path)
    if (!$retiredCandidates.ContainsKey($name) -or
        (Get-TextHash ([IO.File]::ReadAllText($entry.Path))) -notin $retiredCandidates[$name]) { continue }
    $references = @(Get-References $entry.Doc $entry.Root | Where-Object Path)
    # A partially removed stock candidate may point at a script that is already gone.
    if (@($references | Where-Object { !(Test-RetiredCandidateScript $_.Path -AllowMissing) }).Count -eq 0) { $changes[$entry.Path] = $null }
}
function Test-TagMention([string]$text) {
    # JS also permits fixed string literals to use Unicode escapes, escaped newlines and
    # single-character escapes. Keep the definition on any mention in a surviving script.
    $decoded = [regex]::Replace($text, '\\u(?:\{([a-fA-F0-9]{1,6})\}|([a-fA-F0-9]{4}))', {
        param($match)
        $number = [Convert]::ToInt32(($match.Groups[1].Value + $match.Groups[2].Value), 16)
        if ($number -le 65535) { return [string][char]$number }
        return $match.Value
    })
    return ($decoded -replace '\\(?:\r\n|[\r\n\u2028\u2029])', '' -replace '\\', '').Contains($tagName)
}
$scriptUsers = @{}
$stockTags = @()
$playerHasTag = $false
$tagIsUsed = $false
foreach ($entry in $documents) {
    $doc = $entry.Doc
    $isTag = $entry.Folder -in 'rules/tags','default-tags'
    if ($migrateLegacyProfile -and $isTag -and ($doc.name -eq $tagName -or $doc.Contains($tagName))) {
        if ($entry.Folder -eq 'rules/tags') { $playerHasTag = $true }
        if ($doc.name -ceq $tagName -and $doc.Count -eq 2) {
            $scriptPath = Resolve-ScriptFile $entry.Root $doc.scriptFile
            $text = if ($scriptPath -and [IO.File]::Exists($scriptPath)) { [IO.File]::ReadAllText($scriptPath) } else { $doc.script }
            if ($text -is [string] -and (Get-TextHash $text) -in $tagHashes) {
                $stockTags += [pscustomobject]@{ Entry = $entry; Script = $scriptPath }
            }
        }
    }
    foreach ($reference in Get-References $doc $entry.Root) {
        $text = $reference.Text
        if ($reference.Path) {
            $path = $reference.Path
            $scriptUsers[$path] = @($scriptUsers[$path] | Where-Object { $_ }) + $entry
            if ([IO.File]::Exists($path)) { $text = [IO.File]::ReadAllText($path) }
        }
        if (!$changes.Contains($entry.Path) -and $text -and (Test-TagMention $text)) { $tagIsUsed = $true }
    }
}
foreach ($tag in $stockTags) {
    # The saved definition shadows the shipped one. If either is the sole definition used by
    # another rule/tag (including a candidate), that definition and its source must survive.
    if (!$tagIsUsed -or ($playerHasTag -and $tag.Entry.Folder -eq 'default-tags')) { $changes[$tag.Entry.Path] = $null }
}
foreach ($tag in $stockTags) {
    if ($tag.Script -and $changes.Contains($tag.Entry.Path) -and
        @($scriptUsers[$tag.Script] | Where-Object { !$changes.Contains($_.Path) }).Count -eq 0) { $changes[$tag.Script] = $null }
}
$stockScripts = @{}
# Include the bundled names even when a player has detached the script from the profile.
$visualPaths = @($scriptUsers.Keys) + (Join-Path $candidateDir $legacyVisualScript)
if (!$hasManifest) { $visualPaths += Join-Path $activeDir $legacyVisualScript }
foreach ($path in $visualPaths | Select-Object -Unique) {
    # Save() numbers scripts; the filename does not indicate whether the player edited it.
    if (![IO.File]::Exists($path) -or @($scriptUsers[$path] | Where-Object { $_ -and
        ($_.Folder -notin 'rules','rule-candidates' -or $_.Doc.kind -cne 'VisualSimilarity' -or
        $_.Doc.scriptFile -isnot [string] -or $_.Doc.Contains('script') -or $_.Doc.Contains('customTag') -or
        @($_.Doc.Keys | Where-Object { $_ -cnotin 'name','kind','descending','order','scriptFile' }).Count -gt 0) }).Count -gt 0) { continue }
    $hash = Get-TextHash ([IO.File]::ReadAllText($path))
    if ($hash -eq $stockVisualHash -or $hash -in $visualHashes) { $stockScripts[$path] = $true }
}
foreach ($relative in $retiredScripts.Keys) {
    $path = Join-Path $candidateDir $relative
    if ((Test-RetiredCandidateScript $path) -and
        @($scriptUsers[$path] | Where-Object { $_ -and !$changes.Contains($_.Path) }).Count -eq 0) { $changes[$path] = $null }
}
function Set-StockVisualRule([string]$rulePath, $replacedDoc = $null) {
    $doc = ConvertFrom-Json -AsHashtable -InputObject $stockVisualRule
    if ($null -ne $replacedDoc) {
        if ($replacedDoc.Contains('order')) { $doc.order = $replacedDoc.order }
        else { $doc.Remove('order') }
    }
    $changes[$rulePath] = [Text.Encoding]::UTF8.GetBytes((ConvertTo-Json -InputObject $doc) + [Environment]::NewLine)
}
if ($seedDefaults) {
    $changes[(Join-Path $activeDir $modRule)] = $stockModBytes
    Set-StockVisualRule (Join-Path $activeDir $visualRule)
}

# Match exact stock content even after Save() renumbered the profile. Candidate cleanup
# is independent of the active stages because the package supplies a new visual candidate.
foreach ($entry in $documents | Where-Object Folder -eq 'rule-candidates') {
    if (Test-StockMaterialRule $entry.Doc) { $changes[$entry.Path] = $null }
}
$survivingActive = @($active | Where-Object { !$changes.Contains($_.Path) })
$stockMaterial = @($survivingActive | Where-Object { Test-StockMaterialRule $_.Doc })
if ($stockMaterial.Count -gt 0) {
    $activeVisual = @($survivingActive | Where-Object { $_.Doc.kind -eq 'VisualSimilarity' })
    if ($activeVisual.Count -eq 0) {
        # Keep the old stage's filename and order so surrounding priorities do not move.
        Set-StockVisualRule $stockMaterial[0].Path $stockMaterial[0].Doc
        foreach ($entry in $stockMaterial | Select-Object -Skip 1) { $changes[$entry.Path] = $null }
    } else {
        $stockVisualSeen = $false
        $retainedMaterial = $false
        for ($i = 0; $i -lt $survivingActive.Count; $i++) {
            $entry = $survivingActive[$i]
            $doc = $entry.Doc
            if ($doc.kind -eq 'VisualSimilarity' -and $doc.scriptFile -is [string]) {
                $path = Resolve-ScriptFile $activeDir $doc.scriptFile
                if ($path -and $stockScripts.ContainsKey($path)) { $stockVisualSeen = $true }
            }
            if (!(Test-StockMaterialRule $doc)) { continue }
            $next = if ($i + 1 -lt $survivingActive.Count) { $survivingActive[$i + 1].Doc }
            $nextPath = if ($next.kind -eq 'VisualSimilarity' -and $next.scriptFile -is [string]) {
                Resolve-ScriptFile $activeDir $next.scriptFile
            }
            # A later visual stage only replaces the material stage at this priority when adjacent.
            if ($stockVisualSeen -or ($nextPath -and $stockScripts.ContainsKey($nextPath))) { $changes[$entry.Path] = $null }
            else { $retainedMaterial = $true }
        }
        if ($retainedMaterial) {
            Write-Warning 'Kept the standalone material recipe stage to preserve your current rule order or custom visual script. To combine these stages, use the bundled VisualSimilarity candidate in the editor.'
        }
    }
}
# Convert only known, unedited scorers. Never detach a rule from player-edited JS.
foreach ($path in $stockScripts.Keys) {
    foreach ($entry in $scriptUsers[$path]) {
        $doc = $entry.Doc
        $doc.Remove('scriptFile')
        $doc['customTag'] = $stockTag.scriptFile
        $target = $entry.Path
        if ($doc.name -ceq '视觉同类相邻（JS）') {
            $doc.name = $stockVisualDoc.name
            $namedPath = Join-Path $activeDir $visualRule
            if ($entry.Folder -eq 'rules' -and $survivingActive.Count -eq 1 -and
                [IO.Path]::GetFileName($entry.Path) -match '^\d+\.json$' -and ![IO.File]::Exists($namedPath) -and
                !$doc.Contains('order') -and $doc.descending -is [bool] -and !$doc.descending) {
                $changes[$entry.Path] = $null
                $target = $namedPath
            }
            if ($entry.Folder -eq 'rule-candidates' -and [IO.Path]::GetFileName($target) -eq $visualRule -and
                !$doc.descending) {
                $changes[$target] = [IO.File]::ReadAllBytes((Join-Path $source "rules/$visualRule"))
                continue
            }
        }
        $changes[$target] = [Text.Encoding]::UTF8.GetBytes((ConvertTo-Json -InputObject $doc) + [Environment]::NewLine)
    }
    # The old candidate path now also hosts the default classifier.
    $changes[$path] = $null
}
# Keep edited labels, scripts, and the player's exact order and direction.
foreach ($entry in $documents) {
    $doc = $entry.Doc
    if ($doc.kind -cne 'VisualSimilarity' -or $changes.Contains($entry.Path)) { continue }
    if ($entry.Folder -in 'rules','rule-candidates' -and $doc.customTag -cin '视觉同类相邻',$stockTag.scriptFile,"./$legacyVisualScript" -and
        ($doc.customTag -ceq '视觉同类相邻' -or $doc.name -ceq '视觉同类相邻') -and
        !$doc.Contains('script') -and !$doc.Contains('scriptFile')) {
        $doc.customTag = $stockTag.scriptFile
        if ($doc.name -ceq '视觉同类相邻') { $doc.name = $stockVisualDoc.name }
        $changes[$entry.Path] = [Text.Encoding]::UTF8.GetBytes((ConvertTo-Json -InputObject $doc -Depth 20) + [Environment]::NewLine)
    } elseif ($entry.Folder -eq 'default-tags' -and $doc.scriptFile -cin $stockTag.scriptFile,"./$legacyVisualScript" -and $doc.name -ceq '视觉同类相邻') {
        $doc.name = $stockTag.name
        $changes[$entry.Path] = [Text.Encoding]::UTF8.GetBytes((ConvertTo-Json -InputObject $doc -Depth 20) + [Environment]::NewLine)
    } elseif ($entry.Folder -eq 'default-tags' -and $doc.scriptFile -ceq $legacyVisualScript -and $doc.name -ceq '视觉同类相邻') {
        $doc.scriptFile = $stockTag.scriptFile
        $doc.name = $stockTag.name
        $changes[$entry.Path] = [Text.Encoding]::UTF8.GetBytes((ConvertTo-Json -InputObject $doc) + [Environment]::NewLine)
    }
}
# Migrate only the exact stock label for the matching rule kind or script path.
# Read the bundled Chinese catalog, never the player's loose translations.
$oldRuleLabels = ConvertFrom-Json -AsHashtable -InputObject ([IO.File]::ReadAllText((Join-Path $source 'Lang/rules/zh_cn.json')))
$oldTagLabels = ConvertFrom-Json -AsHashtable -InputObject ([IO.File]::ReadAllText((Join-Path $source 'Lang/tags/zh_cn.json')))
foreach ($entry in $documents) {
    $doc = $entry.Doc
    if ($changes.Contains($entry.Path) -or $doc.name -isnot [string]) { continue }
    if ($entry.Folder -in 'rules','rule-candidates' -and $doc.kind -cin 'ModName','Id','IdCluster','IdSimilarity','VisualSimilarity') {
        # Pre-order files include player priorities indistinguishable from historic presets.
        # Leave them byte-for-byte intact; the runtime still recognizes the legacy names.
        if (!$doc.Contains('order')) { continue }
        if ($doc.kind -ceq 'VisualSimilarity' -and $doc.customTag -cnotin $stockTag.scriptFile,"./$legacyVisualScript") { continue }
        $key = 'rule.name.' + $doc.kind
        if ($doc.name -cne $oldRuleLabels[$key]) { continue }
    } elseif ($entry.Folder -eq 'default-tags' -and $doc.scriptFile -cmatch '^\./(?:rule-candidates/)?scripts/([a-z-]+)\.js$') {
        $key = 'tag.name.' + $Matches[1]
        if ($doc.name -cne $oldTagLabels[$key]) { continue }
    } else { continue }
    $doc.name = $key
    $changes[$entry.Path] = [Text.Encoding]::UTF8.GetBytes((ConvertTo-Json -InputObject $doc -Depth 100) + [Environment]::NewLine)
}
# Plan script moves together with the JSON changes so the normal rollback covers both.
$shared = Join-Path $activeDir 'scripts'
$moved = @{}
function Get-PlannedBytes([string]$path) {
    if ($changes.Contains($path)) { return ,$changes[$path] }
    if ([IO.File]::Exists($path)) { return ,([IO.File]::ReadAllBytes($path)) }
}
foreach ($folder in 'rules/scripts','rule-candidates/scripts','scripts','default-tags/scripts') {
    if ($hasManifest -and $folder -eq 'rules/scripts') { continue }
    $directory = Join-Path $destination $folder
    if (![IO.Directory]::Exists($directory)) { continue }
    if ((Get-Item -LiteralPath $directory -Force).LinkType) { throw "Cannot migrate linked script directory: $directory" }
    foreach ($file in Get-ChildItem -LiteralPath $directory -Force -File -Filter '*.js') {
        $old = $file.FullName
        if ($changes.Contains($old)) { continue }
        if ($file.LinkType) { throw "Cannot migrate linked script: $old" }
        $name = $file.Name
        $target = Join-Path $shared $name
        $stock = Join-Path $source "rules/scripts/$name"
        $bytes = [IO.File]::ReadAllBytes($old)
        if ($folder -eq 'rules/scripts' -and ![IO.File]::Exists($stock)) {
            $moved[$old] = "./rules/scripts/$name"
            continue
        }
        $isDefault = $folder -ne 'rules/scripts' -and [IO.File]::Exists($stock)
        if ($isDefault) {
            # 0.14.x shipped the same functions with the old context.group paths.
            $body = [IO.File]::ReadAllText($stock)
            $hash = Get-TextHash ([IO.File]::ReadAllText($old))
            if ($hash -in (Get-TextHash $body),(Get-TextHash $body.Replace('./rules/scripts/','./scripts/')),(Get-TextHash $body.Replace('./rules/scripts/','./rule-candidates/scripts/')) -or
                ($name -eq 'visual-similarity.js' -and $hash -in $visualHashes)) {
                # Prefer a pre-existing player edit at the new location to a stale bundled copy.
                $bytes = $null
            }
        }
        if ($null -ne $bytes) {
            $suffix = 1
            while ($true) {
                $existing = Get-PlannedBytes $target
                if ($old -ne $target -and $null -ne $existing -and [Linq.Enumerable]::SequenceEqual[byte]($existing, $bytes)) { break }
                if ($null -eq $existing -and ($isDefault -or ![IO.File]::Exists((Join-Path $source "rules/scripts/$name")))) {
                    $changes[$target] = $bytes
                    break
                }
                if ($isDefault -and [Linq.Enumerable]::SequenceEqual[byte]($existing, [IO.File]::ReadAllBytes($stock))) {
                    $changes[$target] = $bytes
                    break
                }
                $isDefault = $false
                $name = $file.BaseName + '-legacy-' + $suffix++ + '.js'
                $target = Join-Path $shared $name
            }
        }
        $moved[$old] = "./rules/scripts/$name"
        $changes[$old] = $null
    }
}

function Update-ScriptReferences($node, [string]$directory) {
    if ($node -is [Collections.IDictionary]) {
        foreach ($key in @($node.Keys)) {
            $value = $node[$key]
            if ($key -eq 'scriptFile' -and $value -is [string]) {
                $path = Resolve-ScriptFile $directory $value
                if ($path -and $moved.ContainsKey($path)) { $node[$key] = $moved[$path] }
                elseif ($value -cmatch '^\./rule-candidates/scripts/([^/:\\]+\.js)$' -or
                    ($directory -eq $destination -and $value -cmatch '^\./scripts/([^/:\\]+\.js)$')) {
                    $node[$key] = './rules/scripts/' + $Matches[1]
                }
            } elseif ($key -in 'customTag','overrides') {
                $node[$key] = $value -replace '^\./(?:rule-candidates/)?scripts/', './rules/scripts/'
            } elseif ($value -is [Collections.IDictionary] -or $value -is [array]) {
                Update-ScriptReferences $value $directory
            }
        }
    } elseif ($node -is [array]) { foreach ($item in $node) { Update-ScriptReferences $item $directory } }
}
foreach ($entry in $documents) {
    if ($changes.Contains($entry.Path)) {
        if ($null -eq $changes[$entry.Path]) { continue }
        $doc = ConvertFrom-Json -AsHashtable -InputObject ([Text.Encoding]::UTF8.GetString($changes[$entry.Path]))
    } else { $doc = $entry.Doc }
    $before = ConvertTo-Json -InputObject $doc -Depth 100
    if ($entry.Folder -in 'rules','rule-candidates') { $doc.Remove('order') }
    Update-ScriptReferences $doc $entry.Root
    $after = ConvertTo-Json -InputObject $doc -Depth 100
    if ($before -cne $after) { $changes[$entry.Path] = [Text.Encoding]::UTF8.GetBytes($after + [Environment]::NewLine) }
}

# Move the converted definitions in the same transaction as their scripts, even for
# 0.15.x libraries with an existing manifest. Player overrides live one level up.
foreach ($entry in $documents | Where-Object Folder -eq 'default-tags') {
    $bytes = Get-PlannedBytes $entry.Path
    if ($null -eq $bytes) { continue }
    $name = [IO.Path]::GetFileName($entry.Path)
    $target = Join-Path $defaultDir $name
    $existing = Get-PlannedBytes $target
    if ($null -ne $existing) {
        if ((Get-Item -LiteralPath $target -Force).LinkType) { throw "Cannot migrate linked tag: $target" }
        $stock = Join-Path $source "$defaults/$name"
        $bundled = if ([IO.File]::Exists($stock)) { ,([IO.File]::ReadAllBytes($stock)) }
        if ([Linq.Enumerable]::SequenceEqual[byte]($existing, $bytes) -or
            ($null -ne $bundled -and [Linq.Enumerable]::SequenceEqual[byte]($bundled, $bytes))) {
            $changes[$entry.Path] = $null
            continue
        }
        if ($null -eq $bundled -or ![Linq.Enumerable]::SequenceEqual[byte]($bundled, $existing)) {
            # Both were edited. Preserve the current definition and keep the older one inactive.
            $suffix = 0
            $backup = "$target.legacy"
            while (Test-Path -LiteralPath $backup) { $backup = "$target.legacy-$((++$suffix))" }
            $target = $backup
            Write-Warning "Saved conflicting legacy tag as $target"
        }
    }
    $changes[$target] = $bytes
    $changes[$entry.Path] = $null
}
# Freeze the old priority list before adding any candidates or missing bundled presets.
if (!$hasManifest) {
    if ($seedDefaults) { $changes[$manifest] = [IO.File]::ReadAllBytes((Join-Path $source 'rules/enabled.json')) }
    else {
        $enabled = @(foreach ($entry in $active) {
            if ($changes.Contains($entry.Path) -and $null -eq $changes[$entry.Path]) { continue }
            [IO.Path]::GetFileName($entry.Path)
        })
        # Historical upgrades can rename the sole numeric visual stage.
        if (!$enabled.Count -and $survivingActive.Count -eq 1 -and $changes[(Join-Path $activeDir $visualRule)]) {
            $enabled = @($visualRule)
        }
        $changes[$manifest] = [Text.Encoding]::UTF8.GetBytes((ConvertTo-Json -InputObject @{ enabled = $enabled }) + [Environment]::NewLine)
    }
}

# Coalesce equivalent definitions, ignoring formatting. Preserve conflicting player files as disabled copies.
function Merge-Candidate([string]$old, [string]$relative, [switch]$Catalog) {
    $bytes = Get-PlannedBytes $old
    if ($null -eq $bytes) { return }
    $target = Join-Path $activeDir $relative
    $existing = Get-PlannedBytes $target
    if ($null -ne $existing -and ![Linq.Enumerable]::SequenceEqual[byte]($existing, $bytes)) {
        if ($Catalog) {
            $stock = [IO.File]::ReadAllBytes((Join-Path $source "rules/$relative"))
            if (![Linq.Enumerable]::SequenceEqual[byte]($existing, $stock)) {
                $target += '.legacy'
                if ([IO.File]::Exists($target)) { throw "Conflicting name catalogs: $old and $target" }
                Write-Warning "Saved previous name catalog as $target"
            }
        } else {
            $prior = ConvertFrom-Json -AsHashtable -InputObject ([Text.Encoding]::UTF8.GetString($existing).TrimStart([char]0xFEFF))
            $candidate = ConvertFrom-Json -AsHashtable -InputObject ([Text.Encoding]::UTF8.GetString($bytes).TrimStart([char]0xFEFF))
            if ((ConvertTo-Json $prior -Depth 100 -Compress) -ceq (ConvertTo-Json $candidate -Depth 100 -Compress)) {
                $changes[$old] = $null
                return
            }
            $stem = [IO.Path]::GetFileNameWithoutExtension($relative)
            $i = 1
            do {
                $target = Join-Path $activeDir "$stem-candidate-$i.json"
                $i++
            } while ($null -ne (Get-PlannedBytes $target))
            if (!$candidate.Contains('name')) {
                $candidate.name = $stem
                $bytes = [Text.Encoding]::UTF8.GetBytes((ConvertTo-Json $candidate -Depth 100) + [Environment]::NewLine)
            }
        }
    }
    $changes[$target] = $bytes
    $changes[$old] = $null
}
foreach ($entry in $documents | Where-Object Folder -eq 'rule-candidates') {
    Merge-Candidate $entry.Path ([IO.Path]::GetFileName($entry.Path))
}
# A legacy active file can occupy a preset name without a corresponding candidate.
# Keep both choices, without adding the shipped copy to the enabled list.
if (!$hasManifest -and !$seedDefaults) {
    foreach ($name in $visualRule, $modRule, 'item-id.json', 'id-cluster.json', 'id-similarity.json') {
        $path = Join-Path $activeDir $name
        if ($name -notin $enabled -or [IO.File]::Exists((Join-Path $candidateDir $name))) { continue }
        $bytes = Get-PlannedBytes $path
        $doc = ConvertFrom-Json -AsHashtable -InputObject ([Text.Encoding]::UTF8.GetString($bytes).TrimStart([char]0xFEFF))
        $stockPath = Join-Path $source "rules/$name"
        $preset = ConvertFrom-Json -AsHashtable -InputObject ([IO.File]::ReadAllText($stockPath))
        if ((ConvertTo-Json $doc -Depth 100 -Compress) -ceq (ConvertTo-Json $preset -Depth 100 -Compress)) { continue }
        $stem = [IO.Path]::GetFileNameWithoutExtension($name)
        $i = 1
        do {
            $alternative = Join-Path $activeDir "$stem-candidate-$i.json"
            $i++
        } while ($null -ne (Get-PlannedBytes $alternative))
        $changes[$alternative] = [IO.File]::ReadAllBytes($stockPath)
    }
}
foreach ($relative in 'custom-names.json','scripts/custom-names.json') {
    Merge-Candidate (Join-Path $candidateDir $relative) $relative -Catalog
}
foreach ($file in Get-ChildItem -LiteralPath $source -File -Recurse) {
    $relative = [IO.Path]::GetRelativePath($source, $file.FullName)
    $folder = ($relative -split '[\\/]')[0]
    $target = Join-Path $destination $relative
    if ($changes.Contains($target) -and $null -ne $changes[$target]) { continue }
    if ($folder -eq 'rules') {
        if ($changes.Contains($target) -or ![IO.File]::Exists($target) -or
            ($relative.Replace('\','/') -ceq $visualScript -and (Get-TextHash ([IO.File]::ReadAllText($target))) -eq $previousVisualHash) -or
            ($legacyCandidates.ContainsKey($file.Name) -and
            (Get-TextHash ([IO.File]::ReadAllText($target))) -eq $legacyCandidates[$file.Name])) { $changes[$target] = [IO.File]::ReadAllBytes($file.FullName) }
    } elseif ($relative -ne 'InventoryRuleSorter.dll') {
        $null = New-Item -ItemType Directory -Path (Split-Path -Parent $target) -Force
        # Overwriting an existing file on Windows keeps its old casing.
        if ($relative.Replace('\','/') -cmatch '^resourcepacks/(default|modernity_dark)/assets/inventoryrulesorter/notice\.txt$') {
            $legacy = Join-Path (Split-Path -Parent $target) 'NOTICE.txt'
            if (Test-Path -LiteralPath $legacy -PathType Leaf) {
                $notice = Get-Item -LiteralPath $legacy
                if ($notice.Name -ceq 'NOTICE.txt' -and !$notice.LinkType) {
                    Rename-Item -LiteralPath $notice.FullName -NewName $file.Name
                }
            }
        }
        Copy-Item -LiteralPath $file.FullName -Destination $target -Force
    }
}
# Write the version marker last, so a failed migration can retry with the original version.
$changes[$previousDll] = [IO.File]::ReadAllBytes((Join-Path $source 'InventoryRuleSorter.dll'))
$undo = @{}
try {
    foreach ($path in $changes.Keys) {
        if (!$path.StartsWith($destination + [IO.Path]::DirectorySeparatorChar, [StringComparison]::OrdinalIgnoreCase)) { throw "Invalid migration path: $path" }
        $previous = if ([IO.File]::Exists($path)) { ,([IO.File]::ReadAllBytes($path)) }
        if ($null -eq $changes[$path]) { [IO.File]::Delete($path) }
        else {
            $null = [IO.Directory]::CreateDirectory([IO.Path]::GetDirectoryName($path))
            [IO.File]::WriteAllBytes($path, $changes[$path])
        }
        $undo[$path] = $previous
    }
} catch {
    foreach ($path in $undo.Keys) {
        if ($null -eq $undo[$path]) { [IO.File]::Delete($path) } else { [IO.File]::WriteAllBytes($path, $undo[$path]) }
    }
    throw
}
# Remove only empty legacy directories; never recursively delete unknown player files.
foreach ($dir in (Join-Path $candidateDir 'scripts'), $candidateDir, (Join-Path $legacyTagDir 'scripts'), $legacyTagDir, (Join-Path $destination 'scripts')) {
    if ([IO.Directory]::Exists($dir) -and ![IO.Directory]::GetFileSystemEntries($dir).Length -and
        (Resolve-Path -LiteralPath $dir).Path -eq $dir -and !(Get-Item -LiteralPath $dir -Force).LinkType) {
        [IO.Directory]::Delete($dir, $false)
    }
}
Write-Output "Installed $Configuration in $destination"
