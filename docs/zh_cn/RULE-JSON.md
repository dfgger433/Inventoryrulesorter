# Inventory Rule Sorter 规则 JSON 规范

[文档首页](README.md) · [English](../en/RULE-JSON.md) · [语法入门](SYNTAX.md)

## 放置与启用

一个 UTF-8 `.json` 文件定义一条规则。用 JSON 对象作为文件根节点。

| DLL 同级目录 | 何时读取 | 用途 |
| --- | --- | --- |
| `rules/enabled.json` | 游戏启动时 | 按数组顺序加载列出的规则，其他定义不参与排序。 |
| `rules/tags/` | 游戏启动时 | 玩家标签和对内置标签的覆盖，每条一个 JSON 文件。 |
| `rules/tags/defaults/` | 游戏启动时 | 随包的标签定义。玩家覆盖优先，保存方案时保留原文件。 |
| `rules/scripts/` | 随标签或规则读取 | 内置及自定义 JS 文件。`scriptFile` 使用插件相对路径 `./rules/scripts/文件名.js`，只允许直接文件名。 |
| `rules/` | 打开背包设置时 | **Sort → 规则优先级 → + 添加规则** 中的候选项。选中后会加入窗口草稿，点 **保存更改** 生效。 |

全新安装先按「来源模组」分组，再应用「默认排序」。[默认清单](../../rules/enabled.json) 为：

```json
{ "enabled": ["mod-name.json", "visual-similarity.json"] }
```

条目必须是 `rules/` 直属的规则文件名，带 `.json` 扩展名，不含目录，不能重复。`enabled.json` 和 `custom-names.json` 是保留文件。移除一项会停用它而保留规则定义；要停用全部规则，写 `{"enabled": []}`，不要删除清单。**+ 添加规则** 支持 `ModName`、`Name`、`Id`、`IdCluster`、`IdSimilarity`、静态 `Group` 和 `VisualSimilarity`；下文列出的其他类型也可手动加入清单。

设置页保留已有文件名，为新规则分配不冲突的文件名，按列表从上到下写入清单。上一份规则库保存在 `rules.bak/`。自定义标签一条一个文件，脚本单独写入 `rules/scripts/`。手动修改清单或启用规则后重启游戏；编辑候选后重新打开设置页即可。升级时安装脚本先按旧顺序生成清单，再合并候选，已有清单不会重置。

## 通用字段

| 字段 | 类型 | 用途 |
| --- | --- | --- |
| `kind` | 字符串，必填 | 选择比较方式。见下表。 |
| `name` | 字符串，可选 | 设置页显示的名称。省略或留空时用去掉扩展名的文件名。多个 `Group` 候选应使用不同的名称，便于分别启用。 |
| `order` | 32 位整数，仅兼容旧版 | 仅没有清单的旧目录使用。数字小的在前，相同按文件名排序，未指定的排在最后。新规则无需此字段。 |
| `descending` | 布尔值，可选 | `false` 为升序，也是默认值。`true` 反转已知值之间的顺序。 |
| `orderedValues` | 字符串数组，可选 | 为文本类型指定优先值。数值类型按数值大小比较。`Group` 使用 `groups`。 |
| `groups` | 对象数组 | `Group` 必填。每个对象定义一组物品。 |
| `customTag` | 字符串 | 仅 `VisualSimilarity` 规则使用，填写标签路径，如 `"./rules/scripts/visual-similarity.js"`。不能与 `script`、`scriptFile` 同用。 |
| `script` / `scriptFile` | 字符串 | 内嵌 JS 源码或外部脚本路径。规则顶层只用于 `VisualSimilarity`；在 `groups` 的单个组内则是布尔判断，不能与 `match` 同用。 |
| `$schema` | 字符串，可选 | 编辑器校验用。存放在 `rules/` 的规则可写 `"../docs/inventory-rule.schema.json"`。 |

