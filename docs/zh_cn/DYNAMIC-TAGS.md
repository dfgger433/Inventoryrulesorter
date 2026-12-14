# 自定义标签与 JavaScript 分组

[文档首页](README.md) · [English](../en/DYNAMIC-TAGS.md) · [语法入门](SYNTAX.md)

背包 **Sort → 自定义标签** 显示标签名称，规则和脚本按相对于插件根目录的路径引用它们。内置标签的定义在 [rules/tags/defaults/](../../rules/tags/defaults/)，对应的 JS 在 `./rules/scripts/`。例如在 JSON 中写 `"CustomTag": ["./rules/scripts/material.js"]`，在 JS 中写 `context.group('./rules/scripts/material.js')`。

| 标签 | 引用路径 | 默认判定 |
| --- | --- | --- |
| 材料 | `./rules/scripts/material.js` | 物品自带 `material` 标签。 |
| 工具 | `./rules/scripts/tool.js` | 类别为 `tool` 或自带 `tool` 标签，且没有 `material` 标签。原版迷你血肉重塑仪除外。 |
| 装备 | `./rules/scripts/equipment.js` | 物品的装备槽位非空。 |
| 储物容器 | `./rules/scripts/container.js` | `item.isContainer` 为真。 |
| 液体容器 | `./rules/scripts/liquid-container.js` | `item.isLiquidContainer` 为真。 |
| 模组兜底 | `./rules/scripts/fallback.js` | 非原版物品。 |
| 原版用途组 | `./rules/scripts/vanilla.js` | 原版、有用途组且没有配方依赖族。 |
| 其他物品 | `./rules/scripts/other.js` | 排除前述标签及配方材料后的剩余物品。 |
| 默认排序 | `./rules/scripts/visual-similarity.js` | 分类和相邻评分，仅用于视觉排序。 |

判定忽略大小写和首尾空格。可往 **静态物品 ID** 中逐行加入 ID，如 `machete`，也可编辑 JavaScript 条件。命中静态 ID 时直接入组。已有同名定义优先生效，点击 **恢复默认** 并保存即可改回内置定义。

「默认排序」是[视觉排序标签](VISUAL-SIMILARITY.md)，单独负责分类和评分，不提供静态 ID，也不作为布尔条件使用。选择它即可编辑脚本。

## 脚本入口与限制

普通标签可在 **自定义标签 → JavaScript** 中粘贴完整的 `matches` 函数，再到 **自定义规则** 页选择该标签。升序时返回 `true` 的物品排在前面，同组内再比较下一条规则。例：优先排列电量至少为 5 的物品。

```js
function matches(item, context) {
    return item.batteryCharge != null && item.batteryCharge >= 5;
}
```

