# Custom tags and JavaScript groups

[Guide](README.md) · [简体中文](../zh_cn/DYNAMIC-TAGS.md) · [Syntax walkthrough](SYNTAX.md)

**Sort → Custom tags** in the backpack shows display names. Rules and scripts reference tags by paths relative to the plugin root. Built-in definitions live in [rules/tags/defaults/](../../rules/tags/defaults/) and their scripts in `./rules/scripts/`. For example, use `"CustomTag": ["./rules/scripts/material.js"]` in JSON or `context.group('./rules/scripts/material.js')` in JS.

| Tag | Reference | Default test |
| --- | --- | --- |
| Materials | `./rules/scripts/material.js` | The item carries the `material` tag. |
| Tools | `./rules/scripts/tool.js` | Category or tag `tool`, without the `material` tag. Excludes the base game's miniature flesh reshaper. |
| Equipment | `./rules/scripts/equipment.js` | The equipment slot is nonblank. |
| Storage containers | `./rules/scripts/container.js` | `item.isContainer` is true. |
| Liquid containers | `./rules/scripts/liquid-container.js` | `item.isLiquidContainer` is true. |
| Other mod items | `./rules/scripts/fallback.js` | Not a base game item. |
| Base game purpose groups | `./rules/scripts/vanilla.js` | A base game item with a purpose group but no recipe dependency family. |
| Other items | `./rules/scripts/other.js` | Items left after excluding the tags above and recipe materials. |
| Default sorting | `./rules/scripts/visual-similarity.js` | Classification and neighbor scoring for visual sorting only. |

The default text tests ignore case and surrounding whitespace. Add static IDs such as `machete` one per line or edit the JavaScript condition. A matching static ID succeeds immediately. Existing overrides take precedence. Choose **Reset to default** and save to restore a bundled definition.

**Default sorting** is a [visual tag](VISUAL-SIMILARITY.md). It classifies and scores items, has no static IDs and cannot serve as a boolean condition. Select it to edit the script.

## Script entry points and limits

For an ordinary tag, paste a complete `matches` function under **Custom tags → JavaScript**, then select the tag in **Custom rules**. In ascending order, matches come first. Later rules sort within the group. This example prioritizes items with at least 5 units of battery charge:

```js
function matches(item, context) {
    return item.batteryCharge != null && item.batteryCharge >= 5;
}
```