规则按列表从上到下生效。每条规则只处理前面所有规则都打平的物品。全部规则都相等时保留输入顺序。

## 按物品字段排序

| `kind` | 比较内容 | `orderedValues` |
| --- | --- | --- |
| `Category` | 物品类别，如 `medical`、`custom` | 类别 ID |
| `EquipmentSlot` | 装备槽位，如 `hat`、`outertorso` | 槽位 ID |
| `ModName` | 来源模组 | 优先使用 CUCoreLib 来源 ID。模组名称和 ID 也用于后续比较。 |
| `Name` | 物品显示名称 | 当前语言下的名称 |
| `Group` | 按 `groups` 中第一个匹配的分组排序 | 省略 |
| `VisualSimilarity` | 通过顶层 `customTag` 引用负责分类和评分的视觉标签。旧规则仍可用顶层 `scriptFile` 或 `script` 直接提供脚本，三者只能指定一个。[视觉分组与评分](<VISUAL-SIMILARITY.md>) | 省略 |
| `Id` | 按物品 ID 排序 | 物品 ID |
| `IdSimilarity` | 共享连续字符较多的物品 ID 优先相邻 | 省略 |
| `IdCluster` | 聚拢相同 ID 的实例，各组按 ID 首次出现的顺序排列 | 省略 |
| `Weight` | 重量 | 省略 |
| `Value` | 价值 | 省略 |
| `Condition` | 实例耐久状态 | 省略 |
| `Count` | 调用方提供的堆叠或分组数量 | 省略 |
| `RegistryOrder` | 注册顺序 | 省略 |
| `AmmoRounds` | 当前弹药余量，单位为发 | 省略 |
| `AmmoMaxRounds` | 当前供弹配置的总容量，枪械计入膛内位置 | 省略 |
| `BatteryCharge` | 当前电量，使用原版电量单位 | 省略 |
| `BatteryMaxCharge` | 电池满电容量，使用原版电量单位 | 省略 |
| `MaterialRecipe` | 旧版兼容规则，按递归配方中的基础材料归组，再按单件成品用量排序。随包材料分级已并入视觉规则。[材料配方分级](<MATERIAL-RECIPE.md>) | 选填：优先排列的基础材料 ID |
| `LiquidContents` | 先比较实际液体的制作性质，再比较液体成分 ID | 省略 |
| `LiquidTotal` | 当前液体总量，单位为毫升 | 省略 |
| `LiquidCapacity` | 液体容器容量，单位为毫升 | 省略 |
| `ContainerGroup` | 只匹配固体储物容器，按最大承重（kg）排序 | 省略 |
| `LiquidContainerGroup` | 只匹配液体容器，依次比较最大容量、当前液量、液体 ID | 省略 |

文本比较忽略大小写。列出的值排在未列出的值前面。升序按数组从前到后排名，降序反转已列出的值。未列出的文本按常规文本顺序比较。缺失值在两种方向下都排在末尾。

`ModName` 比较时，原版始终是该规则的第一个来源。其他模组先按 `orderedValues` 匹配来源 ID，打平时比较来源显示名，最后用来源 ID 打破平局。想优先排列某个模组时，填写来源 ID 最稳妥。前面的规则仍可决定物品的先后。

以下规则先排医疗用品，再排工具，其余物品按类别 ID 排序。

```json
{
  "name": "医疗和工具优先",
  "kind": "Category",
  "orderedValues": ["medical", "tool"]
}
```

### 物品 ID 相似度

`IdSimilarity` 只读取物品 ID。它在前序规则打平的范围内，比较两个完整 ID 中**最长的连续公共子串**，忽略大小写。片段可以出现在不同位置，不能跳过中间字符，也不累加多段匹配。例如 `machete` 和 `TITANIUMmachete` 共享 7 个连续字符，比它们和 `rope` 的匹配更长，会优先相邻。

