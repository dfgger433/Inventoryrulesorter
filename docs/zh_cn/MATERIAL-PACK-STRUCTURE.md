# 背包与容器材质包

[文档首页](README.md) · [English](../en/MATERIAL-PACK-STRUCTURE.md)

背包按钮、规则编辑器和容器整理按钮共用同一个材质包。材质包位于两个插件 DLL 旁的 `resourcepacks/<pack-id>/`。在规则编辑器的**样式**页展开下拉列表，选择材质包即可预览。点击**保存更改**即可生效，无需重启；取消或关闭窗口则恢复原来的样式。

默认使用 [Modernity 亮色](<../../resourcepacks/default/pack.json>)（`default`），另一套内置主题为 [Modernity 暗色](<../../resourcepacks/modernity_dark/pack.json>)（`modernity_dark`）。选择结果保存在 `BepInEx/config/casualtiesunknown.inventoryrulesorter.cfg` 的 `[UI]` → `TexturePack` 中。插件在游戏启动时查找新增的材质包目录。

可选：启动游戏前，将 `[UI]` → `BogoSorterJar` 设为本机 Inventory Bogo Sorter JAR 的绝对路径，使用 `/` 分隔目录。两套内置主题会把 JAR 中 `assets/bogosorter/textures/gui/settings.png` 和同目录下的 `sort.png` 读作图标蒙版，不执行 Java 代码。发布包不提供该 JAR。路径为空、图标缺失或文件无法读取时，插件会使用对应的独立备用图标。自定义材质包仍使用自己的图标。

材质包的目录名就是 ID，长度为 1 至 48 个字符。首字符必须是 ASCII 小写字母或数字，其余字符可用 ASCII 小写字母、数字、下划线或连字符。目录结构如下：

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

目录和贴图命名沿用 NeoForge 的[标识符](https://docs.neoforged.net/docs/misc/identifier/)和 [GUI 贴图](https://docs.neoforged.net/docs/1.21.1/gui/screens/#textures)约定。请使用所属模组的小写命名空间，按 `namespace:textures/gui/...png` 的形式填写路径，用 `/` 分隔目录。加载器只允许贴图路径的各级目录名和不含扩展名的文件名使用 ASCII 小写字母、数字、`_` 和 `-`。`pack.json`、`screens/` 和 `sortIcon` 等图片键是本 Unity 插件的专用格式，并非 Minecraft 资源包格式。

## 容器整理按钮

如果只想替换容器图标，提供带有 `name` 的 `pack.json`，再把一张 16×16 的 PNG 放到 `assets/inventorycontainersorter/textures/gui/container/upgrade_sorting.png` 即可。使用其他尺寸或图集时，在 [container.json](<../../resourcepacks/default/assets/inventorycontainersorter/screens/containers/container.json>) 中覆盖 `images.sortIcon`，指定 `texture` 和 `srcRect`。这不会改变背包图标。所选图标缺失或无效时，按钮会依次尝试默认材质包的图标和 DLL 内嵌图标。容器整理按钮与编辑器按钮共用四种状态的背景图。

## 背包与规则编辑器

`pack.json` 的 `name` 可以是字符串，也可以是以语言 ID（如 `en_us`、`zh_cn` 或 `fr_fr`）为键的对象。若当前界面语言提供了 `style.pack.<pack-id>` 译名，则优先使用；否则依次尝试清单中的当前语言名称、`en_us` 名称和材质包 ID。将 `dark` 设为 `true` 可在深色背景上显示浅色文字。单张图片可以覆盖 `dark`：例如暗色材质包的浅蓝色按钮将其设为 `false`，以显示深色文字。支持的图片键可参照[默认界面定义](<../../resourcepacks/default/assets/inventoryrulesorter/screens/editors/rule_editor.json>)。

| 图片键 | 用途 |
| --- | --- |
| `sortIcon` | 背包按钮和编辑器标题中的设置图标。 |
| `closeIcon`、`arrowDown`、`arrowUp` | 关闭按钮、样式选择器收起和展开时的指示箭头。 |
| `panel`、`header` | 外框和标题栏。 |
| `button`、`buttonHover`、`buttonPressed`、`buttonDisabled`、`selected`、`primary` | 普通、高亮、按下、禁用、选中和主要操作按钮的背景。各状态应使用相同的边框宽度。 |
| `toggleOff`、`toggleOffHover`、`toggleOn`、`toggleOnHover` | 开关在关闭、开启及相应悬停状态下的图像。两套内置材质包均使用 22×12 的图像。旁边的状态文字也可点击。 |
| `input`、`inputFocused` | 内容区、单行输入框和多行编辑器。只有可编辑字段会使用获得焦点时的图像。两种状态应使用相同的边框宽度。 |
| `scrollTrack`、`scrollThumb` | 列表或多行编辑器内容溢出时显示的 NEI 风格竖向滚动条。16×22 的轨道左右各保留 4 像素，上下各保留 3 像素。滚动条图像可用 `borderY` 覆盖 `border` 的纵向值。12×18 的滑块四边各保留 2 像素。 |
| `scrollThumbHover`、`scrollThumbPressed` | 可选的滑块悬停和按下图像，边框宽度应与 `scrollThumb` 一致。两套内置材质包在悬停和拖动时都沿用普通滑块图像。 |

每个图片条目包含带命名空间的 `texture` 路径和裁切区域 `srcRect`，以 PNG 左上角为原点，单位为像素。`border` 指拉伸时每条边保留的原图像素数。省略 `border` 或将其设为 `0` 时会拉伸整张图。对白色图标设置 `"mask": true`，即可使用按钮的文字颜色。只替换 PNG 时沿用默认裁切区域，但保留替换图片的原色。裁切区域无效或 PNG 不可用时，回退到默认材质包的图片和裁切区域。缺少对应图像时，界面会使用带边框的纯色背景。

分享这些图片时请保留许可与署名。参阅 [Modernity 亮色](<../../resourcepacks/default/assets/inventoryrulesorter/notice.txt>)、[Modernity 暗色](<../../resourcepacks/modernity_dark/assets/inventoryrulesorter/notice.txt>)和[容器图标](<../../resourcepacks/default/assets/inventorycontainersorter/notice.txt>)的声明。分享改编作品的条件见[界面材质许可](THIRD_PARTY_NOTICES.md#界面材质)。
