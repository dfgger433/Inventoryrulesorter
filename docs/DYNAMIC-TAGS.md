# 自定义标签与 JavaScript 分组

打开背包的 **Sort → 自定义标签** 即可看到「材料」「工具」「装备」。在 **自定义规则** 中可直接选择它们，JavaScript 中则用 `context.group('材料')`、`context.group('工具')` 或 `context.group('装备')`。JSON 的 `match` 可写 `"CustomTag": ["材料"]`。默认视觉规则也查询这些标签。

| 标签 | 默认判定 |
| --- | --- |
| 材料 | 物品自带 `material` 标签。 |
| 工具 | 类别为 `tool` 或自带 `tool` 标签，且没有 `material` 标签。 |
| 装备 | 物品的装备槽位非空。 |

判定忽略大小写和首尾空格。可往 **静态物品 ID** 中逐行加入 ID，如 `machete`，也可编辑 JavaScript 条件。命中静态 ID 时直接入组。已有同名定义优先生效，点击 **恢复默认** 并保存即可改回内置定义。

要按物品属性判断其他物品，可在 **自定义标签 → JavaScript** 中粘贴完整的 `matches` 函数。**自定义规则 → JavaScript** 使用相同写法：升序时返回 `true` 的物品排在前面，同组内再比较下一条规则。例：优先排列至少有 5 发弹药的物品。

```js
function matches(item, context) {
    return item.ammoRounds != null && item.ammoRounds >= 5;
}
```

