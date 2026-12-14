# Default sorting (formerly “Visual similarity”)

[Guide](README.md) · [简体中文](../zh_cn/VISUAL-SIMILARITY.md)

A fresh install groups items by **Source mod** first, then applies **Default sorting** within each source. The [default visual rule](../../rules/visual-similarity.json) uses a relative path to refer to the [visual tag](../../rules/tags/defaults/visual-similarity.json). In the tag's script, `classifyItem(item, context)` assigns items to groups and `score(distance)` measures how similar two items in a group are.

The source is [rules/scripts/visual-similarity.js](../../rules/scripts/visual-similarity.js). After installation, the rule still uses the plugin-relative path `./rules/scripts/visual-similarity.js`.

## Group order

The visual stage only sorts items that tied under all earlier rules. Within each tie, both ascending and descending sorts keep the following group order.

| Order | Items and order within the group |
| --- | --- |
| 1. Equipment | Items matching the equipment tag. Sort by slot ID, then by icon family within the slot. A custom tag can also put equipment without a slot here. |
| 2. Tools | Tools with one quality come first: `cutting`, then `hammering`, then other qualities by ID. Tools with multiple qualities follow in order of increasing quality count. Tools with no qualities come last in this group. |
| 3. Containers | Storage containers in order of increasing maximum load (kg), ignoring the weight of the contents. The base game's Mini Flesh Rebuilder goes in the first aid and resuscitation equipment group instead. |
| 4. Liquid containers | Includes empty bottles. Sort by increasing maximum capacity (mL). Excludes medicines, medical supplies, syringes and standalone liquids in the catalog. Classification depends on the container itself: a canteen filled with medicine is still a canteen. In both container groups, unknown capacities come last. |
| 5. Other groups | Base-game items are grouped by [purpose](VANILLA-GROUPS.md). In fallback mode, consumed ingredients and their products share one recipe group instead of being split into base-game material families. |
| 6. Materials | The last of the defined groups. Items with a [recipe dependency family](MATERIAL-RECIPE.md) come first, followed by ordinary materials with neither a family nor a purpose group. |
| Last: ungrouped | Items that did not enter any of the groups above. |

**Fallback mode.** By default, modded items skip base-game material families and purpose groups. A material tag alone or a tool that only supplies a quality does not establish a consumption relationship. If the item matches the entire group condition of a source-specific `Group` rule containing `ModId` or `ModName`, it can still use material grouping. You can also put a source-specific check before the generic branch of `classifyItem`, for example `if (item.modId === 'example.mod') return 'material';`. Enabled custom rules higher in the list still run first.

**The order of checks differs from the display order.** The default script uses calls such as `context.group('./rules/scripts/equipment.js')` to check `equipment.js`, `tool.js`, `container.js`, `liquid-container.js`, `fallback.js`, `vanilla.js` and `other.js` in that order, returning on the first match. Remaining items go to materials if `item.isRecipeMaterial` or `context.group('./rules/scripts/material.js')` is true. Otherwise the script returns `'other'`. Saving an edited tag definition updates both visual sorting and group outlines. See the [default criteria for built-in tags](DYNAMIC-TAGS.md).

**Lower tool levels come first within a group.** For a single quality, compare its level directly. For several qualities, list each tool's levels from highest to lowest and compare them one position at a time. `[2, 2]` precedes `[3, 0]` because its highest level is 2 rather than 3. `[3, 0]` precedes `[3, 1]` because their highest levels tie and 0 is lower than 1.

**Order within a group.** For equal-capacity liquid containers, entries with liquid crafting qualities come first, then those with only liquid IDs, then empty bottles, then unknown states. Within a state, compare qualities first and actual liquid IDs second. Where the remaining items tie and the group supports recipe ordering, the sorter tries to place consumed ingredients before their products. A tool that merely supplies a quality is not an ingredient. The sorter favors IDs with longer shared contiguous substrings, using visual scores to break ties. Descending order still keeps smaller capacities first and ingredients before products.

`classifyItem(item, context)` can query the current profile with `context.group('relative path to tag')`. It can return `'equipment'`, `'tool'`, `'container'`, `'liquid-container'`, `'material-recipe'`, `'material'`, `'vanilla'`, `'fallback'` or `'other'`. For `'material'`, the engine uses `item.materialGroup` to identify the recipe dependency family. For a base-game item without a recipe family but with an `item.vanillaGroup`, the bundled script returns `'vanilla'` to use that purpose group. A custom script must return `'vanilla'` to opt in. `'material-recipe'` still selects the legacy first-tier material families. Existing scripts using `isTool(item)` or only `score(distance)` still work: equipment by slot first, tools next and everything else in one final group.

**How are equipment families determined within a slot?** The sorter examines the nontransparent part of the icon, ignoring transparent margins and color. It classifies the silhouette as wide, compact or tall, then the pixel center of mass as high, centered or low. Helmets made of different materials share a family if their slot and both icon features match. If the icon is missing, unreadable or packed in a format that prevents sampling, the sorter uses the wearable's drawing offset (`wearableVisualOffset`). Items missing both features form a separate group within that slot.

## Enable the rule in an existing profile

Choose **Default sorting** under **Sort → Rule priority → + Add rule**, or select this tag on its own under **Custom rules**. Put it first to organize the whole list. Put it after a category rule to apply the groups and scores separately within each category.

