# Rule editor material packs

The backpack settings button and editor load the same pack from `resourcepacks/<pack-id>/` next to the plugin DLL. Set `[UI]` → `TexturePack` in `BepInEx/config/casualtiesunknown.inventoryrulesorter.cfg` to `default` for [Modernity Light](<../resourcepacks/default/pack.json>) or `modernity_dark` for [Modernity Dark](<../resourcepacks/modernity_dark/pack.json>) (initial setting). Restart the game after changing packs.

Each directory ID starts with a lowercase ASCII letter or digit and can contain up to 48 lowercase ASCII letters, digits, underscores, or hyphens. A pack has this layout:

```text
resourcepacks/<pack-id>/
├─ pack.json
└─ assets/inventoryrulesorter/
   ├─ screens/editors/rule_editor.json
   └─ textures/gui/editor/controls.png
```

`pack.json` declares `name` as a string or an object with `en_us` and `zh_cn` entries. Set `dark` to `true` for light text on dark surfaces. An individual image can override `dark`: the dark pack uses `false` on pale blue button faces for dark lettering. See the [default screen definition](<../resourcepacks/default/assets/inventoryrulesorter/screens/editors/rule_editor.json>) for the supported image keys.

| Image keys | Usage |
| --- | --- |
| `sortIcon` | Transparent gear on the backpack button and in the editor title. |
| `panel`, `header`, `well` | Outer frame, title bar and recessed content areas. |
| `button`, `buttonHover`, `buttonPressed`, `buttonDisabled`, `selected`, `primary` | Normal, highlighted, pressed, disabled, selected and main action faces. Use the same border across button states. |
| `toggleOff`, `toggleOffHover`, `toggleOn`, `toggleOnHover` | Switch and hover frames, each 22×12 in the bundled packs. The adjacent state label is also clickable. |
| `input`, `inputFocused` | Single-line fields and multiline editors. Use the same border for both states. |

An image entry has a namespaced `texture` path and `srcRect` specified in pixels from the PNG's top-left corner. `border` is the number of source pixels each edge keeps when stretched. Omit `border` or use `0` to stretch the full image. An omitted image entry uses the default crop in the selected pack's PNG. An invalid crop or unavailable PNG falls back to the default pack's image and crop. If both images are unavailable, the editor uses plain surfaces and the Unity button style.

Keep the license and attribution when sharing either atlas. See [Modernity Light notice](<../resourcepacks/default/assets/inventoryrulesorter/NOTICE.txt>) and [Modernity Dark notice](<../resourcepacks/modernity_dark/assets/inventoryrulesorter/NOTICE.txt>).
