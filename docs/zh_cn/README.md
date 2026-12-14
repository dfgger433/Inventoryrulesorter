# Inventory Rule Sorter 使用指南

[项目首页](../../README.md) · [English](../en/README.md)

《未知伤亡》（Casualties: Unknown）的物品排序 Mod。**在背包里设置规则，在打开的容器旁点击整理按钮。** 兼容的其他 Mod 也可以使用这套规则。

## AI 使用声明

本版本使用生成式 AI 辅助整理文档、核对依赖许可和检查发布包。AI 可能遗漏细节，许可范围以权利人发布的原始条款为准。游戏内排序由本地规则和脚本完成，不需要 AI 服务或 API 密钥。

## 早期版本声明

**0.1.0** 的规则格式、默认分组和界面仍可能调整，尚不能保证兼容所有游戏版本和 Mod 组合。首次试用前请备份存档，升级前另行备份插件目录和配置。遇到异常时，请附游戏、插件和前置版本、重现步骤及去除个人信息后的相关日志。

## 使用指南与安装

| 目标 | 文档 |
| --- | --- |
| 开始使用 | [安装与升级](#安装与升级) · [第一次整理](#第一次整理) · [在背包里自定义标签和规则](#在背包里自定义标签和规则) |
| 编写规则 | [语法入门](SYNTAX.md) · [规则 JSON](RULE-JSON.md) · [标签与 JavaScript](DYNAMIC-TAGS.md) · [JSON Schema](../inventory-rule.schema.json) |
| 理解默认顺序 | [默认排序与评分](VISUAL-SIMILARITY.md) · [材料配方](MATERIAL-RECIPE.md) · [原版分类](VANILLA-CLASSIFICATION.md) · [原版分组清单](VANILLA-GROUPS.md) |
| 扩展和开发 | [材质包](MATERIAL-PACK-STRUCTURE.md) · [添加语言](#添加语言) · [从源码构建与安装](#从源码构建与安装) · [排序接口](#给其他-mod-的接口) · [积木图 API](GRAPH-API.md) |
| 版本与许可 | [更新记录](CHANGELOG.md) · [项目许可](#许可) · [第三方许可与素材来源](#第三方许可与素材来源) |

## 安装与升级

1. 退出游戏。先安装 [BepInEx 5](https://github.com/BepInEx/BepInEx/releases) 和 [CUCoreLib](https://github.com/jimmyking9999999/CUCoreLib)。
2. 全新安装时，解压发布包，将整个 `InventoryRuleSorter` 文件夹放进游戏目录的 `BepInEx/plugins/`。保留随包的运行库、规则、语言和材质目录。
3. 确认 `BepInEx/plugins/InventoryRuleSorter/` 下直接包含 `InventoryRuleSorter.dll` 和 `InventoryContainerSorter.dll`，再启动游戏。如果设置按钮未出现，先检查是否多套了一层目录，再查看 `BepInEx/LogOutput.log` 中的加载错误。

**已有配置时不要直接覆盖解压。** 退出游戏，将原插件目录和 `BepInEx/config/` 下对应的两个 `.cfg` 文件备份到插件目录之外。使用[源码安装脚本](#从源码构建与安装)升级；脚本不在玩家 ZIP 中。它会迁移旧 `rule-candidates/`、`default-tags/`，保留玩家方案的优先级。当前版本分享或备份整套规则只需带上 `rules/`，包括脚本和名称表。

**回退或卸载：** 退出游戏，将整个插件目录移出 `BepInEx/plugins/`。需要回退时再放回对应版本的备份并还原配置；不要同时保留两份 DLL。不要移除其他 Mod 共用的前置。

## 第一次整理

1. 打开一个容器，点击容器栏旁的**整理图标**。默认先把原版和各模组的物品分开，再在每个来源内整理装备、工具、容器等同类物品。
2. 想改顺序时，打开背包，点击重量与自定义区旁的 **Sort** 设置按钮。进入**规则优先级**，从上到下调整规则，后面的规则只比较前面打平的物品。全新安装启用的是 **来源模组 → 默认排序**，另有三条可选的物品 ID 规则。
3. 点击**保存更改**，回到容器再整理一次。想把不同来源的同类物品放在一起，可以试着把**默认排序**移到第一位。其他 Mod 下次调用排序接口时也会读到新方案。

容器整理只改变本机格子的显示顺序，不移动实际物品，也不把顺序写入存档。联机时其他玩家无需安装。每个容器分别记住顺序，新放入的物品暂列末尾，再次整理即可归组。

| 想做什么 | 在 Sort 设置中操作 |
| --- | --- |
| 设置快捷键 | **容器整理 → 排序按键设置**，默认无绑定。点击后按目标键，等待时按 Esc 解除绑定。快捷键仅用于已打开的容器。 |
| 反转整个整理结果 | **容器整理 → 修改排序顺序**。这与单独改变某条规则的升降序不同。 |
| 切换主题或语言 | **样式**中选择亮色、暗色或已安装的材质包，语言可跟随游戏。选择后即时预览，保存后生效。 |

### 查看分组边框

分组边框默认关闭。在 **Sort → 调试 → 分组边框** 中启用并保存，即可在 Debug 排序预览和兼容的 NEI 右侧物品目录查看分组范围。相邻同组格子只描外缘；关闭所有规则则没有边框。要让 NEI 采用已保存的规则，将其目录排序设为 `CatalogSort = Rules`。[NEI 0.3.30 的排序差异](VISUAL-SIMILARITY.md)

## 在背包里自定义标签和规则

在 **Sort → 自定义标签** 中，普通标签按静态物品 ID 或 JavaScript 判断成员。「默认排序」是单独用于分类和评分的标签。

例如，在 **自定义规则** 页点 **+ 新建规则**，输入「工具与材料优先」，在 **添加自定义标签** 中先选「工具」，再选「材料」。新规则位于首位。点 **排序阶段…** 查看优先级，点 **保存更改** 后再整理。工具排在材料前，其余物品最后，每组内部仍按原方案排序。

已有的 JS 分组、原版标签和混合条件规则仍可在 **规则优先级** 页调序或移除。要改它们的条件，请编辑原文件；新条件建议写成自定义标签。手写文件请从[语法入门](SYNTAX.md)开始。

## 从源码构建与安装

准备 PowerShell 7、支持 .NET 8 测试项目的 SDK 和运行时，以及已安装前置的游戏。以下命令在源码仓库根目录执行，按用途选择一条。仓库不在游戏的 `mods/` 下时，追加 `-GameRoot "<游戏根目录>"`。

```powershell
# 升级安装：从源码构建 Release、运行测试并迁移配置
pwsh -NoProfile -File ./scripts/Install.ps1 -Build -Configuration Release

# 每轮交付：构建、测试、生成 ZIP 与 SHA-256 校验文件，自动安装并核对主 DLL
pwsh -NoProfile -File ./scripts/Release.ps1

# 仅生成发布包与校验文件，不安装
pwsh -NoProfile -File ./scripts/Release.ps1 -SkipInstall
```

发布包位于 `dist/InventoryRuleSorter-<版本>.zip`，旁边是同名 `.zip.sha256` 文件。请先退出游戏再安装。若游戏仍在运行，发布脚本会保留新包并报告安装失败。退出游戏后，如未重新构建，可用 `pwsh -File ./scripts/Install.ps1 -Configuration Release` 重试安装。

单独构建的文件位于 `dist/<配置>/InventoryRuleSorter/`。将第一条命令中的 `Release` 换成 `Debug` 可安装调试版，按住 **Shift** 点击背包 **Sort** 查看排序预览。标准 Release 只打开设置。

## 添加语言

打开插件安装目录 `BepInEx/plugins/InventoryRuleSorter/`，将下列三个英文模板分别复制到各自目录，统一改成目标语言文件名，例如 `fr_fr.json`。保留键，翻译右侧字符串，将界面文件的 `language.name` 设为菜单中显示的语言名（如 `Français`）。文件使用 UTF-8，格式为单层 JSON 对象，保留 `{0}`、`{1}` 等占位符，允许调整顺序。

| 英文模板 | 作用 | 法语示例键值 |
| --- | --- | --- |
| [Lang/en_us.json](../../Lang/en_us.json) | 界面、按钮和提示 | `"common.save": "Enregistrer"` |
| [Lang/tags/en_us.json](../../Lang/tags/en_us.json) | 标签名称、标签编辑页 | `"tag.name.tool": "Outils"` |
| [Lang/rules/en_us.json](../../Lang/rules/en_us.json) | 规则名称、说明、规则编辑页 | `"rule.name.VisualSimilarity": "Tri par défaut"` |

重新打开背包设置即可发现新语言，无需编译。默认的「跟随游戏」识别游戏语言名或语言代码；`fr-FR` 和 `fr_fr` 视作同一语言。把界面文件中的 `language.aliases` 改成游戏使用的其他名称，例如 `"fr, French, French (France)"`，没有别名可删除此键。也可在配置文件 `[UI]` 中设置 `Language = fr_fr` 或 `Language = auto`。如果只提供其中一类文件，其余文案仍用英文。文件损坏、键缺失、值为空或占位符无效时，依次尝试外部英文和 DLL 内置英文。

内置规则和标签的 `name` 是固定键（如 `rule.name.ModName`、`tag.name.tool`），译文只在上表对应的语言文件中维护。脚本使用 `./rules/scripts/tool.js` 这样的路径，不要把译文填进 `customTag`。

界面文件可通过 `style.pack.<材质包 ID>` 和 `key.<Unity KeyCode>` 调整样式和按键名称。规则文件中的 `rule.value.ModName.<模组 ID>`、`rule.value.Category.<类别 ID>` 和 `rule.value.EquipmentSlot.<槽位 ID>` 使用小写 ID，`rule.group.<分组原名>` 保留原名大小写。没有提供译名的第三方内容继续使用原名；排序和保存仍使用原始 ID。

打开编辑器或保存方案时，插件把自定义名称补入下列两份 UTF-8 JSON 的 `default` 对象，不覆盖已有内容。保留原名作为规则和脚本的引用，按语言添加同键译文，重新打开编辑器即可读取：

| 名称表（相对插件目录） | 英文译名示例 |
| --- | --- |
| [rules/custom-names.json](../../rules/custom-names.json) | `"en_us": {"rule.custom.Group.随身物品": "Essentials"}` |
| [rules/scripts/custom-names.json](../../rules/scripts/custom-names.json) | `"en_us": {"tag.custom.补给": "Supplies"}` |

先查当前语言，再查 `en_us`、`default`，最后显示玩家原名，不自动翻译。标签选择器支持原名和译名。名称表不参与候选规则排序，安装脚本不会覆盖已有名称表。

## 给其他 Mod 的接口

其他 Mod 可用 `DynamicTagCondition.FromJavaScript(source)` 将具名 `matches` 函数编译为分组条件。已有 Mod 仍可在内存中调用 `RuleGraphV1` 构造规则，排序由 `InventorySortApi` 执行。[JavaScript 规则](DYNAMIC-TAGS.md) · [V1 API 兼容说明](GRAPH-API.md)

引用 `InventoryRuleSorter.dll`，并为调用方声明 BepInEx 依赖 `casualtiesunknown.inventoryrulesorter`。调用游戏适配层时使用 Unity 主线程，等待游戏物品表初始化。排序引擎本身只消费调用方提供的元数据，可用于任意列表。

```csharp
using InventoryRuleSorter;

IReadOnlyList<global::Item> ordered = GameItemCatalog.Sort(myItems);
var catalog = InventorySortApi.Sort(GameItemCatalog.GetItems());
var active = InventorySortApi.CurrentProfile;

// 在指定列表上采用自己的规则。
var local = new SortProfile(new[] {
    new SortRule(RuleKind.Category, orderedValues: new[] { "medical", "tool" }),
    new SortRule(RuleKind.Name),
});
var customOrder = InventorySortApi.Sort(myRows, row => row.SortMetadata, local);

// 从自己 Mod 的目录读取规则，只应用到这次排序。
var imported = InventorySortApi.LoadRuleDirectory(myRulesDirectory);
var orderedRows = InventorySortApi.Sort(myRows, row => row.SortMetadata, imported);

// 或者读取单条规则并自行组合。
var categoryRule = InventorySortApi.LoadRuleFile(myRulePath);
var singleRuleProfile = new SortProfile(new[] { categoryRule });
```

`LoadRuleFile` 读取单个规则 JSON。`LoadRuleDirectory` 按 `enabled.json` 读取启用规则，兼容没有清单的旧目录。两者只读取文件，调用方可将结果用于自己的排序。`GameItemCatalog.TryGetItem` 可按 ID 查定义，`Describe` 可读取游戏内实例的当前耐久。`SetCurrentProfile` 更新本次进程的共享规则。背包设置页负责将玩家配置写到磁盘。排序返回新列表并保留平局项的输入顺序。

## 规则移植

本项目参考本地 InventoryBogoSorter 的优先级序列、反转和稳定比较机制。名称、ID、来源、耐久和数量分别有对应规则。类别和装备位置使用游戏自带的 `category`、`wearSlotId`。来源取自 CUCoreLib 的物品归属和 BepInEx 的显示名，并留出稳定来源 ID 供跨语言配置。缺少的元数据按规则的缺失值处理。Minecraft 特有的矿辞和 NBT 无对应游戏数据。数量适用于调用方提供的堆栈或分组元数据。

## 许可

项目原创代码、规则脚本和文档采用 [GNU LGPL 第 3 版](../../LICENSE)（`LGPL-3.0-only`）。素材、第三方运行库和 NEI 预览代码沿用各自的许可。

分发插件时，请保留版权和许可声明，附上 LGPL v3 和 GPL v3 两份许可文本，并按许可要求提供与所分发版本对应的源码。GPL v3 正文见源码仓库根目录的 `COPYING` 或发行包中的 `licenses/GPL-3.0.txt`。

## 第三方许可与素材来源

- **随包运行库**：Jint（BSD-2-Clause）、Acornima（BSD-3-Clause）和 System.Runtime.CompilerServices.Unsafe（MIT）。完整声明位于包内 `licenses/`。[版本与署名](THIRD_PARTY_NOTICES.md#随包运行库)
- **界面材质**：两套主题改编自 NEI 的本地材质。Modernity-GTNH-UI 亮色素材的许可正文为 CC BY-NC-SA 4.0，徽章指向 3.0。Modernity-GTNH-Dark-UI 暗色素材和 Applied Energistics 2 界面贴图为 CC BY-NC-SA 3.0。分享时须署名、保留来源和修改说明，仅限非商业使用，改编作品须按相同方式共享。[素材来源与原协议](THIRD_PARTY_NOTICES.md#界面材质)
- **容器整理图标**：项目自绘的备用图标，不随包提供 Inventory Bogo Sorter 的图标或 JAR。[亮色声明](../../resourcepacks/default/assets/inventorycontainersorter/notice.txt) · [暗色声明](../../resourcepacks/modernity_dark/assets/inventorycontainersorter/notice.txt)
- **外部依赖与预览**：BepInEx 5 和 HarmonyX 采用 MIT，CUCoreLib 采用 LGPL v3，均不随包提供。改编自 NEI 的预览代码采用 LGPL-3.0-or-later，不含在标准 Release 中。[依赖与预览分发条件](THIRD_PARTY_NOTICES.md#外部依赖与可选代码)

## 鸣谢

特别感谢 **ModJam3**、**Inventory Bogo Sorter**、**Modernity-GTNH**、**CUCoreLib** 和 **Together**。

Inventory Bogo Sorter 为优先级和稳定排序提供了参考，Modernity-GTNH 为亮暗主题提供了界面素材，CUCoreLib 提供物品来源信息。也感谢 NEI、Applied Energistics 2、BepInEx、HarmonyX 以及各运行库的贡献者。完整归属、修改说明和适用条款见[第三方许可清单](THIRD_PARTY_NOTICES.md)。
