# Inventory Rule Sorter 规则 JSON 规范

## 放置与启用

一个 UTF-8 `.json` 文件定义一条规则。用 JSON 对象作为文件根节点。

| DLL 同级目录 | 何时读取 | 用途 |
| --- | --- | --- |
| `rules/` | 游戏启动时 | 已启用的规则，按文件名排序。用 `0001.json`、`0002.json` 等等宽编号控制先后。 |
| `rules/tags/` | 游戏启动时 | 每条自定义标签一个 JSON 文件。 |
| `rules/scripts/` | 随规则读取 | 动态 JavaScript，保存为 `.js` 文件并由 JSON 的 `scriptFile` 引用。 |
| `default-tags/` | 游戏启动时 | 随包默认动态分组；玩家已有同名标签时保留玩家的定义。 |
| `rule-candidates/` | 打开背包设置时 | **添加规则** 中的候选项。选中后点击 **保存更改**，规则才进入启用列表。 |

设置页保存时会按列表顺序重写启用规则的文件名，并把上一组存到 `rules.bak/`。自定义标签一条一个文件，脚本单独写入 `rules/scripts/`。如果直接编辑启用规则文件，重启游戏读取。编辑候选文件后重新打开设置页即可。

## 通用字段

| 字段 | 类型 | 用途 |
| --- | --- | --- |
| `kind` | 字符串，必填 | 选择比较方式。见下表。 |
| `name` | 字符串，可选 | 设置页显示的名称。省略或留空时用去掉扩展名的文件名。多个 `Group` 候选应使用不同的名称，便于分别启用。 |
| `descending` | 布尔值，可选 | `false` 为升序，也是默认值。`true` 反转已知值之间的顺序。 |
| `orderedValues` | 字符串数组，可选 | 为文本类型指定优先值。数值类型按数值大小比较。`Group` 使用 `groups`。 |
| `groups` | 对象数组 | `Group` 必填。每个对象定义一组物品。 |

规则按列表从上到下生效。每条规则只处理前面所有规则都打平的物品。全部规则都相等时保留输入顺序。

## 按物品字段排序

| `kind` | 比较内容 | `orderedValues` |
| --- | --- | --- |
| `Category` | 物品类别，如 `medical`、`custom` | 类别 ID |
| `EquipmentSlot` | 装备槽位，如 `hat`、`outertorso` | 槽位 ID |
| `ModName` | 来源模组 | 优先使用 CUCoreLib 来源 ID。模组名称和 ID 也用于后续比较。 |
| `Name` | 物品显示名称 | 当前语言下的名称 |
| `Id` | 物品 ID | 物品 ID |
| `IdCluster` | 将相同 ID 的实例排在一起，各组按 ID 首次出现的顺序排列 | 省略 |
| `Weight` | 重量 | 省略 |
| `Value` | 价值 | 省略 |
| `Condition` | 实例耐久状态 | 省略 |
| `Count` | 调用方提供的堆叠或分组数量 | 省略 |
| `RegistryOrder` | 注册顺序 | 省略 |
| `AmmoRounds` | 当前弹药余量，单位为发 | 省略 |
| `AmmoMaxRounds` | 当前供弹配置的总容量，枪械计入膛内位置 | 省略 |
| `BatteryCharge` | 当前电量，使用原版电量单位 | 省略 |
| `BatteryMaxCharge` | 电池满电容量，使用原版电量单位 | 省略 |
| `LiquidContents` | 先比较实际液体的制作性质，再比较液体成分 ID | 省略 |
| `LiquidTotal` | 当前液体总量，单位为毫升 | 省略 |
| `LiquidCapacity` | 液体容器容量，单位为毫升 | 省略 |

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

### 按物品 ID 聚拢

在背包 **Sort → 添加规则** 中选择 **按物品 ID 聚拢**。用上下箭头调整它与其他规则的先后，选择升序或降序后点 **保存更改**。`IdCluster` 省略 `orderedValues`。[随包候选](<../rule-candidates/0025.json>)

`IdCluster` 在前面规则全部打平的范围内，将相同物品 ID（忽略大小写）的实例排在一起，每个实例都单独保留。升序时，各组按该 ID 在此范围的输入中首次出现的顺序排列。降序反转非空 ID 的组序。空白或缺失 ID 的实例在两个方向都归入最后一组。后续规则只在每组内排序。

例如，在 **自定义规则** 页用标签或图形编程创建「工具优先」，点 **排序阶段…**，优先级列表会选中这条分类规则。再通过 **添加规则** 启用「按物品 ID 聚拢」和「耐久状态」，用上下箭头将它们紧接在「工具优先」之后。假设工具组的输入依次是 `wrench`（耐久 80）、`hammer`（50）、`WRENCH`（20），聚拢和耐久均为升序时，结果是 `WRENCH`（20）、`wrench`（80）、`hammer`（50）。只将聚拢改为降序，`hammer` 就会排在两把扳手前面。每个阶段保存为单独的规则文件。

其他 Mod 可调用 `RuleSorter.Sort`，或将原始输入顺序传给 `RuleSorter.CreateComparer(profile, inputOrder)`，以获得相同的簇序。单参数 `RuleSorter.CreateComparer(profile)` 没有输入顺序，按 ID 字典序排列各簇。

