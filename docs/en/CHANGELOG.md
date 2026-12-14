# Inventory Rule Sorter changelog

[Guide](README.md) · [简体中文](../zh_cn/CHANGELOG.md)

[Rule format](RULE-JSON.md) · [Third-party notices](THIRD_PARTY_NOTICES.md)

## 0.1.0 (release)

- The main plugin and the container plugin now share release version 0.1.0. Install them as a pair. Do not mix them with early development builds that have the same version number.
- The project's original code, rule scripts and documentation changed from MIT to the [GNU Lesser General Public License, version 3 only](../../LICENSE) (`LGPL-3.0-only`).
- Third-party textures retain their [original licenses](<THIRD_PARTY_NOTICES.md#ui-textures>), credits and modification notes. The textures and sorting behavior have not changed.

## Development history

The numbers below identify builds from before the release. They are not newer than release 0.1.0.

### 0.16.1

- Clarified that the MIT License covers the project's original code, rule scripts and documentation. The package now includes the license text, third-party notices and applicable runtime library licenses. Documented texture sources and license versions.
- Reorganized the installation, upgrade and usage instructions. Added acknowledgments, an AI use disclosure and a note about the early release. Sorting behavior did not change.

### 0.16.0

Moved the nine built-in tag definitions to `rules/tags/defaults/`. The installer migrates definitions from the old `default-tags/` directory and removes directories only when empty. Player tags and overrides stay in `rules/tags/`. Script references and the order of enabled rules stay the same. Back up or copy the entire `rules/` directory to keep a profile intact.

### 0.15.x

- **0.15.1**: When a UI such as UIT hides or disables the base game backpack, or NEI opens a recipe popup, the settings button and tooltip disappear and no longer intercept clicks. The button remains available when only the NEI sidebar is open.
- **0.15.0**: The installer migrates rules, scripts and name tables from the old `rule-candidates/` directory to `rules/`. Use [enabled.json](<../../rules/enabled.json>) to control which rules run and in what order. Disabling a rule keeps its definition. Scripts now live in `rules/scripts/`, and tag paths used by older scripts still work.

### 0.14.x

- **0.14.4**: Reordered the [base game purpose groups](<VANILLA-GROUPS.md>). If a custom script matches a full `item.vanillaGroup` key, update its numeric prefix to reflect the new order.
- **0.14.3**: Completed the English and Chinese text for rule details, tag hints, categories, slots, hotkeys and script errors. Light and dark scrollbars keep their original colors on hover and drag. NEI is not required.
- **0.14.2**: Built-in names now use stable translation keys, so switching languages does not change script references. Upgrades preserve separate name tables for [custom rules](<../../rules/custom-names.json>) and [custom tags](<../../rules/scripts/custom-names.json>).
- **0.14.1**: Lists and multiline text fields use scrollbars from the current theme only when their content overflows.
- **0.14.0**: The interface can follow the game's language or use a language you select. UI, tag and rule translations are separate and fall back to English. Renamed “Keep visually similar items together” to “Default sorting”. Added the Storage containers, Liquid containers, Other mod items, Base game purpose groups and Other items tags. Adjusted content borders and the centering of text and icons.

### 0.11 to 0.13

- **0.13.1**: Moved bundled JavaScript files out of the build scripts directory.
- **0.13.0**: Added support for previewing, switching and saving light and dark themes and custom material packs. Updated button feedback and textures. The sort button switches sides when there is too little room outside the container panel. Icons can come from a local Inventory Bogo Sorter JAR, with fallback icons when no JAR is configured.
- **0.12.1**: Both plugins share the `TexturePack` setting. Separate namespaces let a pack replace backpack and container textures independently.
- **0.12.0**: Rules and scripts now reference tags by relative path. Old name references still load and are converted to paths when saving rules. Handwritten scripts are not rewritten.
- **0.11.0**: Added the separate Inventory Container Sorter plugin with a sort button, a hotkey and an option to reverse the order. Sorting changes only the local display. Each container remembers its own order, which is not written to the game save.

### 0.8 to 0.9

- **0.9.1**: The editor now uses Modernity light and dark panels, buttons, switches and input fields.
- **0.9.0**: The custom rules page now uses custom tags. The default and candidate visual sorting rules share a tag. Classification and scoring scripts moved to the custom tags page. Stock rules migrate automatically, while user-written scripts continue to run with their existing settings.
- **0.8.6**: Foods such as bowls of cereal, cereal flakes and bread now belong to “Grains and baked goods”. Their liquid capacity no longer puts them in a container group.
- **0.8.5**: The Mini Flesh Rebuilder now belongs to “First aid and resuscitation equipment” under medical items, not tools.
- **0.8.4**: The Mini Flesh Rebuilder no longer counts as a storage container. Medicines, syringes and pure liquids listed in the catalog no longer count as liquid containers. Base game batteries form a separate group before materials, ordered small, medium, then large.
- **0.8.3**: Within each source, recipe material families and ordinary materials now appear together after the other groups and before ungrouped items.
- **0.8.2**: Within each source, equipment, tools, storage containers and liquid containers come first. Containers sort by increasing maximum load or capacity. Base game items keep their material families and purpose groups. Sorting within a group takes liquid contents, crafting dependencies and shared runs of characters in item IDs into account. Ungrouped items come last.

## Migrating old profiles

The installer identifies older bundled visual sorting scripts by their contents and updates them. If the stock material rule is the only stock rule present, the visual rule replaces it at the same priority. If the two stock rules are adjacent, the installer removes the separate material rule because its behavior is now part of the visual rule. Custom rules, edited scripts and empty rule directories are preserved.

When upgrading from **development version 0.6.0 or earlier**, the installer replaces a complete set of old factory defaults or a profile containing only the old stock ID rules with the current defaults. If a single visual rule was the only extra rule enabled alongside the old defaults, the installer keeps that rule and its custom weights. In profiles mixing the old defaults with other custom rules, the installer removes the stock ID sort rules and preserves the order of the remaining rules.