每种非空 ID 先形成一组。不同 ID 之间优先连接共享片段更长的组，只有相邻链的两端还能连接；每组最多有两个邻居，因此不保证所有相似的 ID 都两两相邻。同分时优先原本更靠近的组，再按首次出现顺序决定先后。互不匹配时保留首次出现顺序。降序反转非空 ID 的组序，不会把相似的组拆开；空白或缺失 ID 始终排在末尾。同一 ID 的多个实例仍由后续规则排序。

```json
{ "name": "同系列零件相邻", "kind": "IdSimilarity", "descending": false }
```

在 **Sort → 规则优先级 → + 添加规则** 中选择 **物品 ID 相似度**，调整优先级后点 **保存更改**。也可将 [id-similarity.json](../../rules/id-similarity.json) 的文件名加入清单并重启游戏。`Group` 可使用 `match.Id` 精确匹配物品，标签可使用静态 `itemIds`。

需要不同 ID 仍按首次出现顺序、只聚拢相同 ID 时，请改用下面的 `IdCluster`。开发者调用 `RuleSorter.Sort` 或 `RuleSorter.CreateComparer(profile, inputOrder)` 时会按相似度排列；单参数 `RuleSorter.CreateComparer(profile)` 没有待排序的 ID 集合，这一阶段会回退到忽略大小写的 ID 字典序。

### 按物品 ID 聚拢

在 **+ 添加规则** 中选择 **按物品 ID 聚拢**，调整优先级后点 **保存更改**。也可将 [id-cluster.json](../../rules/id-cluster.json) 的文件名加入清单并重启游戏。

```json
{ "name": "同款零件聚拢", "kind": "IdCluster" }
```

`IdCluster` 在前面规则全部打平的范围内，将相同物品 ID（忽略大小写）的实例排在一起，每个实例都单独保留。升序时，各组按该 ID 在此范围的输入中首次出现的顺序排列。降序反转非空 ID 的组序。空白或缺失 ID 的实例在两个方向都归入最后一组。后续规则只在每组内排序。

例如，依次放置「工具优先」分组规则、自写的 `IdCluster` 和 `Condition` 耐久规则。假设工具组的输入依次是 `wrench`（耐久 80）、`hammer`（50）、`WRENCH`（20），聚拢和耐久均为升序时，结果是 `WRENCH`（20）、`wrench`（80）、`hammer`（50）。只将聚拢改为降序，`hammer` 就会排在两把扳手前面。每个阶段保存为单独的规则文件。

其他 Mod 可调用 `RuleSorter.Sort`，或将原始输入顺序传给 `RuleSorter.CreateComparer(profile, inputOrder)`，以获得相同的簇序。单参数 `RuleSorter.CreateComparer(profile)` 没有输入顺序，按 ID 字典序排列各簇。

### 容器分组

手写规则可用 `ContainerGroup` 按最大承重排列固体储物容器，容器里的物品不计入承重比较。`LiquidContainerGroup` 包含空瓶，先比较最大容量，再比较当前液量，最后按实际液体 ID 从 A 到 Z 排列。`descending` 可反转前两项。混合液用排序、去重后的全部液体 ID 比较。其他物品排在容器之后，再按后续规则处理。

### 液体内容排序

`LiquidContents` 读取物品实例中含量大于零的液体。每种成分的制作性质来自液体注册定义的 `qualities`。例如，清水 `water` 和碳酸水 `carbonatedwater` 都具有 `water` 性质，会排在同一组。混合液取全部成分的性质并集，先将去重后的性质 ID 按字典序比较，同组再比较去重后的液体 ID 序列。比较忽略大小写，成分加入次序和毫升数均不影响结果。同配方的容器要按量细分，可把 `LiquidTotal` 放到下一条。

带有已知性质的液体排在前面，随后是仅有成分 ID 的液体、已知空容器、缺少成分数据的物品。降序反转各组内部的比较方向。其他 Mod 可直接用 `GameItemCatalog.Sort` 排序实际物品实例；自行构造元数据时，可在 `WithRuntimeState(liquidContents: ...)` 后调用 `WithLiquidQualities`，按成分 ID 提供性质 ID 集合。

