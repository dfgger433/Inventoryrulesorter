# Inventory Rule Sorter guide

[Project home](../../README.md) · [简体中文](../zh_cn/README.md)

Inventory Rule Sorter is a mod for *Casualties: Unknown*. **Set rules in your backpack and sort an open container with the button beside it.** Other mods can use the same rules.

## AI disclosure

Generative AI assisted with documentation, dependency license checks and release package review. AI may miss details; the rights holders' original terms govern. In-game sorting uses local rules and scripts and needs no AI service or API key.

## Early release

In **0.1.0**, the rule format, default groups and UI may change. Compatibility depends on the game version and other mods. Back up your saves before trying the mod, and back up the plugin and its settings before upgrading. When reporting a problem, include game, plugin and dependency versions, steps to reproduce it and relevant log entries with personal information removed.

## Guide and installation

| Goal | Documentation |
| --- | --- |
| Get started | [Install or upgrade](#install-or-upgrade) · [Sort a container](#sort-a-container) · [Edit tags and rules in your backpack](#edit-tags-and-rules-in-your-backpack) |
| Write rules | [Syntax walkthrough](SYNTAX.md) · [Rule JSON](RULE-JSON.md) · [Tags and JavaScript](DYNAMIC-TAGS.md) · [JSON Schema](../inventory-rule.schema.json) |
| Understand the default order | [Default sorting and scoring](VISUAL-SIMILARITY.md) · [Material recipes](MATERIAL-RECIPE.md) · [Base game classification](VANILLA-CLASSIFICATION.md) · [Purpose groups](VANILLA-GROUPS.md) |
| Customize or integrate | [Material packs](MATERIAL-PACK-STRUCTURE.md) · [Add a language](#add-a-language) · [Build and install from source](#build-and-install-from-source) · [Sorting API](#api-for-other-mods) · [Block graph API](GRAPH-API.md) |
| Release and licensing | [Changelog](CHANGELOG.md) · [Project license](#license) · [Third-party notices and asset credits](#third-party-notices-and-asset-credits) |

## Install or upgrade

1. Close the game. Install [BepInEx 5](https://github.com/BepInEx/BepInEx/releases) and [CUCoreLib](https://github.com/jimmyking9999999/CUCoreLib).
2. For a fresh installation, extract the release ZIP and put the entire `InventoryRuleSorter` folder in the game's `BepInEx/plugins/` directory. Keep the bundled libraries, rules, languages and material packs together.
3. Check that `InventoryRuleSorter.dll` and `InventoryContainerSorter.dll` are directly inside `BepInEx/plugins/InventoryRuleSorter/`, then start the game. If the settings button is missing, check for an extra nested folder and look for loading errors in `BepInEx/LogOutput.log`.

**Do not extract over an existing setup.** Close the game. Back up the plugin folder and its two `.cfg` files from `BepInEx/config/` outside the plugins directory. Upgrade with the [installer from the source repository](#build-and-install-from-source), not included in the player ZIP. It migrates `rule-candidates/` and `default-tags/` and preserves your rule priority. To share or back up a current rule library, include the whole `rules/` folder, including scripts and name tables.

**Roll back or uninstall:** Close the game and move the plugin folder out of `BepInEx/plugins/`. To roll back, restore the matching plugin and configuration backups. Keep only one copy of the DLLs and leave dependencies used by other mods in place.

## Sort a container

1. Open a container and click the **sort icon** next to its slots. By default, items are separated by source, then grouped within each source by type, such as equipment, tools and containers.
2. Open your backpack and select **Sort** near the weight and customization area. Under **Rule priority**, rules run from top to bottom. Each rule breaks ties left by earlier rules. A new installation uses **Source mod → Default sorting** and offers three optional item ID rules.
3. Click **Save changes** and sort the container again. To put similar items from different sources together, try moving **Default sorting** to the top. Other mods using the shared profile will see the changes on their next sort.

Sorting only changes the local display order. It neither moves items nor writes the order to your save. Other players do not need the mod. Each container remembers its own order; new items appear at the end until you sort again.

| Goal | In Sort settings |
| --- | --- |
| Bind a shortcut | **Container → Sort key**. No key is bound by default. Click, then press a key, or press Esc while listening to clear it. The shortcut only works on an open container. |
| Reverse the entire result | **Container → Reverse sort order**. This differs from reversing one rule. |
| Change theme or language | In **Style**, choose the light or dark theme or an installed pack. The language can follow the game. Preview your choice immediately and save to keep it. |

### View group outlines

Outlines are off by default. Enable **Sort → Debug → Group outlines** and save to see group boundaries in the Debug preview or a compatible NEI catalog on the right. Contiguous slots in one group share an outer border. No active rules means no outlines. Set `CatalogSort = Rules` in NEI to use the saved profile. See [sorting differences in NEI 0.3.30](VISUAL-SIMILARITY.md).

## Edit tags and rules in your backpack

In **Sort → Custom tags**, ordinary tags select items by a static list of IDs or JavaScript. **Default sorting** is a separate tag for classification and scoring.

For example, go to **Custom rules → + New rule**, enter “Tools and materials first”, then select **Tools** followed by **Materials** under **Add custom tags**. The new rule starts at the top. Check **Sorting stages…**, click **Save changes** and sort again. Tools come first, then materials, then everything else. The previous rules still sort items within each group.

Use **Rule priority** to reorder or remove existing JavaScript groups, built-in item tag rules and mixed conditions. Edit their original files to change the conditions. For new conditions, use a custom tag. To write files by hand, start with the [syntax walkthrough](SYNTAX.md).

## Build and install from source

Use PowerShell 7, an SDK and runtime that support the .NET 8 test project, and a game installation with the prerequisites. Run one of these commands from the repository root. If the repository is not under the game's `mods/` directory, append `-GameRoot "<game directory>"`.

```powershell
# Upgrade: build Release, test and migrate settings
pwsh -NoProfile -File ./scripts/Install.ps1 -Build -Configuration Release

# Build, test, create the ZIP and SHA-256 file, install and verify the DLLs
pwsh -NoProfile -File ./scripts/Release.ps1

# Package and generate the checksum without installing
pwsh -NoProfile -File ./scripts/Release.ps1 -SkipInstall
```

The archive is `dist/InventoryRuleSorter-<version>.zip`, next to its `.zip.sha256` file. Close the game before installing. If it is running, the release script keeps the new archive and reports the failed installation. After closing the game, retry the same build with `pwsh -File ./scripts/Install.ps1 -Configuration Release`.

Build output is in `dist/<configuration>/InventoryRuleSorter/`. Replace `Release` with `Debug` in the first command to install a debug build. Shift-click **Sort** in the backpack for a sort preview. The standard Release build opens only the settings.

## Add a language

In `BepInEx/plugins/InventoryRuleSorter/`, copy each English template within its own directory. Give all three copies the same locale filename, such as `fr_fr.json`. Keep the keys, translate the strings and set `language.name` in the UI file to the menu label, such as `Français`. Use flat UTF-8 JSON objects. Keep placeholders such as `{0}` and `{1}`; you may reorder them.

| English template | Used for | French example |
| --- | --- | --- |
| [Lang/en_us.json](../../Lang/en_us.json) | UI, buttons and hints | `"common.save": "Enregistrer"` |
| [Lang/tags/en_us.json](../../Lang/tags/en_us.json) | Tag names and editor | `"tag.name.tool": "Outils"` |
| [Lang/rules/en_us.json](../../Lang/rules/en_us.json) | Rule names, descriptions and editor | `"rule.name.VisualSimilarity": "Tri par défaut"` |

Reopen backpack settings to discover the new language without rebuilding. **Follow game** recognizes language names or codes and treats `fr-FR` and `fr_fr` as equivalent. Set `language.aliases` in the UI file to other names used by the game, such as `"fr, French, French (France)"`, or omit it. You can also set `Language = fr_fr` or `Language = auto` under `[UI]` in the configuration. Missing files, broken JSON, missing or empty strings and invalid placeholders fall back to external English, then embedded English.

Built-in names use stable keys such as `rule.name.ModName` and `tag.name.tool`. Translate them in the corresponding language file. Use paths like `./rules/scripts/tool.js` in scripts and never put translated labels in `customTag`.

The UI file supports `style.pack.<pack ID>` and `key.<Unity KeyCode>`. In the rules file, use lowercase IDs for `rule.value.ModName.<mod ID>`, `rule.value.Category.<category ID>` and `rule.value.EquipmentSlot.<slot ID>`. Preserve case for `rule.group.<original group name>`. Untranslated third-party content displays its original name. Sorting and saving use the original IDs.

Opening the editor or saving a profile adds custom names to the `default` objects of two UTF-8 JSON files without replacing existing entries. Keep the original names for rule and script references. Add translations under the same keys for each locale, then reopen the editor:

| Name table relative to the plugin | English example |
| --- | --- |
| [rules/custom-names.json](../../rules/custom-names.json) | `"en_us": {"rule.custom.Group.随身物品": "Essentials"}` |
| [rules/scripts/custom-names.json](../../rules/scripts/custom-names.json) | `"en_us": {"tag.custom.补给": "Supplies"}` |

Lookup tries the current language, `en_us`, `default`, then the player's original name. There is no automatic translation. The tag picker recognizes both original and translated names. Name tables are not candidate rules and the installer preserves existing tables.

## API for other mods

`DynamicTagCondition.FromJavaScript(source)` compiles a named `matches` function into a group condition. Existing mods can still build rules in memory with `RuleGraphV1` and sort through `InventorySortApi`. See [JavaScript rules](DYNAMIC-TAGS.md) and [V1 API compatibility](GRAPH-API.md).

Reference `InventoryRuleSorter.dll` and declare the BepInEx dependency `casualtiesunknown.inventoryrulesorter`. Call the game adapter on the Unity main thread after the item catalog initializes. The engine itself only needs caller-provided metadata and can sort any list.

```csharp
using InventoryRuleSorter;

IReadOnlyList<global::Item> ordered = GameItemCatalog.Sort(myItems);
var catalog = InventorySortApi.Sort(GameItemCatalog.GetItems());
var active = InventorySortApi.CurrentProfile;

// Apply local rules to a particular list.
var local = new SortProfile(new[] {
    new SortRule(RuleKind.Category, orderedValues: new[] { "medical", "tool" }),
    new SortRule(RuleKind.Name),
});
var customOrder = InventorySortApi.Sort(myRows, row => row.SortMetadata, local);

// Read a directory from your mod for this sort only.
var imported = InventorySortApi.LoadRuleDirectory(myRulesDirectory);
var orderedRows = InventorySortApi.Sort(myRows, row => row.SortMetadata, imported);

// Or compose a profile from an individual rule.
var categoryRule = InventorySortApi.LoadRuleFile(myRulePath);
var singleRuleProfile = new SortProfile(new[] { categoryRule });
```

`LoadRuleFile` reads one JSON rule. `LoadRuleDirectory` follows `enabled.json` and supports older directories without a manifest. Neither changes the shared profile. `GameItemCatalog.TryGetItem` looks up a definition by ID; `Describe` reads an instance's current condition. `SetCurrentProfile` updates the process-wide profile. Backpack settings persist player changes to disk. Sorting returns a new list and keeps the input order of ties.

## Porting rules

The priority sequence, reversal and stable comparisons follow InventoryBogoSorter. Name, ID, source, condition and count have corresponding rules. Category and slot use the game's `category` and `wearSlotId`. Source uses CUCoreLib ownership and BepInEx display names, with stable source IDs for multilingual setups. Missing metadata follows the rule's missing-value policy. Minecraft ore dictionary and NBT data have no equivalent here. Count applies to caller-supplied stack or group metadata.

## License

The project's original code, rule scripts and documentation are licensed under the [GNU Lesser General Public License, version 3 only](../../LICENSE) (`LGPL-3.0-only`). Assets, third-party libraries and NEI preview code retain their own licenses.

When distributing the plugins, retain copyright and license notices, include both the LGPL v3 and GPL v3 texts, and provide the corresponding source for the distributed version as required by the license. The GPL v3 text is in `COPYING` at the repository root and in `licenses/GPL-3.0.txt` in the release package.

## Third-party notices and asset credits

- **Bundled libraries:** Jint (BSD-2-Clause), Acornima (BSD-3-Clause) and System.Runtime.CompilerServices.Unsafe (MIT). Full notices are in `licenses/` in the ZIP. [Versions and attribution](THIRD_PARTY_NOTICES.md#bundled-runtime-libraries)
- **UI textures:** Both themes adapt local NEI textures. The Modernity-GTNH-UI light theme license text specifies CC BY-NC-SA 4.0, but its badge links to 3.0. Modernity-GTNH-Dark-UI and Applied Energistics 2 GUI textures use CC BY-NC-SA 3.0. Give credit, keep sources and modification notes, use the textures only for noncommercial purposes and share adaptations on the same terms. [Sources and original licenses](THIRD_PARTY_NOTICES.md#ui-textures)
- **Container sort icon:** The fallback icons were drawn for this project. Neither the Inventory Bogo Sorter JAR nor its icons are bundled. [Light icon notice](../../resourcepacks/default/assets/inventorycontainersorter/notice.txt) · [Dark icon notice](../../resourcepacks/modernity_dark/assets/inventorycontainersorter/notice.txt)
- **External dependencies and preview:** BepInEx 5 and HarmonyX (MIT) and CUCoreLib (LGPL v3) are installed separately. The standard Release excludes the preview code adapted from NEI (LGPL-3.0-or-later). [Dependencies and preview distribution terms](THIRD_PARTY_NOTICES.md#external-dependencies-and-optional-code)

## Credits

Special thanks to **ModJam3**, **Inventory Bogo Sorter**, **Modernity-GTNH**, **CUCoreLib** and **Together**.

Inventory Bogo Sorter inspired rule priority and stable sorting. Modernity-GTNH provided artwork for both themes. CUCoreLib provides item provenance. Thanks also to contributors to NEI, Applied Energistics 2, BepInEx, HarmonyX and the runtime libraries. See [third-party notices](THIRD_PARTY_NOTICES.md) for attribution, modifications and terms.