`item` 是当前物品的快照，`context` 用来查询当前方案中的标签和规则。每条执行路径都应返回布尔值 `true` 或 `false`。点击 **保存更改** 后才写入磁盘。若只需检查类别、ID 或某一种制作性质，使用 [JSON 的 `match`](<RULE-JSON.md#按自定义分组排序>) 即可，不需要 JavaScript。

在顶层声明一个同步普通函数 `function matches(item) { ... }` 或 `function matches(item, context) { ... }`。可以另写辅助函数，但不能用箭头赋值、`async`、生成器或裸 `return` 代替入口。`1`、字符串、`null` 和遗漏返回值都不是布尔值。

判定脚本以严格模式执行，每次判定有独立环境，不能编译字符串或依赖上一次调用的全局状态。源码上限为 65,536 个 UTF-16 代码单元。执行限制包括 10,000 条语句、32 层递归、8 MiB 内存、250 毫秒超时、数组长度上限 65,536 和正则超时 50 毫秒。视觉脚本另有 16,384 个 UTF-16 代码单元的源码限制。

## 读取物品数据

| 属性 | 值和用法 |
| --- | --- |
| `item.id`、`item.name`、`item.category` | 物品 ID、当前显示名称、类别。优先用稳定的 ID 而不是翻译后的名称判断。 |
| `item.tags` | 物品定义自带的标签数组，如 `item.tags.includes('material')`。不包含玩家的自定义标签。 |
| `item.iconShape`、`item.wearableVisualOffset` | 图标轮廓家族，如 `compact:upper`，以及装备的穿戴绘制偏移。缺少家族时 `iconShape` 为空字符串，缺少偏移时 `wearableVisualOffset` 为 `null`。 |
| `item.qualities` | 制作性质名到等级数值的对象，如 `{ "cutting": 0, "hammering": 2 }`。`'cutting' in item.qualities` 检查键是否存在；`item.qualities.hammering >= 2` 检查等级。等级为 `0` 不代表缺少该性质。 |
| `item.isRecipeMaterial` / `item.materialTier` | 是否纳入固体材料分级，以及制作等级（0、1、2……）。未纳入或无法解析等级时，`materialTier` 为 `null`。[材料分级](<MATERIAL-RECIPE.md>) |
| `item.materialGroup` | 配方依赖族键，例如 `foliage` 或 `woodscraps`。同族物品由配方原料和产物关系相连；没有可解析依赖时为 `null`。 |
| `item.vanillaGroup` | [原版用途组](<VANILLA-GROUPS.md>)的候选键，例如 `vanilla:17:dressings`。两位数字表示组序，随清单顺序调整。模组物品和不在清单中的 ID 返回 `null`。默认规则优先采用装备、工具和已有的配方族。 |
| `item.materialRecipe` | 旧版一级固体原料族键，例如 `foliage`。未匹配时为 `null`；新脚本请用 `item.materialGroup` 分组、`item.materialTier` 排序。 |
| `item.roles` | 配方用途数组：`[]`、`['tool']`、`['material']` 或两种都有。`tool` 表示至少一个固体配方槽位不直接销毁这个输入（仍可能扣耐久），`material` 表示至少一个槽位直接消耗它。它们不是物品自带标签，不能据此判定物品本身是工具。 |
| `item.modId`、`item.modName`、`item.isVanilla` | 来源 ID、显示名、是否原版。 |
| `item.equipmentSlot`、`item.wearable`、`item.iconName`、`item.iconAspect` | 槽位、是否可穿戴、图标名、宽高比。可穿戴状态和比例可能为 `null`。 |
| `item.weight`、`item.value`、`item.condition`、`item.count`、`item.registryOrder` | 重量、价值、耐久、数量和注册顺序。 |
| `item.ammoRounds`、`item.ammoMaxRounds`、`item.ammoType` | 游戏提供的当前数量、上限及类型 ID。 |
| `item.batteryCharge`、`item.batteryMaxCharge`、`item.batteryType` | 当前电量、容量和电池类型 ID。 |
| `item.liquidTotal`、`item.liquidContents`、`item.liquidTypeIds`、`item.liquidQualities` | 总量（mL）、成分 ID 到毫升数的映射、成分 ID 数组和液体制作性质数组。 |

快照及其数组和映射只读。未知数值为 `null`，判断零值请用 `=== 0`。JavaScript 字符串比较和数组的 `includes` 区分大小写。原始标签和性质名保留拼写；若要忽略大小写，先用 `toLowerCase()` 统一比较。

## 识别配方和液体

这些函数可在动态标签、脚本分组的 `matches(item, context)` 或视觉规则的 `classifyItem(item, context)`、`isTool(item)` 中调用。它们只读取当前物品的快照，不会修改物品或库存。

| 调用 | 判断 |
| --- | --- |
| `item.hasRecipe()` | 是否作为固体材料、工具或产物出现在已加载的配方中。 |
| `item.hasRecipe('result_id')` | 物品是否与指定产物 ID 的任一配方有关。可加第二个参数 `'material'`、`'tool'` 或 `'product'` 限定用途。 |
| `item.hasLiquid()` | 当前是否有正含量的液体。 |
| `item.hasLiquid('water')` | 当前是否有指定 ID 的液体；混合液中任意成分都可单独检查。 |
| `item.isContainer` / `item.containerCapacity` | 是否属于储物容器组，以及最大承重（kg）。原版迷你血肉重塑仪的内部槽位不算储物容器。 |
| `item.isLiquidContainer` / `item.liquidCapacity` | 是否属于液体容器组（空瓶也算），以及最大容量（mL）。药品能有容量和成分，但不属于液体容器组。 |

配方产物 ID 和液体 ID 查询忽略大小写；容量未知时为 `null`。配方按定义的 ID、制作性质和等级识别，不判断当前耐久或库存能否立即完成制作，也不把容器内的液体算作容器自身的配方用途。静态物品目录没有实时液体内容；需要区分空瓶和未知内容时，查看 `item.liquidTotal`（分别为 `0` 和 `null`）。

```js
function matches(item) {
    return item.hasRecipe('plank', 'material') || item.hasLiquid('water');
}
```

## 按配方用途筛选

**自定义标签 → JavaScript** 提供「配方工具」和「配方材料」示例。「配方工具」要求配方保留且从不消耗该物品，并且它至少有切割或捶打性质。「配方材料」按配方材料分级的范围筛选，并排除归入「工具」或「装备」的物品；没有制作性质的原料也能匹配。相同条件也可写入自定义规则 JSON，作为动态分组使用。

## 引用标签和规则

以下示例排除「排除」标签中的物品；其他物品只要命中「工作台用品」规则，或命中「材料优先级」规则的「可用材料」组，就返回 `true`。

```js
function matches(item, context) {
    if (context.group('./rules/tags/排除.json')) return false;

    return context.rule('工作台用品')
        || context.ruleGroup('材料优先级', '可用材料');
}
```

| 调用 | 对当前物品的判断 |
| --- | --- |
| `context.group('./rules/scripts/tool.js')` | 是否命中工具标签的静态名单或脚本。 |
| `context.rule('工作台用品')` | 是否命中已启用的具名 `Group` 排序规则的任意一组。 |
| `context.ruleGroup('材料优先级', '可用材料')` | 是否命中指定规则中的指定组。 |

示例中的标签和两条规则需要预先定义。标签路径、规则名和分组名必须直接写成**非空字符串字面量**。不要拼接字符串、传变量、给 `context` 起别名或用方括号调用。`ruleGroup` 的两个名称均不能含 `/`。`context.group()` 查询已加载的标签，不会执行任意路径上的脚本。保存时会核对引用并检查循环依赖。旧版名称引用仍兼容。视觉脚本的 `classifyItem` 只支持 `context.group` 查询。

## 手工保存与迁移

升级时，安装脚本将旧版 `default-tags/` 中的定义迁入 `rules/tags/defaults/`，把旧脚本迁入 `rules/scripts/` 并更新引用。若新旧两份同名定义都改过，保留新目录中的定义，旧版另存为 `.legacy` 备份，不自动加载。旧目录若有其他文件，会保留这些文件和所在目录。

新建标签按 JSON 文件路径引用，例如 `./rules/tags/workbench.json`。修改 `name` 不改变文件路径。游戏内修改内置标签后，会在 `rules/tags/` 中保存覆盖，`overrides` 记录原脚本路径，所有引用仍然有效。直接修改 `rules/scripts/` 中的脚本后重启游戏。如已有覆盖，请先在标签页恢复默认并保存。普通玩家标签示例：

```json
{
  "name": "工作用品",
  "itemIds": ["my_mod.special_tool"],
  "scriptFile": "./rules/scripts/workbench.js"
}
```

在 `rules/scripts/workbench.js` 中写完整函数。此例直接引用内置的「工具」标签：

```js
function matches(item, context) {
    return context.group('./rules/scripts/tool.js') || item.roles.includes('tool');
}
```

规则里的某个分组也可用 `scriptFile`。候选规则从 `rules/` 查找对应脚本。手写 JSON 的 `script` 也可内嵌完整的新函数，设置页保存时会将它写到独立文件。旧版 `rules/tags/definitions.json` 中的静态名单仍可加载。

一个标签只选 `script` 和 `scriptFile` 之一。普通标签可用 `itemIds`；视觉标签必须写 `"kind": "VisualSimilarity"` 并提供评分脚本，不能写 `itemIds`。例如下面是一个独立的普通标签，可存为 `rules/tags/charged.json`：

```json
{
  "name": "有电量",
  "script": "function matches(item) { return item.batteryCharge !== null && item.batteryCharge > 0; }"
}
```

**旧版裸 `return` 脚本不会执行。** 标签的静态 ID 会保留；旧脚本分组会在加载规则目录时跳过，同一规则里的其他有效分组仍然生效。先备份原文件，再把旧条件改写为完整的 `function matches(item, context) { ... }`：旧的 `role('tool')` 改读 `item.roles`，旧的 `group('工具')` 改为 `context.group('./rules/scripts/tool.js')`。原本只使用 JSON `match` 的分组不需要改动。