## 按标签创建规则

背包设置中的 **自定义标签** 页显示标签名。内置 JS 标签通过 `./rules/scripts/文件名.js` 引用，玩家新建的标签通过 `./rules/tags/文件名.json` 引用。路径相对于插件根目录，不随显示名变化。旧名称仍可读取，保存时将已知引用写为路径。以下示例覆盖内置工具标签：

```json
{
  "name": "工具",
  "overrides": "./rules/scripts/tool.js",
  "itemIds": ["machete", "titaniummachete"]
}
```

动态判断使用返回布尔值的具名 JS 函数 `matches(item, context)`。把脚本保存为 `rules/scripts/` 下的 `.js` 文件，并在标签 JSON 中用 `scriptFile` 引用；也可以直接写内嵌 `script` 字符串。

```json
{
  "name": "工作用品",
  "itemIds": ["my_mod.special_tool"],
  "scriptFile": "./rules/scripts/workbench.js"
}
```

```js
// rules/scripts/workbench.js
function matches(item, context) {
    const canHammer = Object.hasOwn(item.qualities, "hammering");
    return context.group("./rules/scripts/tool.js") || (canHammer && item.roles.includes("tool"));
}
```

在 **Sort → 自定义规则 → + 新建规则** 中只能添加自定义标签。点 **排序阶段…** 可查看规则优先级，点 **保存更改** 生效。下面的规则在升序下先匹配自定义标签「工具」，再匹配自定义标签「材料」。`CustomTag` 查询方案中的静态 ID 和脚本。物品自带的 `Tag` 仍可在手写 JSON 中使用。

```json
{
  "kind": "Group",
  "name": "工具与材料优先",
  "groups": [
    { "name": "工具", "match": { "CustomTag": ["./rules/scripts/tool.js"] } },
    { "name": "材料", "match": { "CustomTag": ["./rules/scripts/material.js"] } }
  ]
}
```

`InventorySortApi.LoadRuleDirectory(path)` 同时读取该目录下的规则、`tags/` 中的每条标签和它们引用的共享脚本。单独调用 `LoadRuleFile` 时，可以用 `new SortProfile(new[] { rule }, tags)` 提供成员定义，`tags` 是一组 `CustomTag`。旧版相对于规则目录的脚本和 `tags/definitions.json` 仍然兼容；保存后会拆分为每条标签一个文件。

## 按自定义分组排序

`kind` 写为 `Group`。`groups` 按优先级排列，每组包含非空的 `name`，以及 `match`、`script` 或 `scriptFile` 之一。`match` 至少包含一个字段，每个字段的值都是非空字符串数组。可用 `script` 内嵌 `matches(item, context)`，也可用 `scriptFile` 引用 `./rules/scripts/` 中的 `.js`。

旧 JS 分组和混合条件仍可加载、排序和保存，但不在自定义规则页编辑。需要动态判定时，在 **Sort → 自定义标签 → JavaScript** 中编写 `matches(item, context)`，再到自定义规则页选择该标签。[JavaScript 写法与兼容说明](<DYNAMIC-TAGS.md>)

支持 `Id`、`Name`、`Category`、`EquipmentSlot`、`ModId`、`ModName`、`Tag`、`CustomTag`、`Quality`、`AmmoType`、`BatteryType`、`Liquid`。支持状态字段 `AmmoRounds`、`AmmoMaxRounds`、`BatteryCharge`、`BatteryMaxCharge`、`LiquidTotal`、`LiquidCapacity`，以及 `HasAmmo`、`HasBattery`、`HasLiquid`。其中 `Tag` 匹配物品的任意一个标签，`Quality` 匹配制作性质 ID，`Liquid` 匹配容器里的液体 ID，`ModId` 匹配稳定来源 ID。多个字段必须同时满足。同一字段的数组中匹配任意一个值即可。匹配使用忽略大小写的完整文本。

