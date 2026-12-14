# Inventory Rule Sorter

《未知伤亡》的物品排序 Mod。在背包里设置规则，打开容器后点击整理图标。只改变本机显示顺序。

Set sorting rules in your backpack in *Casualties: Unknown*. Click the sort icon beside an open container to reorder its contents on your screen only.

[简体中文](#使用指南与安装) · [English](#guide-and-installation)

## AI 使用声明 / AI disclosure

生成式 AI 辅助整理文档、核对依赖许可和检查发布包。许可范围以权利人的原始条款为准。游戏内排序只用本地规则和脚本，不需要 AI 服务或 API 密钥。

Generative AI assisted with documentation, dependency license checks and release package review. The rights holders’ original terms govern. Sorting runs locally and requires no AI service or API key.

## 早期版本声明 / Early release 0.1.0

规则格式、默认分组和界面仍可能调整，不能保证兼容所有游戏版本和 Mod 组合。首次使用前请备份存档，升级前请另行备份插件和配置。

The rule format, default groups and UI may change. Compatibility depends on the game version and other mods. Back up your saves before first use and the plugin and settings before upgrading.

## 使用指南与安装

### 安装与升级

1. 退出游戏，先安装 [BepInEx 5](https://github.com/BepInEx/BepInEx/releases) 和 [CUCoreLib](https://github.com/jimmyking9999999/CUCoreLib)。
2. 全新安装时，解压发布包，把整个 `InventoryRuleSorter` 文件夹放进游戏目录下的 `BepInEx/plugins/`，保留随包的运行库、规则、语言和材质。
3. 确认 `InventoryRuleSorter.dll` 和 `InventoryContainerSorter.dll` 直接位于 `BepInEx/plugins/InventoryRuleSorter/` 下，再启动游戏。若背包里没有 **Sort**，先检查是否多套了一层目录，再查看 `BepInEx/LogOutput.log`。

**升级时不要覆盖解压。** 把原插件目录和 `BepInEx/config/` 下对应的两份 `.cfg` 文件备份到插件目录之外，再用[源码安装脚本](docs/zh_cn/README.md#从源码构建与安装)迁移旧规则。脚本不在玩家 ZIP 中。[回退与卸载](docs/zh_cn/README.md#安装与升级)

### 第一次整理

1. 打开容器，点击格子旁的**整理图标**。默认先按来源模组区分物品，再在各来源内按装备、工具、容器等类别分组。
2. 打开背包，点击 **Sort → 规则优先级**。规则从上到下生效，后一条只比较前面打平的物品。要把不同模组的同类物品放在一起，把**默认排序**移到**来源模组**之前。
3. 点**保存更改**，回到容器再整理一次。要绑定快捷键，在 **Sort → 容器整理 → 排序按键设置** 中按下目标键，默认不绑定。

整理不会移动实际物品或把顺序写入存档，联机时其他玩家无需安装。新放入的物品暂列末尾，再次整理即可归组。

[自定义标签与规则](docs/zh_cn/README.md#在背包里自定义标签和规则) · [规则编写语法](docs/zh_cn/SYNTAX.md) · [进阶设置与开发](docs/zh_cn/README.md) · [更新记录](docs/zh_cn/CHANGELOG.md)

## 第三方许可与素材来源

Copyright (c) 2026 Inventory Rule Sorter contributors

本项目的原创代码、规则脚本和文档采用 [GNU LGPL 第 3 版](LICENSE)（`LGPL-3.0-only`）。分发插件时请保留版权和许可声明，并按许可要求提供对应源码。**素材和第三方组件沿用各自的许可，LGPL 不适用于整个 ZIP。**

| 组件或素材 | 来源与适用条款 |
| --- | --- |
| 随包运行库 | Jint（BSD-2-Clause）、Acornima（BSD-3-Clause）、System.Runtime.CompilerServices.Unsafe（MIT）。完整声明随包放在 `licenses/`。 |
| 界面材质 | 两套主题改编自 NEI 的本地材质，经过裁切、重排和调色。[Modernity-GTNH-UI 亮色](resourcepacks/default/assets/inventoryrulesorter/notice.txt)的许可正文为 CC BY-NC-SA 4.0，徽章指向 3.0；[Modernity-GTNH-Dark-UI 暗色](resourcepacks/modernity_dark/assets/inventoryrulesorter/notice.txt)和 Applied Energistics 2 控件贴图为 CC BY-NC-SA 3.0。 |
| 容器整理图标 | [亮色](resourcepacks/default/assets/inventorycontainersorter/notice.txt)和[暗色](resourcepacks/modernity_dark/assets/inventorycontainersorter/notice.txt)备用图标由本项目自绘，未随包分发 Inventory Bogo Sorter 的图标或 JAR。 |
| 外部依赖与预览 | BepInEx 5 和 HarmonyX 采用 MIT，CUCoreLib 采用 LGPL v3，均不随包提供。改编自 NEI 的预览代码采用 LGPL-3.0-or-later，不含在标准 Release 中。 |

分享第三方材质时须署名、保留来源和修改说明，仅限非商业使用，改编作品按相同方式共享。分发混合图集前请核对[原始许可链接及修改说明](docs/zh_cn/THIRD_PARTY_NOTICES.md#界面材质)。[完整第三方清单](docs/zh_cn/THIRD_PARTY_NOTICES.md)

## Guide and installation

### Install or upgrade

1. Close the game and install [BepInEx 5](https://github.com/BepInEx/BepInEx/releases) and [CUCoreLib](https://github.com/jimmyking9999999/CUCoreLib).
2. For a fresh install, extract the release ZIP and place the entire `InventoryRuleSorter` folder in the game's `BepInEx/plugins/` directory. Keep the libraries, rules, languages and material packs together.
3. Check that `InventoryRuleSorter.dll` and `InventoryContainerSorter.dll` are directly inside `BepInEx/plugins/InventoryRuleSorter/`, then start the game. If **Sort** is missing from your backpack, check for an extra nested folder and look for errors in `BepInEx/LogOutput.log`.

**Do not extract over an existing installation.** Back up the plugin folder and its two `.cfg` files from `BepInEx/config/` outside the plugins directory. Migrate your rules with the [installer from the source repository](docs/en/README.md#build-and-install-from-source). It is not included in the player ZIP. [Rollback and removal](docs/en/README.md#install-or-upgrade)

### Sort a container

1. Open a container and click the **sort icon** beside its slots. By default, items are separated by source mod, then grouped within each source by type, such as equipment, tools and containers.
2. In your backpack, select **Sort → Rule priority**. Rules run from top to bottom, each breaking ties left by earlier rules. To group similar items across mods, move **Default sorting** above **Source mod**.
3. Click **Save changes** and sort the container again. To bind a shortcut, select **Sort → Container → Sort key** and press a key. No key is bound by default.

Sorting does not move items or write the order to your save. Other players do not need the mod. New items appear at the end until you sort again.

[Custom tags and rules](docs/en/README.md#edit-tags-and-rules-in-your-backpack) · [Rule syntax](docs/en/SYNTAX.md) · [Advanced settings and development](docs/en/README.md) · [Changelog](docs/en/CHANGELOG.md)

## Third-party notices and asset credits

This project's original code, rule scripts and documentation are licensed under the [GNU Lesser General Public License, version 3 only](LICENSE) (`LGPL-3.0-only`). When distributing the plugins, retain the copyright and license notices and provide the corresponding source as required by the license. **Assets and third-party components retain their own licenses. The LGPL does not cover the entire ZIP.**

| Component or asset | Source and terms |
| --- | --- |
| Bundled libraries | Jint (BSD-2-Clause), Acornima (BSD-3-Clause) and System.Runtime.CompilerServices.Unsafe (MIT). Full notices are in `licenses/` in the ZIP. |
| UI textures | Both themes adapt local NEI textures by cropping, rearranging and recoloring them. The [Modernity-GTNH-UI light theme](resourcepacks/default/assets/inventoryrulesorter/notice.txt) license text specifies CC BY-NC-SA 4.0, but its badge links to 3.0. [Modernity-GTNH-Dark-UI](resourcepacks/modernity_dark/assets/inventoryrulesorter/notice.txt) and Applied Energistics 2 control textures use CC BY-NC-SA 3.0. |
| Container sort icon | The [light](resourcepacks/default/assets/inventorycontainersorter/notice.txt) and [dark](resourcepacks/modernity_dark/assets/inventorycontainersorter/notice.txt) fallback icons were drawn for this project. Neither the Inventory Bogo Sorter JAR nor its icons are bundled. |
| External dependencies and preview | BepInEx 5 and HarmonyX (MIT) and CUCoreLib (LGPL v3) are installed separately. The standard Release excludes the preview code adapted from NEI (LGPL-3.0-or-later). |

When sharing third-party textures, give credit, retain sources and modification notes, use them only for noncommercial purposes and share adaptations on the same terms. Check the [original licenses and changes](docs/en/THIRD_PARTY_NOTICES.md#ui-textures) before distributing the combined atlas. [Full third-party notices](docs/en/THIRD_PARTY_NOTICES.md)

## 鸣谢 / Credits

特别感谢 **ModJam3**、**Inventory Bogo Sorter**、**Modernity-GTNH**、**CUCoreLib** 和 **Together**。也感谢 NEI、Applied Energistics 2、BepInEx、HarmonyX 和各运行库的贡献者。

Special thanks to **ModJam3**, **Inventory Bogo Sorter**, **Modernity-GTNH**, **CUCoreLib** and **Together**, and to everyone who contributed to NEI, Applied Energistics 2, BepInEx, HarmonyX and the runtime libraries.