To enable it manually, add the filename [visual-similarity.json](../../rules/visual-similarity.json) to the `enabled` array in [enabled.json](../../rules/enabled.json). You do not need to copy the script. A minimal rule is:

```json
{ "kind": "VisualSimilarity", "customTag": "./rules/scripts/visual-similarity.js" }
```

Edit the script under **Sort → Custom tags → Default sorting** and select **Save changes**. The override definition goes in `rules/tags/`, with `scriptFile` pointing into the plugin's `./rules/scripts/` directory. Select **Reset to default** and save to clear the override. When writing a visual tag by hand, set `"kind": "VisualSimilarity"`, supply `name` and either `scriptFile` or `script`, and omit `itemIds`. This tag does not affect older rules that reference their own script directly.

## Adjust the weights

`function score(distance)` scores a pair of items in the same group. `distance('FieldName')` returns a value from `0` to `1`. Smaller values mean greater similarity. Two missing values count as `0` and one missing value as `1`. The default script uses features such as icon name, icon aspect ratio, category, tags and display name. The spelling of the item ID does not enter the score. Icon name and aspect ratio come from sprite metadata. Other features still work when the icon is missing. For the full field definitions, see `src/InventoryRuleSorter/Core/ItemInfo.cs` in the repository.

Increase a feature's coefficient to give it more weight. This example compares only icon name and aspect ratio:

```js
function score(distance) {
    return 8 * distance('IconName') + 5 * distance('IconAspect');
}
```

You can also store intermediate results. This example takes the larger of the two icon differences, then adds the tag difference:

```js
function score(distance) {
    const icon = 8 * distance('IconName');
    const shape = 5 * distance('IconAspect');
    return Math.max(icon, shape) + 3 * distance('Tags');
}
```

- Category, slot and component types use equality checks. Use `distance('IconShape')` for icon silhouette families and `distance('WearableVisualOffset')` for wearable drawing offsets. Item and icon names are compared by shared characters and adjacent character pairs. Chinese names need no word segmentation.
- Tags, crafting qualities, recipe roles, liquids and batteries give clues to purpose and state. Numbers use relative differences so units of price or capacity do not outweigh appearance. The default script gives lower weights to frequently changing fields such as count, durability and remaining charge.
- Call `distance` directly with a literal, case-sensitive field name. Every referenced field affects which items tie, including fields weighted at zero. To leave a field for a later rule, remove the call entirely.
- A single `return` expression made up of nonnegative numbers, `distance`, `+` and `*` with finite weights compiles once and bypasses the JS engine during comparison. Other scripts can use `const`, `let`, ordinary helper functions, conditionals and `Math.abs/min/max/round/ceil/floor/trunc/sqrt/pow/hypot`. Dates, randomness, host objects and dynamic code construction are unavailable. Each call has independent local state and must return a finite, nonnegative **number**. Strings are not converted to numbers.
- Files on disk no longer accept a bare `return`. Wrap an old numeric expression in `function score(distance) { ... }`. Only the C# API still accepts the old single-`return` weight expression. JSON-only rules need no changes.

## Sorting guarantees

Equipment is arranged only within the same slot and family, and tools only within the same group and level sequence. Within a material family, recipe dependencies determine order. Crafting tiers help order independent recipes without splitting a family into rigid bands. Ordinary materials with no dependency family follow grouped materials. Descending order can change which items are adjacent within a group, but never reverses slots, families, tool groups or levels.

For **10 or fewer** distinct feature combinations in a scoring pass, the sorter finds the exact minimum total difference between neighbors. For larger sets it uses a deterministic nearest-neighbor approximation. This optimum applies only to the visual score: recipe constraints and ID ordering can still adjust the result. Items equivalent on every referenced field tie on visual score. If the entire visual rule ties, later rules decide. If those also tie, input order is preserved.

Other mods can call `InventorySortApi.Sort` or pass the same snapshots they intend to sort to `RuleSorter.CreateComparer(profile, inputOrder)`. For the same earlier rule results and visual group, unfamiliar snapshots added later follow the ranked ones. `CreateComparer(profile)` without a reference sequence skips the visual stage.

## View group outlines

Enable **Sort → Debug → Group outlines** and select **Save changes**. The Debug sort preview and the right-hand catalog in compatible NEI versions, including search results, draw outlines from the enabled rules. With no rules enabled, there are no outlines. For **Source mod → Default sorting**, the outer outline separates sources and the inner outline separates equipment slots, tool quality groups, material groups and other groups. Equipment families within a slot and tool levels affect order but do not add outlines. A `Group` rule outlines the first group each item matches, including script or tag conditions, or the unmatched group.

Outlines follow the outside edges of same-group cells that touch above, below, left or right on the current page. They do not span empty cells or change the order. Each cell edge shows at most two layers: a thick outer line and a thin inner line. You can inspect the groups in NEI searches or other sort modes even when members of a group are not contiguous.

Outlines work independently of sort mode. To apply this group order in NEI, set `CatalogSort = Rules` and put the visual rule first. NEI 0.3.30 was verified to display the resulting order directly in this configuration, allowing a group to span multiple sources. With a different first rule, NEI keeps items from the same source together and puts liquids at the end of that source. See [settings and preview](README.md#view-group-outlines).
