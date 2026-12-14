# Inventory Rule Sorter rule JSON reference

[Guide](README.md) · [简体中文](../zh_cn/RULE-JSON.md) · [Syntax walkthrough](SYNTAX.md)

## Files and activation

Each UTF-8 `.json` rule file contains a single JSON object.

| Path relative to the plugin DLL | Read when | Purpose |
| --- | --- | --- |
| `rules/enabled.json` | The game starts | Loads only the listed rules, in array order. |
| `rules/tags/` | The game starts | Player tags and overrides for built-in tags, one JSON file per tag. |
| `rules/tags/defaults/` | The game starts | Bundled tag definitions. Player overrides take precedence. Saving preserves the originals. |
| `rules/scripts/` | A tag or rule loads | Bundled and custom JS. Use a plugin-relative `scriptFile` such as `./rules/scripts/workbench.js`, with no subdirectories under `scripts/`. |
| `rules/` | Backpack settings open | Candidates for **Sort → Rule priority → + Add rule**. Selection adds a rule to the draft. Click **Save changes** to apply it. |

A new installation groups items by **Source mod**, then applies **Default sorting**. The [default manifest](../../rules/enabled.json) is:

```json
{ "enabled": ["mod-name.json", "visual-similarity.json"] }
```

Each entry must be a unique `.json` filename directly under `rules/`, with no directory component. `enabled.json` and `custom-names.json` are reserved. Removing an entry disables the rule without deleting it. To disable all rules, use `{"enabled": []}` rather than deleting the manifest. **+ Add rule** supports `ModName`, `Name`, `Id`, `IdCluster`, `IdSimilarity`, static `Group` and `VisualSimilarity`. Add other types to the manifest by hand.

Settings preserve existing filenames, allocate unique names for new rules and write the manifest in top-to-bottom order. The previous library is kept in `rules.bak/`. Custom tags have separate files, with scripts under `rules/scripts/`. Restart after editing the manifest or active rules. Reopen settings to refresh candidates. The upgrade script creates a manifest in legacy order before merging candidates and does not reset an existing manifest.

## Common fields

| Field | Type | Meaning |
| --- | --- | --- |
| `kind` | Required string | Comparison to use. See the next table. |
| `name` | Optional string | Label in settings. If blank or omitted, the filename without its extension is used. Give `Group` candidates distinct names so they can be enabled separately. |
| `order` | Legacy 32-bit integer | Only for directories without a manifest. Smaller numbers first, ties by filename, unspecified last. Omit for new rules. |
| `descending` | Optional boolean | Defaults to `false` (ascending). `true` reverses the order of known values. |
| `orderedValues` | Optional string array | Priorities for text values. Numeric rules compare numbers; `Group` uses `groups`. |
| `groups` | Object array | Required for `Group`. Each object defines one group. |
| `customTag` | String | Only for `VisualSimilarity`. Use a tag path like `"./rules/scripts/visual-similarity.js"`. Do not combine with `script` or `scriptFile`. |
| `script` / `scriptFile` | String | Inline JS source or external script path. At rule level only for `VisualSimilarity`; inside one group, a boolean condition instead of `match`. |
| `$schema` | Optional string | Editor validation. For a rule in `rules/`, use `"../docs/inventory-rule.schema.json"`. |

Rules run from top to bottom. Each one breaks ties left by every preceding rule. Complete ties retain input order.

## Sort by item fields

