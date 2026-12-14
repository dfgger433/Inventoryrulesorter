# Rule syntax

[Guide](README.md) · [简体中文](../zh_cn/SYNTAX.md)

Paths below start at `BepInEx/plugins/InventoryRuleSorter/`. Close the game and back up the entire `rules/` folder first. Use UTF-8 JSON with double quotes, no comments and no trailing commas. **Put each rule in its own file and set the active order in the manifest.** These examples start from the shipped profile. For an existing profile, insert filenames into your current list.

## 1. Sort by a field

Put this in `rules/medical-first.json`. `kind` selects the comparison. `name` is the display label and defaults to the filename without its extension. `descending` defaults to `false`. `orderedValues` ranks specific text values first.

```json
{
  "$schema": "../docs/inventory-rule.schema.json",
  "name": "Medical supplies first",
  "kind": "Category",
  "descending": false,
  "orderedValues": ["medical", "tool"]
}
```

Edit [rules/enabled.json](../../rules/enabled.json) to put the new file before the two default rules, then restart the game and sort a container:

```json
{ "enabled": ["medical-first.json", "mod-name.json", "visual-similarity.json"] }
```

Expect `medical`, then `tool`, then the remaining categories ordered by category ID. Within each category, items sort by source mod, then by default sorting. Complete ties keep their input order. Add `Category` to the manifest by hand; it is not a candidate under **+ Add rule**.

## 2. Promote selected items only

To put bandages before other medical supplies **without splitting the rest by category**, replace the contents of `medical-first.json` with this `Group` rule. Leave the manifest unchanged:

```json
{
  "kind": "Group",
  "name": "First aid first",
  "groups": [
    { "name": "Bandages", "match": { "Id": ["bandage", "sterilizedbandage"] } },
    { "name": "Other medical supplies", "match": { "Category": ["medical"] } }
  ]
}
```

The first matching group wins. `match` uses AND across fields and OR within each array. For example, `"match": {"Category":["medical"],"Tag":["a","b"]}` requires the `medical` category and either built-in item tag `a` or `b`. Use strings even for numbers and booleans: `["0"]`, `["true"]`. Unmatched items come last and continue to the next rule together. See [rule JSON](RULE-JSON.md) for every field.

## 3. Reuse a condition with a tag

To prioritize bandages and items containing water, create a tag in `rules/tags/supplies.json`:

```json
{
  "name": "Supplies",
  "itemIds": ["bandage", "sterilizedbandage"],
  "scriptFile": "./rules/scripts/supplies.js"
}
```

Put this function in `rules/scripts/supplies.js`. A static ID match succeeds immediately. Otherwise the function's boolean result decides membership. For a static list alone, omit `scriptFile` and the script.

```js
function matches(item) {
    return item.hasLiquid('water');
}
```

Create `rules/supplies-first.json`. Here `CustomTag` points to the **tag definition**, not its internal JS file. Built-in tags use their shipped script paths, such as `./rules/scripts/tool.js`.

```json
{
  "name": "Supplies first",
  "kind": "Group",
  "groups": [
    { "name": "Supplies", "match": { "CustomTag": ["./rules/tags/supplies.json"] } }
  ]
}
```

Replace the first rule in `rules/enabled.json`, restart and sort:

```json
{ "enabled": ["supplies-first.json", "mod-name.json", "visual-similarity.json"] }
```

Bandages and items containing `water` come first. Empty bottles do not match. List only rules in the manifest, not tags or scripts. For a one-off test, a group can use `script` or `scriptFile` instead of `match`. Choose exactly one of the three. See [script entry points, item fields and lookups](DYNAMIC-TAGS.md).

## 4. Customize default sorting

A boolean condition selects members. A visual rule classifies items and scores how close they are. The [shipped rule](../../rules/visual-similarity.json) uses a top-level `customTag` with a lowercase initial and a single string value:

```json
{ "kind": "VisualSimilarity", "customTag": "./rules/scripts/visual-similarity.js" }
```

To change how neighbors are scored, edit `score(distance)` under **Custom tags → Default sorting**. For classification, see `classifyItem(item, context)`. Do not use `matches` as a scoring function. See [default sorting and scoring](VISUAL-SIMILARITY.md).

## 5. Verify or recover

- **No change:** Check filenames, extensions and priority in the manifest. Later rules cannot override decisions made earlier. Restart after manual edits and click sort again.
- **Load failure:** Check `BepInEx/LogOutput.log` for the file and any line and column numbers. Check spelling, references and cycles. The [JSON Schema](../inventory-rule.schema.json) above validates rules only, not manifests, tags or scripts.
- **Disable or restore:** Remove a filename to disable that rule. `{"enabled": []}` turns off all rules. Deleting the manifest enables legacy loading. A broken tag may still load; fix it or restore the entire backup. The settings editor keeps the previous library in the sibling `rules.bak/` folder.