`item` 是当前物品的快照，`context` 用来查询当前方案中的标签和规则。每条执行路径都应返回布尔值 `true` 或 `false`。点击 **保存更改** 后才写入磁盘。若只需检查类别、ID 或某一种制作性质，使用 [JSON 的 `match`](<RULE-JSON.md#按自定义分组排序>) 即可，不需要 JavaScript。

## 读取物品数据

| 属性 | 值和用法 |
| --- | --- |
| `item.id`、`item.name`、`item.category` | 物品 ID、当前显示名称、类别。优先用稳定的 ID 而不是翻译后的名称判断。 |
| `item.tags` | 物品定义自带的标签数组，如 `item.tags.includes('material')`。不包含玩家的自定义标签。 |
| `item.iconShape`、`item.wearableVisualOffset` | 图标轮廓家族，如 `compact:upper`，以及装备的穿戴绘制偏移。缺少家族时 `iconShape` 为空字符串，缺少偏移时 `wearableVisualOffset` 为 `null`。 |
| `item.qualities` | 制作性质名到等级数值的对象，如 `{ "cutting": 0, "hammering": 2 }`。`'cutting' in item.qualities` 检查键是否存在；`item.qualities.hammering >= 2` 检查等级。等级为 `0` 不代表缺少该性质。 |
| `item.roles` | 配方用途数组：`[]`、`['tool']`、`['material']` 或两种都有。`tool` 表示至少一个固体配方槽位不直接销毁这个输入（仍可能扣耐久），`material` 表示至少一个槽位直接消耗它。它们不是物品自带标签，不能据此判定物品本身是工具。 |
| 其他元数据 | 使用 camelCase，例如 `item.modId`、`item.equipmentSlot`、`item.ammoRounds`、`item.batteryCharge`、`item.liquidTotal`。实例状态可能未知；判断是否为零时用 `=== 0`，不要用 `!值`。 |

JavaScript 字符串比较和数组的 `includes` 区分大小写。原始标签和性质名保留拼写；若要忽略大小写，先用 `toLowerCase()` 统一比较。

## 识别配方和液体

这些函数可在动态标签、脚本分组的 `matches(item, context)` 或视觉规则的 `classifyItem(item, context)`、`isTool(item)` 中调用。它们只读取当前物品的快照，不会修改物品或库存。

| 调用 | 判断 |
| --- | --- |
| `item.hasRecipe()` | 是否作为固体材料、工具或产物出现在已加载的配方中。 |
| `item.hasRecipe('result_id')` | 物品是否与指定产物 ID 的任一配方有关。可加第二个参数 `'material'`、`'tool'` 或 `'product'` 限定用途。 |
| `item.hasLiquid()` | 当前是否有正含量的液体。 |
| `item.hasLiquid('water')` | 当前是否有指定 ID 的液体；混合液中任意成分都可单独检查。 |
| `item.isContainer` / `item.containerCapacity` | 是否能存放固体物品，以及最大承重（kg）。 |
| `item.isLiquidContainer` / `item.liquidCapacity` | 是否为液体容器（空瓶也算），以及最大容量（mL）。 |

配方产物 ID 和液体 ID 查询忽略大小写；容量未知时为 `null`。配方按定义的 ID、制作性质和等级识别，不判断当前耐久或库存能否立即完成制作，也不把容器内的液体算作容器自身的配方用途。静态物品目录没有实时液体内容；需要区分空瓶和未知内容时，查看 `item.liquidTotal`（分别为 `0` 和 `null`）。

```js
function matches(item) {
    return item.hasRecipe('plank', 'material') || item.hasLiquid('water');
}
```

## 按配方用途筛选

**自定义标签 → JavaScript** 提供「配方工具」和「配方材料」示例。「配方工具」要求配方保留且从不消耗该物品，并且它至少有切割或捶打性质。「配方材料」要求配方只消耗该物品，并且它至少有一种制作性质。相同条件也可作为独立候选规则启用。[纯工具优先](<../rule-candidates/scripts/pure-tools.js>) · [有性质的纯材料优先](<../rule-candidates/scripts/pure-materials.js>)

## 引用标签和规则

以下示例排除「排除」标签中的物品；其他物品只要命中「工作台用品」规则，或命中「材料优先级」规则的「可用材料」组，就返回 `true`。

```js
function matches(item, context) {
    if (context.group('排除')) return false;

    return context.rule('工作台用品')
        || context.ruleGroup('材料优先级', '可用材料');
}
```

| 调用 | 对当前物品的判断 |
| --- | --- |
| `context.group('工具')` | 是否命中同名自定义标签的静态名单或脚本。 |
| `context.rule('工作台用品')` | 是否命中已启用的具名 `Group` 排序规则的任意一组。 |
| `context.ruleGroup('材料优先级', '可用材料')` | 是否命中指定规则中的指定组。 |

名称必须直接写成**字符串字面量**，不要传变量、拼接名称或用 `item.category` 生成名称。自定义的标签、规则和分组应先在方案中定义。保存时会核对 `matches` 的引用并检查循环依赖。

## 手工保存与迁移

启用的排序规则位于 `rules/`，新建或修改过的标签一条一个 JSON，位于 `rules/tags/`。标签名来自 JSON 的 `name`。把条件写在单独的 `.js` 中，JSON 用 `scriptFile` 指向它。例如，把下面的标签放进 `rules/tags/`：

```json
{
  "name": "工作用品",
  "itemIds": ["my_mod.special_tool"],
  "scriptFile": "scripts/workbench.js"
}
```

在 `rules/scripts/workbench.js` 中写完整函数。此例直接引用内置的「工具」标签：

```js
function matches(item, context) {
    return context.group('工具') || item.roles.includes('tool');
}
```

规则里的某个分组也可用 `scriptFile`。候选规则从 `rule-candidates/` 查找对应脚本。手写 JSON 的 `script` 也可内嵌完整的新函数，设置页保存时会将它写到独立文件。旧版 `rules/tags/definitions.json` 中的静态名单仍可加载。

**旧磁盘脚本不会执行。** 标签的静态 ID 会保留；旧脚本分组会在加载规则目录时跳过，同一规则里的其他有效分组仍然生效。先备份原文件，再把旧条件改写为完整的 `function matches(item, context) { ... }`：旧的 `role('tool')` 改读 `item.roles`，旧的 `group('工具')` 改为 `context.group('工具')`。原本只使用 JSON `match` 的分组不需要改动。
