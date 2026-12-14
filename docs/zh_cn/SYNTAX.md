# 规则编写语法

[文档首页](README.md) · [English](../en/SYNTAX.md)

下面的路径都从 `BepInEx/plugins/InventoryRuleSorter/` 开始。退出游戏，先备份整个 `rules/`。JSON 文件用 UTF-8、双引号，不写注释或尾逗号。**一条规则一个文件，只有清单决定启用顺序。** 以下示例从随包方案开始；已有方案只需在原清单中插入文件名。

## 1. 按字段排序

把以下内容放在 `rules/medical-first.json`。`kind` 选择比较字段；`name` 是显示名，省略时使用文件名主干。`descending` 默认是 `false`。`orderedValues` 指定文本值的优先顺序。

```json
{
  "$schema": "../docs/inventory-rule.schema.json",
  "name": "医疗用品优先",
  "kind": "Category",
  "descending": false,
  "orderedValues": ["medical", "tool"]
}
```

编辑 [rules/enabled.json](../../rules/enabled.json)，把新文件放在两条默认规则之前，然后重启游戏并整理容器：

```json
{ "enabled": ["medical-first.json", "mod-name.json", "visual-similarity.json"] }
```

结果是 `medical`、`tool`、其余类别按类别 ID 排列。同一类别内先按来源模组，再按默认排序。所有阶段都相同时保留输入顺序。`Category` 需要手动写入清单，不在 **+ 添加规则** 的候选列表里。

## 2. 只把部分物品提前

如果只想让绷带排在其他医疗用品前面，**其余物品不按类别拆开**，用下面的 `Group` 替换 `medical-first.json` 的内容，清单不变：

```json
{
  "kind": "Group",
  "name": "急救优先",
  "groups": [
    { "name": "绷带", "match": { "Id": ["bandage", "sterilizedbandage"] } },
    { "name": "其他医疗用品", "match": { "Category": ["medical"] } }
  ]
}
```

从上到下取第一个命中的组。`match` 中不同字段之间是“且”，同一字段的多个值是“或”。例如 `"match": {"Category":["medical"],"Tag":["a","b"]}` 要求类别为 `medical`，并自带 `a` 或 `b` 标签。数组里的值一律用字符串，数值和布尔值也写成 `["0"]`、`["true"]`。没有命中的物品留在最后，继续按后续规则排。完整字段见[规则 JSON](RULE-JSON.md)。

## 3. 用标签复用判断条件

要优先排列绷带和含水物品，在 `rules/tags/supplies.json` 新建一个标签：

```json
{
  "name": "补给",
  "itemIds": ["bandage", "sterilizedbandage"],
  "scriptFile": "./rules/scripts/supplies.js"
}
```

在 `rules/scripts/supplies.js` 写下面的函数。静态 ID 已命中时直接入组；否则看函数的布尔返回值。只需要静态名单时，省略 `scriptFile` 和脚本即可。

```js
function matches(item) {
    return item.hasLiquid('water');
}
```

新建 `rules/supplies-first.json`。这里的 `CustomTag` 引用**标签定义**，不是它内部的 JS 文件。内置标签使用随包脚本路径，例如 `./rules/scripts/tool.js`。

```json
{
  "name": "补给优先",
  "kind": "Group",
  "groups": [
    { "name": "补给", "match": { "CustomTag": ["./rules/tags/supplies.json"] } }
  ]
}
```

在 `rules/enabled.json` 用新规则替换第一条，重启后整理：

```json
{ "enabled": ["supplies-first.json", "mod-name.json", "visual-similarity.json"] }
```

绷带和含 `water` 的物品先排，空瓶不匹配。清单只列规则文件，不列标签或脚本。也可以在组内用 `script` 或 `scriptFile` 代替 `match` 做一次性判断，三者只能选一个。更多示例见[脚本入口、物品字段和引用](DYNAMIC-TAGS.md)。

## 4. 调整默认排序

布尔条件决定“属于哪组”，视觉规则决定“如何分类和评分”。[随包规则](../../rules/visual-similarity.json)使用顶层小写开头的 `customTag`，值是单个字符串：

```json
{ "kind": "VisualSimilarity", "customTag": "./rules/scripts/visual-similarity.js" }
```

要改变相邻评分，编辑 **自定义标签 → 默认排序** 的 `score(distance)`；要调整类别，查看 `classifyItem(item, context)`。不要把 `matches` 当作评分函数。详见[默认排序与评分](VISUAL-SIMILARITY.md)。

## 5. 验证与恢复

- **没有变化：** 核对清单里的文件名、扩展名和优先级。前面的规则已分出先后时，后面的规则不会改动它们。修改文件后重启游戏，再点一次整理。
- **加载失败：** 查看 `BepInEx/LogOutput.log` 指出的文件、行号和列号。检查拼写、引用和循环依赖。上例的 [JSON Schema](../inventory-rule.schema.json) 只校验规则，不校验清单、标签或脚本。
- **停用或恢复：** 从清单移除规则名即可停用。`{"enabled": []}` 关闭所有规则；删除清单会触发旧版加载方式。损坏的标签仍可能被读取，应修复它或恢复整份备份。设置页保存前的规则库在同级 `rules.bak/`。
