# Rule editor material packs

The editor loads materials from `resourcepacks/<pack-id>/` next to the plugin DLL. The bundled packs are [Modernity Light](<../resourcepacks/default/pack.json>) and [Modernity Dark](<../resourcepacks/modernity_dark/pack.json>). The editor opens with Modernity Dark by default.

Each directory ID starts with a lowercase ASCII letter or digit and can contain up to 48 lowercase ASCII letters, digits, underscores, or hyphens. A pack has this layout:

```text
resourcepacks/<pack-id>/
├─ pack.json
└─ assets/inventoryrulesorter/
   ├─ screens/editors/rule_editor.json
   └─ textures/gui/editor/controls.png
```

`pack.json` declares `name` as a string or an object with `en_us` and `zh_cn` entries. Set `dark` to `true` for light text on dark surfaces. See the [default screen definition](<../resourcepacks/default/assets/inventoryrulesorter/screens/editors/rule_editor.json>) for the supported image keys.

An image entry has a namespaced `texture` path and `srcRect` specified in pixels from the PNG's top-left corner. `border` is the number of source pixels each edge keeps when stretched. Omit `border` or use `0` to stretch the full image. An omitted image entry uses the default crop in the selected pack's PNG. An invalid crop or unavailable PNG falls back to the default pack's image and crop. If both images are unavailable, the editor uses plain surfaces and the Unity button style.

Keep the license and attribution when sharing either atlas. See [Modernity Light notice](<../resourcepacks/default/assets/inventoryrulesorter/NOTICE.txt>) and [Modernity Dark notice](<../resourcepacks/modernity_dark/assets/inventoryrulesorter/NOTICE.txt>).