运行时状态字段只对带有对应组件的活跃物品实例有值。定义表或静态目录可能没有弹药余量、电池电量和液体内容。弹药枪械把弹匣余量与膛内已上膛的一发合并为 `AmmoRounds`，弹匣本身读取 `AmmoScript.rounds`。电量按当前状态乘电池容量计算，支持独立电池；未装电池的设备电量为 0，容量缺失。液体按 `WaterContainerItem.stack` 中的液体 ID 与毫升数记录，同 ID 合并求和。普通容器的子物品不读取。

`AmmoRounds`、`AmmoMaxRounds`、`BatteryCharge`、`BatteryMaxCharge`、`LiquidTotal`、`LiquidCapacity` 也可直接作为 `kind` 做数值排序，未知值在末尾。分组中数值用精确匹配字符串（如 `["0"]`），布尔值用 `["true"]` / `["false"]`。`HasAmmo` 表示余量大于 0，`HasBattery` 表示已装电池或独立电池（即使已耗尽），`HasLiquid` 表示有液体。未知状态不会命中真或假。

原版固体物品的常见制作性质包括 `cutting` 可切割、`hammering` 可捶打、`rippable` 可撕碎、`dressing` 敷料、`firestarter` 引火、`flammable` 易燃、`heatsource` 热源、`nails` 钉子、`foliage` 植物材料、`produce` 农产品、`meat` 肉类和 `flour` 面粉。液体配方还使用 `water`、`disinfectant`、`opiate`、`condiment`、`fat` 和 `blood` 等性质。物品的性质来自 `ItemInfo.qualities`，数值表示该性质的工具等级。当前 `Quality` 分组按性质 ID 匹配。

例如，`"match": { "Category": ["medical"], "Tag": ["my_tag"] }` 需要物品同时属于 `medical` 并带有 `my_tag`。把 `my_tag` 换成物品数据中的实际标签。开发者可通过 `GameItemCatalog.TryGetItem` 读取物品定义的 `Tags`。

每个物品归入第一个匹配的组。降序只反转匹配组之间的顺序，未匹配物品始终排在这些组之后。同组物品继续比较下一条规则。

```json
{
  "name": "急救用品优先",
  "kind": "Group",
  "groups": [
    {
      "name": "绷带",
      "match": { "Id": ["bandage", "sterilizedbandage"] }
    },
    {
      "name": "其他医疗用品",
      "match": { "Category": ["medical"] }
    }
  ]
}
```

绷带先匹配第一组。其他 `medical` 物品进入第二组。其余物品排在两组之后。在 **规则优先级** 页可以修改排序方向和调整整条规则的优先级。用 JSON 编辑此例的分组条件。[原版扫描清单](<VANILLA-CLASSIFICATION.md>)

## 给规则作者和 Mod 开发者

在安装目录的规则文件顶层加上 `"$schema": "../docs/inventory-rule.schema.json"`，支持 JSON Schema 的编辑器即可提供字段提示和校验。请使用表中的字段拼写，对数值规则省略 `orderedValues`。

清单、启用规则或标签有误时，插件会保留物品原顺序。修复 BepInEx 日志指出的文件后重启游戏。未启用的规则不会在启动时解析；打开设置时会跳过损坏的候选并记录警告。其他 Mod 调用读取接口时会收到异常。[规则 JSON Schema](../inventory-rule.schema.json)

其他 Mod 可以调用 `InventorySortApi.LoadRuleFile(path)` 读取一条规则，或调用 `InventorySortApi.LoadRuleDirectory(path)` 读取一组规则。将所得规则组成 `SortProfile`，或直接将读取到的方案传给 `InventorySortApi.Sort`。读取接口保留当前共享方案。[API 调用示例](README.md#给其他-mod-的接口)