`item` is a snapshot of the current item. Use `context` to query tags and rules in the current profile. Every path must return the boolean `true` or `false`. Click **Save changes** to write to disk. For simple category, ID or quality checks, use [JSON `match`](RULE-JSON.md#sort-by-custom-groups) instead.

Declare one ordinary synchronous function at the top level: `function matches(item) { ... }` or `function matches(item, context) { ... }`. Helper functions are allowed. An assigned arrow function, `async` function, generator or bare `return` cannot replace the entry point. Returning `1`, a string, `null` or no value is not a boolean result.

Predicates run in strict mode in a fresh environment for each evaluation. Do not compile strings or rely on globals from previous calls. The source limit is 65,536 UTF-16 code units. Execution limits include 10,000 statements, recursion depth 32, 8 MiB of memory, a 250 ms timeout, a maximum array length of 65,536 and a 50 ms regex timeout. Visual scripts have a separate source limit of 16,384 UTF-16 code units.

## Read item data

| Property | Value and use |
| --- | --- |
| `item.id`, `item.name`, `item.category` | Item ID, current display name and category. Prefer stable IDs to localized names. |
| `item.tags` | Original item tags, e.g. `item.tags.includes('material')`. Does not include player-defined tags. |
| `item.iconShape`, `item.wearableVisualOffset` | Icon silhouette family such as `compact:upper` and drawing offset when worn. Missing shapes use the empty string; missing offsets are `null`. |
| `item.qualities` | Crafting quality names mapped to levels, e.g. `{ "cutting": 0, "hammering": 2 }`. Use `'cutting' in item.qualities` for presence and `item.qualities.hammering >= 2` for a level check. Level `0` is still a quality. |
| `item.isRecipeMaterial` / `item.materialTier` | Whether the item participates in solid material tiers and its tier (0, 1, 2, …). `materialTier` is `null` when not applicable or unresolved. See [material tiers](MATERIAL-RECIPE.md). |
| `item.materialGroup` | Recipe dependency family key such as `foliage` or `woodscraps`. Inputs and products link members. Unresolved families are `null`. |
| `item.vanillaGroup` | Candidate [base game purpose group](VANILLA-GROUPS.md), e.g. `vanilla:17:dressings`. The two digits follow list order. Mod items and unlisted IDs return `null`. Equipment, tools and established recipe families take priority by default. |
| `item.materialRecipe` | Legacy first-tier solid material family key such as `foliage`, or `null`. New scripts should group by `item.materialGroup` and sort by `item.materialTier`. |
| `item.roles` | Recipe roles: `[]`, `['tool']`, `['material']` or both. `tool` means at least one solid recipe slot retains the input, possibly reducing condition. `material` means at least one slot consumes it. These are not the item's tags and do not by themselves identify tools. |
| `item.modId`, `item.modName`, `item.isVanilla` | Source ID, display name and whether the item is from the base game. |
| `item.equipmentSlot`, `item.wearable`, `item.iconName`, `item.iconAspect` | Slot, whether wearable, icon name and aspect ratio. Wearability and aspect ratio may be `null`. |
| `item.weight`, `item.value`, `item.condition`, `item.count`, `item.registryOrder` | Weight, value, condition, count and registration order. |
| `item.ammoRounds`, `item.ammoMaxRounds`, `item.ammoType` | Current count, maximum and type ID provided by the game. |
| `item.batteryCharge`, `item.batteryMaxCharge`, `item.batteryType` | Current charge, capacity and battery type ID. |
| `item.liquidTotal`, `item.liquidContents`, `item.liquidTypeIds`, `item.liquidQualities` | Total mL, component IDs mapped to mL, array of component IDs and array of liquid crafting qualities. |

The snapshot, arrays and maps are read-only. Unknown numbers are `null`; test zero with `=== 0`. JavaScript string comparisons and array `includes` are case-sensitive. Original tags and quality names keep their spelling. Normalize with `toLowerCase()` for case-insensitive comparisons.

## Check recipes and liquids

The following helpers work in `matches(item, context)` for dynamic tags and scripted groups, and in visual functions `classifyItem(item, context)` and `isTool(item)`. They only read the snapshot; they never modify the item or inventory.

| Expression | Meaning |
| --- | --- |
| `item.hasRecipe()` | Appears in a loaded recipe as a solid material, tool or product. |
| `item.hasRecipe('result_id')` | Participates in any recipe for that product ID. Pass `'material'`, `'tool'` or `'product'` as a second argument to limit the role. |
| `item.hasLiquid()` | Contains a positive volume of liquid. |
| `item.hasLiquid('water')` | Contains the specified liquid ID. Test each component of a mixture separately. |
| `item.isContainer` / `item.containerCapacity` | Storage container membership and maximum load in kg. The miniature flesh reshaper's internal slots do not make it a storage container. |
| `item.isLiquidContainer` / `item.liquidCapacity` | Liquid container membership, including empty bottles, and maximum volume in mL. Medicines may have capacity and contents without belonging to this group. |

Product and liquid ID queries ignore case. Unknown capacity is `null`. Recipe checks use definition IDs, crafting qualities and levels. They do not check whether current condition or inventory allows immediate crafting. Liquids inside a container do not count as the container's own recipe role. Static catalogs lack live liquid contents. Check `item.liquidTotal` to distinguish empty (`0`) from unknown (`null`).

```js
function matches(item) {
    return item.hasRecipe('plank', 'material') || item.hasLiquid('water');
}
```

## Filter by recipe role

**Custom tags → JavaScript** offers recipe tool and material examples. The tool example selects items that recipes retain and never consume and that have a cutting or hammering quality. The material example uses the material tier criteria and excludes Tools and Equipment. It can match ingredients without crafting qualities. The same conditions can also run in a dynamic group in rule JSON.

## Reference tags and rules

This example rejects items in the Excluded tag. Otherwise it accepts a match in the Workbench supplies rule or the Usable materials group of the Material priority rule.

```js
function matches(item, context) {
    if (context.group('./rules/tags/excluded.json')) return false;

    return context.rule('Workbench supplies')
        || context.ruleGroup('Material priority', 'Usable materials');
}
```

| Call | Test for the current item |
| --- | --- |
| `context.group('./rules/scripts/tool.js')` | Matches the Tools tag's static list or script. |
| `context.rule('Workbench supplies')` | Matches any group of the named active `Group` rule. |
| `context.ruleGroup('Material priority', 'Usable materials')` | Matches the specified group of the named rule. |

Define the example tag and both rules first. Pass tag paths, rule names and group names directly as **nonblank string literals**. Do not concatenate strings, pass variables, alias `context` or use bracket notation. Neither name in `ruleGroup` may contain `/`. `context.group()` queries loaded tags; it does not run arbitrary script paths. Saving checks references and cycles. Legacy name references still work. Visual `classifyItem` supports only `context.group` lookups.

## Manual files and migration

On upgrade, the installer moves legacy `default-tags/` definitions to `rules/tags/defaults/`, moves old scripts to `rules/scripts/` and updates references. If both versions of a definition changed, the new directory wins. The old version is backed up as `.legacy` and is not loaded. Unrelated files and their old directories are kept.

Reference new tags by JSON path, e.g. `./rules/tags/workbench.json`. Changing `name` does not change the path. Editing a built-in tag in the game saves an override under `rules/tags/`. `overrides` records the original script path so references stay valid. Restart after editing `rules/scripts/` directly. If an override exists, reset the tag to default and save first. Here is an ordinary player tag:

```json
{
  "name": "Workbench supplies",
  "itemIds": ["my_mod.special_tool"],
  "scriptFile": "./rules/scripts/workbench.js"
}
```

Put a complete function in `rules/scripts/workbench.js`. This one references the built-in Tools tag:

```js
function matches(item, context) {
    return context.group('./rules/scripts/tool.js') || item.roles.includes('tool');
}
```

An individual group may also use `scriptFile`. Candidate rules resolve scripts from `rules/`. You can embed the complete function in a `script` string; saving in settings writes it to a separate file. Legacy static lists in `rules/tags/definitions.json` still load.

Do not combine `script` and `scriptFile`. Ordinary tags can use `itemIds`. Visual tags require `"kind": "VisualSimilarity"` and a scoring script, and cannot use `itemIds`. This standalone ordinary tag could go in `rules/tags/charged.json`:

```json
{
  "name": "Has charge",
  "script": "function matches(item) { return item.batteryCharge !== null && item.batteryCharge > 0; }"
}
```

**Legacy bare `return` scripts no longer run.** Static tag IDs are preserved. Directory loading skips retired scripted groups but keeps other valid groups in the same rule. Back up the originals, then rewrite each old condition as `function matches(item, context) { ... }`. Replace `role('tool')` with a check of `item.roles` and `group('Tools')` with `context.group('./rules/scripts/tool.js')`. JSON-only `match` groups need no changes.