| `kind` | Comparison | `orderedValues` |
| --- | --- | --- |
| `Category` | Item category, e.g. `medical`, `custom` | Category IDs |
| `EquipmentSlot` | Equipment slot, e.g. `hat`, `outertorso` | Slot IDs |
| `ModName` | Source mod | Prefer CUCoreLib source IDs. The display name and ID also break ties. |
| `Name` | Item display name | Names in the current language |
| `Group` | First matching entry in `groups` | Omit |
| `VisualSimilarity` | A top-level `customTag` selects a visual tag for classification and scoring. Older rules can supply `scriptFile` or `script` directly. Choose exactly one. See [visual groups and scoring](VISUAL-SIMILARITY.md). | Omit |
| `Id` | Item ID | Item IDs |
| `IdSimilarity` | Favor adjacent IDs with longer common substrings | Omit |
| `IdCluster` | Group instances of the same ID in first-seen order | Omit |
| `Weight` | Weight | Omit |
| `Value` | Value | Omit |
| `Condition` | Current instance condition | Omit |
| `Count` | Stack or group count supplied by the caller | Omit |
| `RegistryOrder` | Registration order | Omit |
| `AmmoRounds` | Current in-game round count | Omit |
| `AmmoMaxRounds` | Total capacity reported by the game for the current configuration | Omit |
| `BatteryCharge` | Current charge in game units | Omit |
| `BatteryMaxCharge` | Full battery capacity in game units | Omit |
| `MaterialRecipe` | Legacy rule: group by base materials in recursive recipes, then by quantity per product. Bundled material tiers are now part of the visual rule. See [material recipes](MATERIAL-RECIPE.md). | Optional base material IDs to rank first |
| `LiquidContents` | Crafting qualities of the actual liquids, then component IDs | Omit |
| `LiquidTotal` | Current liquid volume in mL | Omit |
| `LiquidCapacity` | Liquid capacity in mL | Omit |
| `ContainerGroup` | Solid storage containers only, by maximum load in kg | Omit |
| `LiquidContainerGroup` | Liquid containers only, by capacity, current volume, then liquid IDs | Omit |

Text comparisons ignore case. Listed values precede unlisted values. Ascending follows the array; descending reverses the listed ranks. Unlisted text uses normal text comparison. Missing values come last in either direction.

`ModName` always puts the base game first within this stage. Other mods are ranked by source ID in `orderedValues`, then by display name, then by source ID. Use source IDs for reliable priorities across languages. Earlier rules still take precedence.

This example puts medical supplies first, then tools, then all remaining items by category ID:

```json
{
  "name": "Medical supplies and tools first",
  "kind": "Category",
  "orderedValues": ["medical", "tool"]
}
```

### Item ID similarity

`IdSimilarity` reads only item IDs. Within each tie left by earlier rules, it compares the **longest common contiguous substring** of two full IDs, ignoring case. The substring can start at different positions. Characters cannot be skipped and separate matches are not added together. For example, `machete` and `TITANIUMmachete` share seven consecutive characters, a longer match than either has with `rope`, so they tend to be neighbors.

Each nonempty ID starts as a group. Longer matches join groups first. Only chain ends can join, and each group has at most two neighbors, so not every similar pair can be adjacent. Ties favor groups closer in the input, then first occurrence. Unrelated IDs keep first-seen order. Descending reverses nonempty groups without separating similar neighbors. Blank or missing IDs always come last. Later rules sort instances of the same ID.

```json
{ "name": "Related parts together", "kind": "IdSimilarity", "descending": false }
```

Choose **Sort → Rule priority → + Add rule → Item ID similarity**, adjust priority and click **Save changes**. Alternatively, add [id-similarity.json](../../rules/id-similarity.json) to the manifest and restart. For exact IDs use `match.Id` in a `Group` or static `itemIds` in a tag.

To group identical IDs while keeping different IDs in first-seen order, use `IdCluster` below. `RuleSorter.Sort` and `RuleSorter.CreateComparer(profile, inputOrder)` use similarity. The one-argument `RuleSorter.CreateComparer(profile)` lacks the input IDs and falls back to case-insensitive lexical ID order.

### Group by item ID

Select **+ Add rule → Group by item ID**, set its priority and click **Save changes**, or add [id-cluster.json](../../rules/id-cluster.json) to the manifest and restart.

```json
{ "name": "Identical parts together", "kind": "IdCluster" }
```

Within ties from earlier stages, `IdCluster` keeps every instance but puts equal IDs together, ignoring case. Ascending orders clusters by the first occurrence of each ID in that tie. Descending reverses the nonempty clusters. Blank or missing IDs form the last cluster in both directions. Subsequent rules only compare items within each cluster.