### 液体内容排序

在背包设置中添加 **液体内容排序（同性质优先）**。要让不同容器装着的同性质液体排在一起，把它移到容器名称、物品 ID 等规则之前。[随包候选](<../rule-candidates/0022.json>)

`LiquidContents` 读取物品实例中含量大于零的液体。每种成分的制作性质来自液体注册定义的 `qualities`。例如，清水 `water` 和碳酸水 `carbonatedwater` 都具有 `water` 性质，会排在同一组。混合液取全部成分的性质并集，先将去重后的性质 ID 按字典序比较，同组再比较去重后的液体 ID 序列。比较忽略大小写，成分加入次序和毫升数均不影响结果。同配方的容器要按量细分，可把 `LiquidTotal` 放到下一条。

带有已知性质的液体排在前面，随后是仅有成分 ID 的液体、已知空容器、缺少成分数据的物品。降序反转各组内部的比较方向。其他 Mod 可直接用 `GameItemCatalog.Sort` 排序实际物品实例；自行构造元数据时，可在 `WithRuntimeState(liquidContents: ...)` 后调用 `WithLiquidQualities`，按成分 ID 提供性质 ID 集合。

## 按标签创建规则

背包设置中的 **自定义标签** 页按物品 ID 定义标签，一行一个。名称和 ID 匹配均忽略大小写。标签属于当前排序方案，每条标签保存为 `rules/tags/` 下的独立 JSON 文件，名称以 `name` 字段为准。例如：

```json
{
  "name": "工具",
  "itemIds": ["machete", "titaniummachete"]
}
```

需要动态判断时，把脚本保存为 `rules/scripts/` 下的 `.js` 文件，并在标签 JSON 中用 `scriptFile` 引用；也可以直接写内嵌 `script` 字符串。

```json
{
  "name": "工作用品",
  "itemIds": ["my_mod.special_tool"],
  "scriptFile": "scripts/workbench.js"
}
```

```js
// rules/scripts/workbench.js
return group("工具") || (quality("hammering") && role("tool"));
```

**自定义规则** 页可以把自定义标签和物品自带标签排列成优先级。下面的规则在升序下先匹配自定义标签「工具」，再匹配物品定义里的 `material`。`CustomTag` 从方案的成员表查物品 ID，`Tag` 从物品本身的 `Tags` 查标签，因此同名标签也可以分别引用。

```json
{
  "kind": "Group",
  "name": "工具与材料优先",
  "groups": [
    { "name": "工具", "match": { "CustomTag": ["工具"] } },
    { "name": "材料", "match": { "Tag": ["material"] } }
  ]
}
```

`InventorySortApi.LoadRuleDirectory(path)` 同时读取该目录下的规则、`tags/` 中的每条标签和它们引用的 `scripts/` 脚本。单独调用 `LoadRuleFile` 时，可以用 `new SortProfile(new[] { rule }, tags)` 提供成员定义，`tags` 是一组 `CustomTag`。旧版的 `tags/definitions.json` 仍然兼容；保存后会拆分为每条标签一个文件。

## 按自定义分组排序

`kind` 写为 `Group`。`groups` 按优先级排列，每组包含非空的 `name`，以及 `match`、`script` 或 `scriptFile` 之一。`match` 至少包含一个字段，每个字段的值都是非空字符串数组。动态脚本建议保存为单独的 `.js` 文件并由 `scriptFile` 引用，路径相对于规则目录；手写文件也可以继续使用内嵌 `script` 字符串。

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

绷带先匹配第一组。其他 `medical` 物品进入第二组。其余物品排在两组之后。在设置页可以修改排序方向和调整整条规则的优先级。用 JSON 编辑分组条件。[随包候选示例](<../rule-candidates/0011.json>) · [制作性质候选](<../rule-candidates/0012.json>) · [弹药状态候选](<../rule-candidates/0013.json>) · [电池状态候选](<../rule-candidates/0014.json>) · [液体状态候选](<../rule-candidates/0015.json>) · [原版扫描清单](<VANILLA-CLASSIFICATION.md>)

## 给规则作者和 Mod 开发者

在安装目录的规则文件顶层加上 `"$schema": "../docs/inventory-rule.schema.json"`，支持 JSON Schema 的编辑器即可提供字段提示和校验。请使用表中的字段拼写，对数值规则省略 `orderedValues`。

任意文件有格式错误时，插件会停用该次读取的规则集合。修复 BepInEx 日志指出的文件后，重启游戏以读取启用规则，或重新打开设置页以读取候选规则。其他 Mod 调用读取接口时会收到异常。[JSON Schema](<inventory-rule.schema.json>)

其他 Mod 可以调用 `InventorySortApi.LoadRuleFile(path)` 读取一条规则，或调用 `InventorySortApi.LoadRuleDirectory(path)` 读取一组规则。将所得规则组成 `SortProfile`，或直接将读取到的方案传给 `InventorySortApi.Sort`。读取接口保留当前共享方案。[API 调用示例](<../README.md#给其他-mod-的接口>)
