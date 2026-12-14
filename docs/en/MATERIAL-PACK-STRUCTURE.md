# Inventory material packs

[Guide](README.md) · [简体中文](../zh_cn/MATERIAL-PACK-STRUCTURE.md)

The backpack button, editor and container sort button share `resourcepacks/<pack-id>/` next to the two plugin DLLs. Open **Style** in the rule editor, choose a pack in the dropdown to preview it, then **Save changes** to apply without restarting. Cancel or close to revert. The default is [Modernity Light](<../../resourcepacks/default/pack.json>) (`default`); [Modernity Dark](<../../resourcepacks/modernity_dark/pack.json>) is `modernity_dark`. The choice is stored under `[UI]` → `TexturePack` in `BepInEx/config/casualtiesunknown.inventoryrulesorter.cfg`. New folders are discovered at startup.

Optional: set `[UI]` → `BogoSorterJar` to an absolute path to your local Inventory Bogo Sorter JAR (use `/` separators) before launch. Both bundled styles read `assets/bogosorter/textures/gui/settings.png` and `sort.png` as icon masks. No Java code is run. The archive is not distributed; an empty path, missing icon or unreadable file uses the corresponding standalone graphic. Custom packs keep their own icons.

Each directory ID starts with a lowercase ASCII letter or digit and can contain up to 48 lowercase ASCII letters, digits, underscores, or hyphens. A pack has this layout:

```text
resourcepacks/<pack-id>/
├─ pack.json
└─ assets/
   ├─ inventoryrulesorter/
   │  ├─ screens/editors/rule_editor.json
   │  ├─ textures/gui/editor/controls.png
   │  ├─ textures/gui/editor/scrollbar.png
   │  └─ notice.txt
   └─ inventorycontainersorter/
      ├─ screens/containers/container.json
      ├─ textures/gui/container/upgrade_sorting.png
      └─ notice.txt
```

The folder and texture names follow NeoForge's [identifier](https://docs.neoforged.net/docs/misc/identifier/) and [GUI texture](https://docs.neoforged.net/docs/1.21.1/gui/screens/#textures) conventions. Use the owning mod's lowercase `namespace:textures/gui/...png` and `/` separators. This loader accepts lowercase ASCII letters, digits, `_` and `-` in texture path segments and file stems. `pack.json`, `screens/` and image keys such as `sortIcon` are specific to this Unity plugin, not a Minecraft resource pack format.

## Container button

To replace only the container icon, supply `pack.json` with a `name` and a 16×16 PNG at `assets/inventorycontainersorter/textures/gui/container/upgrade_sorting.png`. For another size or atlas, override `images.sortIcon` in [container.json](<../../resourcepacks/default/assets/inventorycontainersorter/screens/containers/container.json>) with the desired `texture` and `srcRect`. This does not change the backpack icon. If the selected icon is missing or invalid, the button tries the default pack's icon and then the embedded icon. The container uses the same four background frames as the editor buttons.

## Backpack and rule editor

`pack.json` declares `name` as a string or an object keyed by language IDs, for example `en_us`, `zh_cn` or `fr_fr`. An active UI translation for `style.pack.<pack-id>` takes precedence. Otherwise the editor uses the manifest's active language, then `en_us`, then the pack ID. Set `dark` to `true` for light text on dark surfaces. An individual image can override `dark`: the dark pack uses `false` on pale blue button faces for dark lettering. See the [default screen definition](<../../resourcepacks/default/assets/inventoryrulesorter/screens/editors/rule_editor.json>) for the supported image keys.

| Image keys | Usage |
| --- | --- |
| `sortIcon` | Settings icon on the backpack button and in the editor title. |
| `closeIcon`, `arrowDown`, `arrowUp` | Close button and collapsed/expanded style picker indicators. |
| `panel`, `header` | Outer frame and title bar. |
| `button`, `buttonHover`, `buttonPressed`, `buttonDisabled`, `selected`, `primary` | Normal, highlighted, pressed, disabled, selected and main action faces. Use the same border across button states. |
| `toggleOff`, `toggleOffHover`, `toggleOn`, `toggleOnHover` | Switch and hover frames, each 22×12 in the bundled packs. The adjacent state label is also clickable. |
| `input`, `inputFocused` | Content areas, single-line fields and multiline editors. Only editable fields use the focused image. Use the same border for both states. |
| `scrollTrack`, `scrollThumb` | NEI-style vertical scrollbar for overflowing lists and multiline editors. The 16×22 track preserves 4 pixels on each side and 3 at each end (`borderY` overrides `border` vertically for scroll frames). The 12×18 thumb preserves 2 pixels on every edge. |
| `scrollThumbHover`, `scrollThumbPressed` | Optional overrides with the same borders as `scrollThumb`. Both bundled packs keep the normal thumb during hover and drag. |

An image entry has a namespaced `texture` path and `srcRect` specified in pixels from the PNG's top-left corner. `border` is the number of source pixels each edge keeps when stretched. Omit `border` or use `0` to stretch the full image. Use `"mask": true` on a white icon to apply the button's text color. PNG-only overrides inherit the default crop but keep their original colors. An invalid crop or unavailable PNG falls back to the default pack's image and crop. Missing frames use plain bordered surfaces.

Keep the license and attribution when sharing these images. See the [Modernity Light](<../../resourcepacks/default/assets/inventoryrulesorter/notice.txt>), [Modernity Dark](<../../resourcepacks/modernity_dark/assets/inventoryrulesorter/notice.txt>) and [container icon](<../../resourcepacks/default/assets/inventorycontainersorter/notice.txt>) notices. The [UI texture licenses](THIRD_PARTY_NOTICES.md#ui-textures) explain the conditions for sharing adaptations.