For example, use a tools-first group, `IdCluster`, then `Condition`. Suppose the tools arrive as `wrench` (condition 80), `hammer` (50), `WRENCH` (20). With both comparisons ascending, the result is `WRENCH` (20), `wrench` (80), `hammer` (50). Reversing only the cluster stage puts `hammer` before both wrenches. Store each stage in its own rule file.

Other mods can use `RuleSorter.Sort` or pass the original order to `RuleSorter.CreateComparer(profile, inputOrder)` for the same clusters. `RuleSorter.CreateComparer(profile)` alone orders clusters lexically by ID.

### Container groups

`ContainerGroup` sorts solid storage containers by maximum load, ignoring their contents. `LiquidContainerGroup` includes empty bottles. It compares maximum capacity, then current volume, then actual liquid IDs from A to Z. `descending` reverses the first two comparisons. Mixtures use all distinct liquid IDs in sorted order. Non-containers follow the matching containers and are left to later rules.

### Liquid contents

`LiquidContents` reads components with positive volume from the instance. Each component's crafting qualities come from its registered `qualities`. For example, `water` and `carbonatedwater` share the `water` quality. Mixtures use the union of all component qualities. Compare distinct quality IDs lexically, then distinct liquid ID sequences within each group. Comparisons ignore case, insertion order and volume. Follow with `LiquidTotal` to rank identical mixtures by volume.

Liquids with known qualities precede those with component IDs only, then known empty containers, then items without content data. Descending reverses comparisons within these groups. Mods can pass actual instances to `GameItemCatalog.Sort`. For custom metadata, call `WithRuntimeState(liquidContents: ...)` and then `WithLiquidQualities` to supply quality IDs per component ID.

## Create rules from tags

**Custom tags** displays names. Reference built-in JS tags by `./rules/scripts/filename.js` and player tags by `./rules/tags/filename.json`. These plugin-relative paths do not depend on display names. Legacy names still load; saving converts recognized references to paths. This example overrides the built-in Tools tag:

```json
{
  "name": "Tools",
  "overrides": "./rules/scripts/tool.js",
  "itemIds": ["machete", "titaniummachete"]
}
```

Dynamic tests use a named JS function `matches(item, context)` returning a boolean. Save a `.js` file under `rules/scripts/` and reference it with `scriptFile` in the tag JSON, or supply an inline `script` string.

```json
{
  "name": "Workbench supplies",
  "itemIds": ["my_mod.special_tool"],
  "scriptFile": "./rules/scripts/workbench.js"
}
```

```js
// rules/scripts/workbench.js
function matches(item, context) {
    const canHammer = Object.hasOwn(item.qualities, "hammering");
    return context.group("./rules/scripts/tool.js") || (canHammer && item.roles.includes("tool"));
}
```

**Sort → Custom rules → + New rule** accepts only custom tags. Select **Sorting stages…** to inspect priority and **Save changes** to apply. In ascending order, this rule matches Tools first, then Materials. `CustomTag` checks the profile's static IDs and scripts. Handwritten JSON can also use `Tag` for the item's own tags.

```json
{
  "kind": "Group",
  "name": "Tools and materials first",
  "groups": [
    { "name": "Tools", "match": { "CustomTag": ["./rules/scripts/tool.js"] } },
    { "name": "Materials", "match": { "CustomTag": ["./rules/scripts/material.js"] } }
  ]
}
```

`InventorySortApi.LoadRuleDirectory(path)` loads rules, the definitions in `tags/` and referenced shared scripts. With `LoadRuleFile`, provide membership definitions using `new SortProfile(new[] { rule }, tags)`, where `tags` is a collection of `CustomTag` objects. Legacy rule-relative scripts and `tags/definitions.json` still work. Saving splits tags into separate files.

## Sort by custom groups

Set `kind` to `Group`. The `groups` array defines priority. Each group needs a nonblank `name` and exactly one of `match`, `script` or `scriptFile`. `match` needs at least one field, each a nonempty array of nonblank strings. Use `script` for inline `matches(item, context)` or `scriptFile` for a `.js` file under `./rules/scripts/`.

