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
foreach ($file in 'InventoryRuleSorter.dll', 'rules/0000-material-recipe.json', 'rules/0001.json', 'rules/scripts/visual-similarity.js',
    'rule-candidates/material-recipe.json', 'rule-candidates/visual-similarity.json') {
    if (!(Test-Path -LiteralPath (Join-Path $source $file) -PathType Leaf)) { throw "Missing package file $file in $source. Run Build.ps1 or pass -Build." }
}
$activeDir = Join-Path $destination 'rules'
$hasSavedRules = Test-Path -LiteralPath $activeDir -PathType Container
# FileVersion is 1.0.0.0 in historical builds; ProductVersion contains the actual SemVer.
$previousDll = Join-Path $destination 'InventoryRuleSorter.dll'
$migrateLegacyProfile = ![IO.File]::Exists($previousDll)
$version = $null
if (!$migrateLegacyProfile) {
    $version = [Diagnostics.FileVersionInfo]::GetVersionInfo($previousDll).ProductVersion
    $migrateLegacyProfile = $version -match '^(\d+\.\d+\.\d+)(?:[.+-]|$)' -and [version]$Matches[1] -lt [version]'0.7.0'
}
$stockVisual = Join-Path $source 'rules/scripts/visual-similarity.js'
$stockVisualRule = Join-Path $source 'rules/0001.json'
$stockMaterialRule = Join-Path $source 'rules/0000-material-recipe.json'
$activeMaterialRule = Join-Path $activeDir '0000-material-recipe.json'
if (@(Get-ChildItem -LiteralPath (Join-Path $source 'rules') -Filter '*.json' -File).Count -ne 2 -or
    (Get-Content -Raw -LiteralPath $stockMaterialRule | ConvertFrom-Json).kind -cne 'MaterialRecipe' -or
    (Get-Content -Raw -LiteralPath $stockVisualRule | ConvertFrom-Json).kind -cne 'VisualSimilarity') {
    throw 'Rebuild the package with MaterialRecipe and VisualSimilarity as the only default rules.'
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
$visualHashes = @(
    '0BA296E9F583DE68180150E21151DC4AEFA87BB1C37A709AF8A691D2404CE5EA', # prior isTool preset
    'EF4AC60246A7B01EE15E0DC22D47583CAB612398A4F0E63CC83BA472CB319335', # v0.7.0 active and candidate score
    '857852F4EB6702EDDCC9CF3BB93690C47F9115326476B19AD0617BE3D4ABF9BC',
    '58ABF67557E4044E5F3673AA4DAE1810BD75EA074E246B44F050B5C5F695F659'
)
$legacyCandidates = @{
    '0011.json' = 'AC0F90EE1E67EE1716C70B3B59AD3A9202E083AA3EBEE7A055FB374FDF0EB8E0'
    '0013.json' = '1E8940C6408B6D7A808CF33EA862B5847C45A5F9B145529519FB5019116D2DD5'
    '0014.json' = '43258A3D33AB90C322D8F20A0C0352242C5B58676E8A9D0C99D46B3A83B4BE61'
    '0015.json' = 'DD3734E97C0A4B57D9242E986EE54131B6A25A650346F0C673760C66BF63EA6F'
}
# Recognize unchanged files from older packages, including builds with reused numbers.
$retiredCandidates = @{
    '0001.json' = '116B17A53A13B79519F016AB067CDFD5EAC391DB7EB174C0756D74B988525E25'
    '0002.json' = 'DDBD7E519ADB6D71AE0DB1F4A20710A4FD4D55087A2C2774C2E1E4AF817F66D0'
    '0005.json' = '8DC9920BCFE2DF533CBE1210DA49AB8260F0AE930714433E01433C1334E16CE2'
    '0006.json' = '78092A7828096C865F0EFA53C5377FB00D0961FA78C5C8F1BDF74EC9A9E084F1'
    '0007.json' = '2486BA4553628A478D05C40FE919C9EFEFD80A6829421A9EC5EC7C3A20F8BA0A'
    '0008.json' = '99B60D07A48CA98479E5E9F052FF1476EA7B257E66960CBCE20879B4A550D66C'
    '0009.json' = '75346CEB35FBCCC5EC70CDE3B1CC30AC811DAF04DB3DC45F9470F503343D31D0'
    '0010.json' = '18EFCBC0F8E09410BDA97BD9E776527EED5B7FB2A727AB98ACF9550C72B166BC'
    '0012.json' = '88856C7188770A9BBA6D9781785EAD34F0DF03EC86C515ADBEF187D20818EE65', 'AFD27E8CD7EE94B1A8776843E1729A021E1D3D8DECE3CB0EB29232632F8BB32D'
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
    'scripts/cutting-and-hammering.js' = '1CFAD447CB4DFD72AF50360F51105A786C0A9C8DED1CE10631C0FB308EA659AB'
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

# Inventory the files that ProfileStore actually reads. Script paths in saved tag files are
# relative to rules/, just like rule scripts. Standalone default tags use default-tags/ instead.
$documents = @(foreach ($folder in 'rules', 'rules/tags', 'rule-candidates', 'default-tags') {
    $scriptRoot = if ($folder -eq 'rules/tags') { $activeDir } else { Join-Path $destination $folder }
    foreach ($file in Get-ChildItem -LiteralPath (Join-Path $destination $folder) -File -Filter '*.json' -ErrorAction SilentlyContinue | Sort-Object Name) {
        $doc = ConvertFrom-Json -AsHashtable -InputObject ([IO.File]::ReadAllText($file.FullName))
        [pscustomobject]@{ Path = $file.FullName; Folder = $folder; Root = $scriptRoot; Doc = $doc; StockKind = if ($migrateLegacyProfile) { Get-StockKind $doc } }
    }
})
$idKinds = 'Id', 'IdCluster', 'IdSimilarity'
$active = @($documents | Where-Object Folder -eq 'rules')
$signature = ($active | ForEach-Object { [string]$_.StockKind }) -join ','
$fullDefault = $signature -in 'Category,EquipmentSlot,ModName,Name,Id', 'Category,EquipmentSlot,ModName,IdSimilarity,Name,Id'
$onlyOldIds = $active.Count -gt 0 -and @($active | Where-Object { $_.StockKind -notin $idKinds }).Count -eq 0
$seedVisual = !$hasSavedRules -or ($migrateLegacyProfile -and ($fullDefault -or $onlyOldIds))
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
        $path = [IO.Path]::GetFullPath([IO.Path]::Combine($directory, $relative))
        if ($path.StartsWith($directory + [IO.Path]::DirectorySeparatorChar, [StringComparison]::OrdinalIgnoreCase)) { return $path }
    }
}
# Match only the 0.8.0 single-stage default, including an unchanged profile saved by the editor.
# Keep this list separate from the older scorer hashes used for in-place script updates.
function Test-VisualOnly080($doc) {
    if ($doc.Count -ne 4 -or @($doc.Keys | Where-Object { $_ -cnotin 'name', 'kind', 'descending', 'scriptFile' }).Count -ne 0 -or
        $doc.name -cne '视觉同类相邻（JS）' -or $doc.kind -cne 'VisualSimilarity' -or
        $doc.descending -isnot [bool] -or $doc.descending -or $doc.scriptFile -isnot [string] -or
        $doc.scriptFile -cnotmatch '^scripts[\\/](?:visual-similarity(?:-(?:[2-9]|[1-9][0-9]+))?|[0-9]{4,})\.js\z') { return $false }
    $path = Resolve-ScriptFile $activeDir $doc.scriptFile
    return $path -and [IO.File]::Exists($path) -and (Get-TextHash ([IO.File]::ReadAllText($path))) -in @(
        '0BA296E9F583DE68180150E21151DC4AEFA87BB1C37A709AF8A691D2404CE5EA', # 0.8.0 archive
        '496E8330E9D6A41F9BDE9F852A4051201B0BAFDC8C2445CA4A80BCCEC944159B'  # final 0.8.0 build
    )
}
$restoreMaterial = $version -match '^0\.8\.0(?:\+[^+]+)?\z' -and $active.Count -eq 1 -and
    [IO.Directory]::GetFiles($activeDir, '*.json').Length -eq 1 -and
    [StringComparer]::OrdinalIgnoreCase.Compare('0000-material-recipe.json', [IO.Path]::GetFileName($active[0].Path)) -lt 0 -and
    !(Test-Path -LiteralPath $activeMaterialRule) -and (Test-VisualOnly080 $active[0].Doc)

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
$candidateDir = Join-Path $destination 'rule-candidates'
function Test-RetiredCandidateScript([string]$path) {
    $relative = [IO.Path]::GetRelativePath($candidateDir, $path).Replace('\', '/')
    return $retiredScripts.ContainsKey($relative) -and [IO.File]::Exists($path) -and
        (Get-TextHash ([IO.File]::ReadAllText($path))) -eq $retiredScripts[$relative]
}
foreach ($entry in $documents | Where-Object Folder -eq 'rule-candidates') {
    $name = [IO.Path]::GetFileName($entry.Path)
    if (!$retiredCandidates.ContainsKey($name) -or
        (Get-TextHash ([IO.File]::ReadAllText($entry.Path))) -notin $retiredCandidates[$name]) { continue }
    $references = @(Get-References $entry.Doc $entry.Root | Where-Object Path)
    if (@($references | Where-Object { !(Test-RetiredCandidateScript $_.Path) }).Count -eq 0) { $changes[$entry.Path] = $null }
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
foreach ($path in $scriptUsers.Keys) {
    # Save() numbers scripts; the filename does not indicate whether the player edited it.
    if ([IO.File]::Exists($path) -and @($scriptUsers[$path] | Where-Object { $_.Doc.kind -ne 'VisualSimilarity' }).Count -eq 0 -and
        (Get-TextHash ([IO.File]::ReadAllText($path))) -in $visualHashes) { $changes[$path] = [IO.File]::ReadAllBytes($stockVisual) }
}
foreach ($relative in $retiredScripts.Keys) {
    $path = Join-Path $candidateDir $relative
    if ((Test-RetiredCandidateScript $path) -and
        @($scriptUsers[$path] | Where-Object { $_ -and !$changes.Contains($_.Path) }).Count -eq 0) { $changes[$path] = $null }
}
if ($seedVisual) {
    $json = [IO.File]::ReadAllText($stockVisualRule)
    $relative = 'scripts/visual-similarity.js'
    $script = Join-Path $activeDir $relative
    # An unattached script can still be player work. Use a free filename for the new default.
    for ($suffix = 2; [IO.File]::Exists($script) -and [IO.File]::ReadAllText($script) -cne [IO.File]::ReadAllText($stockVisual); $suffix++) {
        $relative = "scripts/visual-similarity-$suffix.js"
        $script = Join-Path $activeDir $relative
    }
    $changes[$script] = [IO.File]::ReadAllBytes($stockVisual)
    $changes[(Join-Path $activeDir '0001.json')] = [Text.Encoding]::UTF8.GetBytes($json.Replace('scripts/visual-similarity.js', $relative))
}
if ($seedVisual -or $restoreMaterial) {
    $changes[$activeMaterialRule] = [IO.File]::ReadAllBytes($stockMaterialRule)
}
foreach ($file in Get-ChildItem -LiteralPath $source -File -Recurse) {
    $relative = [IO.Path]::GetRelativePath($source, $file.FullName)
    $folder = ($relative -split '[\\/]')[0]
    if ($folder -eq 'rules') { continue }
    $target = Join-Path $destination $relative
    if ($folder -eq 'rule-candidates') {
        if (![IO.File]::Exists($target) -or ($legacyCandidates.ContainsKey($file.Name) -and
            (Get-TextHash ([IO.File]::ReadAllText($target))) -eq $legacyCandidates[$file.Name])) { $changes[$target] = [IO.File]::ReadAllBytes($file.FullName) }
    } elseif ($relative -ne 'InventoryRuleSorter.dll') {
        $null = New-Item -ItemType Directory -Path (Split-Path -Parent $target) -Force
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
Write-Output "Installed $Configuration in $destination"
