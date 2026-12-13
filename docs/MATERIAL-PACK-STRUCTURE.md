# Inventory material packs

The backpack button, editor and container sort button share `resourcepacks/<pack-id>/` next to the two plugin DLLs. Set `[UI]` → `TexturePack` in `BepInEx/config/casualtiesunknown.inventoryrulesorter.cfg` to `default` for [Modernity Light](<../resourcepacks/default/pack.json>) or `modernity_dark` for [Modernity Dark](<../resourcepacks/modernity_dark/pack.json>) (initial setting). Restart the game after changing packs.

Each directory ID starts with a lowercase ASCII letter or digit and can contain up to 48 lowercase ASCII letters, digits, underscores, or hyphens. A pack has this layout:

```text
resourcepacks/<pack-id>/
├─ pack.json
└─ assets/
   ├─ inventoryrulesorter/
   │  ├─ screens/editors/rule_editor.json
   │  ├─ textures/gui/editor/controls.png
   │  └─ notice.txt
   └─ inventorycontainersorter/
      ├─ screens/containers/container.json
      ├─ textures/gui/container/upgrade_sorting.png
      └─ notice.txt
```

The folder and texture names follow NeoForge's [identifier](https://docs.neoforged.net/docs/misc/identifier/) and [GUI texture](https://docs.neoforged.net/docs/1.21.1/gui/screens/#textures) conventions. Use the owning mod's lowercase `namespace:textures/gui/...png` and `/` separators. This loader accepts lowercase ASCII letters, digits, `_` and `-` in texture path segments and file stems. `pack.json`, `screens/` and image keys such as `sortIcon` are specific to this Unity plugin, not a Minecraft resource pack format.

## Container button

To replace only the container icon, supply `pack.json` with a `name` and a 16×16 PNG at `assets/inventorycontainersorter/textures/gui/container/upgrade_sorting.png`. For another size or atlas, override `images.sortIcon` in [container.json](<../resourcepacks/default/assets/inventorycontainersorter/screens/containers/container.json>) with the desired `texture` and `srcRect`. This does not change the backpack gear. If the selected icon is missing or invalid, the button tries the default pack's icon and then the embedded icon.

## Backpack and rule editor

`pack.json` declares `name` as a string or an object with `en_us` and `zh_cn` entries. Set `dark` to `true` for light text on dark surfaces. An individual image can override `dark`: the dark pack uses `false` on pale blue button faces for dark lettering. See the [default screen definition](<../resourcepacks/default/assets/inventoryrulesorter/screens/editors/rule_editor.json>) for the supported image keys.

| Image keys | Usage |
| --- | --- |
| `sortIcon` | Transparent gear on the backpack button and in the editor title. |
| `panel`, `header`, `well` | Outer frame, title bar and recessed content areas. |
| `button`, `buttonHover`, `buttonPressed`, `buttonDisabled`, `selected`, `primary` | Normal, highlighted, pressed, disabled, selected and main action faces. Use the same border across button states. |
| `toggleOff`, `toggleOffHover`, `toggleOn`, `toggleOnHover` | Switch and hover frames, each 22×12 in the bundled packs. The adjacent state label is also clickable. |
| `input`, `inputFocused` | Single-line fields and multiline editors. Use the same border for both states. |

An image entry has a namespaced `texture` path and `srcRect` specified in pixels from the PNG's top-left corner. `border` is the number of source pixels each edge keeps when stretched. Omit `border` or use `0` to stretch the full image. An omitted image entry uses the default crop in the selected pack's PNG. An invalid crop or unavailable PNG falls back to the default pack's image and crop. If both images are unavailable, the editor uses plain surfaces and the Unity button style.

Keep the license and attribution when sharing these images. See the [Modernity Light](<../resourcepacks/default/assets/inventoryrulesorter/notice.txt>), [Modernity Dark](<../resourcepacks/modernity_dark/assets/inventoryrulesorter/notice.txt>) and [container icon](<../resourcepacks/default/assets/inventorycontainersorter/notice.txt>) notices.