Legacy JS groups and mixed conditions still load, sort and save, but cannot be edited on the Custom rules page. For new dynamic conditions, write `matches(item, context)` under **Sort → Custom tags → JavaScript**, then select that tag in Custom rules. See [JavaScript syntax and compatibility](DYNAMIC-TAGS.md).

Fields: `Id`, `Name`, `Category`, `EquipmentSlot`, `ModId`, `ModName`, `Tag`, `CustomTag`, `Quality`, `AmmoType`, `BatteryType`, `Liquid`. State fields: `AmmoRounds`, `AmmoMaxRounds`, `BatteryCharge`, `BatteryMaxCharge`, `LiquidTotal`, `LiquidCapacity`, `HasAmmo`, `HasBattery`, `HasLiquid`. `Tag` matches any original item tag, `Quality` a crafting quality ID, `Liquid` a liquid ID in the container and `ModId` a stable source ID. All fields must match, but any value in a field's array suffices. Matching uses complete, case-insensitive text.

Runtime state depends on the components of a live item instance. Definitions and static catalogs may lack round counts, charge and liquid contents. `AmmoRounds` uses the combined count reported for an instance or `AmmoScript.rounds` for a magazine. Charge is condition times battery capacity and includes standalone batteries. Devices without a battery have zero charge and unknown capacity. Liquid IDs and mL come from `WaterContainerItem.stack`; repeated IDs are summed. Ordinary storage contents are not inspected.

`AmmoRounds`, `AmmoMaxRounds`, `BatteryCharge`, `BatteryMaxCharge`, `LiquidTotal` and `LiquidCapacity` also work as numeric `kind` values, with unknown values last. In `match`, use exact number strings such as `["0"]` and booleans as `["true"]` or `["false"]`. `HasAmmo` means a positive count. `HasBattery` means a battery is present or the item is a standalone battery, even when depleted. `HasLiquid` means liquid is present. Unknown state matches neither true nor false.

Common solid crafting qualities include `cutting`, `hammering`, `rippable`, `dressing`, `firestarter`, `flammable`, `heatsource`, `nails`, `foliage`, `produce`, `meat` and `flour`. Liquid recipes also use `water`, `disinfectant`, `opiate`, `condiment`, `fat` and `blood`. `ItemInfo.qualities` stores the level for each quality. `Quality` matches the ID, not its level.

For example, `"match": { "Category": ["medical"], "Tag": ["my_tag"] }` requires both the `medical` category and `my_tag`. Replace `my_tag` with an actual item tag. Developers can inspect `Tags` via `GameItemCatalog.TryGetItem`.

Each item enters the first group it matches. Descending reverses only the order of matched groups. Unmatched items always follow them. Later rules break ties within groups.

```json
{
  "name": "First aid first",
  "kind": "Group",
  "groups": [
    {
      "name": "Bandages",
      "match": { "Id": ["bandage", "sterilizedbandage"] }
    },
    {
      "name": "Other medical supplies",
      "match": { "Category": ["medical"] }
    }
  ]
}
```

Bandages match the first group. Other `medical` items enter the second. Everything else follows both groups. Use **Rule priority** to change direction or move the whole rule. Edit the group conditions in JSON. See the [base game scan](VANILLA-CLASSIFICATION.md).

## For rule authors and mod developers

Add `"$schema": "../docs/inventory-rule.schema.json"` at the top level of a rule in the installed `rules/` directory for suggestions and validation in editors with JSON Schema support. Use the exact field spellings above and omit `orderedValues` for numeric rules.

If the manifest, active rules or tags are invalid, the plugin keeps the original item order. Correct the file identified in the BepInEx log and restart. Disabled rules are not parsed at startup. Settings skip broken candidates and log a warning. Mods calling the loading API receive exceptions. See the [rule JSON Schema](../inventory-rule.schema.json).

Read a single rule using `InventorySortApi.LoadRuleFile(path)` or a profile using `InventorySortApi.LoadRuleDirectory(path)`. Compose rules into a `SortProfile` or pass the loaded profile directly to `InventorySortApi.Sort`. Loading leaves the shared profile unchanged. See [API examples](README.md#api-for-other-mods).
