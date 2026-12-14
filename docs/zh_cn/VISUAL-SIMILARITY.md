# 默认排序（原「视觉同类相邻」）

[文档首页](README.md) · [English](../en/VISUAL-SIMILARITY.md)

全新安装先按**来源模组**分组，再在每个来源内应用**默认排序**。[默认视觉规则](../../rules/visual-similarity.json) 按相对路径引用[视觉标签](../../rules/tags/defaults/visual-similarity.json)，标签中的 `classifyItem(item, context)` 决定分组，`score(distance)` 为同组物品的相似程度打分。

分类与评分脚本的源码在仓库的 [rules/scripts/visual-similarity.js](../../rules/scripts/visual-similarity.js)。安装后，规则仍通过插件相对路径 `./rules/scripts/visual-similarity.js` 引用它。

## 分组顺序

视觉阶段只整理前面规则打平的物品。在这个范围内，升序与降序都保留以下组序。

| 先后 | 哪些物品进入这一组 |
| --- | --- |
| 1. 装备 | 命中「装备」标签。先按槽位 ID 排列，再在同槽内按图标家族分组。通过自定义标签加入的无槽位装备也会归入装备组。 |
| 2. 工具 | 单性质工具中 `cutting`、`hammering` 在前，其他按性质 ID 排列。随后按性质数从少到多排列多性质工具，无性质的工具在本组最后。 |
| 3. 容器 | 储物容器按最大承重（kg）升序，不计其中物品。原版迷你血肉重塑仪按医疗用途归入「急救与复苏器械」组。 |
| 4. 液体容器 | 包含空瓶，按最大容量（mL）升序。药品、医疗用品、注射器和图鉴中的纯液体不入组。按物品本身判断，水壶装药液后仍是水壶。两类容器容量未知时都排在同类末尾。 |
| 5. 其他物品组 | 原版按[用途](<VANILLA-GROUPS.md>)分组。降级模式中，参与实际消耗配方的原料与产物共用配方组，不按原版材料族拆开。 |
| 6. 材料 | 位于已分组区域的末尾。先按[配方依赖族](MATERIAL-RECIPE.md)排列，再放没有族或用途的普通材料。 |
| 最后：未分组 | 没有进入以上分组的物品。 |

**降级模式。** 普通模组跳过原版材料族和用途组；只有材料标签或只提供工具性质不算消耗关系。若物品完整命中含 `ModId` 或 `ModName` 的专属 `Group` 规则，则保留其材料分组。也可在 `classifyItem` 的通用分支之前按 `item.modId` 返回专属分类，例如 `if (item.modId === 'example.mod') return 'material';`。已启用的前置自定义规则仍先执行。

**判定顺序与显示顺序不同。** 默认脚本用 `context.group('./rules/scripts/equipment.js')` 这样的调用依次检查 `equipment.js`、`tool.js`、`container.js`、`liquid-container.js`、`fallback.js`、`vanilla.js` 和 `other.js`，命中即返回。剩余物品若满足 `item.isRecipeMaterial` 或 `context.group('./rules/scripts/material.js')`，就归入材料，否则返回 `'other'`。修改标签定义并保存后，视觉排序和分组边框会采用修改后的判定。[内置标签的默认判据](DYNAMIC-TAGS.md)

**同组工具，低等级在前。** 单性质直接按等级升序。多性质先把每件物品的等级从高到低列出，再逐位比较。`[2, 2]` 排在 `[3, 0]` 之前，因为最高等级 2 小于 3。`[3, 0]` 又排在 `[3, 1]` 之前，因为最高等级相同而次高更低。

**组内顺序。** 同容量的液体容器先放有液体制作性质的，再放只有液体 ID 的，随后是空瓶，状态未知的在最后。同一状态内先比较性质，再比较实际液体 ID。前面条件打平时，支持配方排序的组会尽量让实际消耗的原料排在产物前，不把仅提供性质的工具当作原料。再按 ID 最长连续公共片段靠拢，视觉评分用于打平时的选择。降序也保留容量从小到大和原料在产物之前的约束。

`classifyItem(item, context)` 可用 `context.group('标签相对路径')` 查询当前方案，返回 `'equipment'`、`'tool'`、`'container'`、`'liquid-container'`、`'material-recipe'`、`'material'`、`'vanilla'`、`'fallback'` 或 `'other'`。返回 `'material'` 时，引擎按 `item.materialGroup` 划分配方依赖族。随包脚本在没有配方族且 `item.vanillaGroup` 有值时返回 `'vanilla'`，使用对应的原版用途组。自编脚本未返回 `'vanilla'` 时不会启用用途组。返回 `'material-recipe'` 仍使用旧版一级材料族。已有的 `isTool(item)` 脚本和仅含 `score(distance)` 的脚本仍可运行，沿用槽位优先、工具随后、其他物品合在末组的分组方式。

**同槽装备怎么分家族？** 比较图标的非透明区域，忽略透明留白和颜色。先看轮廓是宽、紧凑还是高，再看像素重心是偏上、居中还是偏下。不同材质的头盔只要槽位和这两项特征相同，就在同一视觉家族。图标缺失、不可读或打包方式不支持采样时，改用穿戴绘制偏移（`wearableVisualOffset`）。两者都缺失的物品在该槽位内另成一组。

## 在已有方案中启用

已有方案可从 **Sort → 规则优先级 → + 添加规则** 选择「默认排序」，也可以在 **自定义规则** 中单独选择这个标签。放在第一条时整理整个列表，放在类别规则后时，只在各类别内应用上述分组和评分。

手动启用时，将 [visual-similarity.json](../../rules/visual-similarity.json) 的文件名加入 [enabled.json](../../rules/enabled.json) 的 `enabled` 数组，不用复制脚本。最小规则为：

```json
{ "kind": "VisualSimilarity", "customTag": "./rules/scripts/visual-similarity.js" }
```

在 **Sort → 自定义标签 → 默认排序** 中修改脚本，点 **保存更改**。覆盖定义写到 `rules/tags/`，`scriptFile` 指向插件的 `./rules/scripts/`。点击 **恢复默认** 并保存可清除覆盖。手写视觉标签时指定 `"kind": "VisualSimilarity"`，提供 `name` 和 `scriptFile` 或 `script`，不写 `itemIds`。旧版直接引用自编脚本的规则不受该标签影响。

## 调整权重

`function score(distance)` 给同组内的一对物品打分。`distance('字段名')` 返回 `0` 至 `1`，越小越相似。两边都缺失计 `0`，只有一边缺失计 `1`。默认脚本使用图标名、图标宽高比、类别、标签、显示名称等特征，物品 ID 的拼写不参与评分。图标名和宽高比取自 sprite 元数据。缺少图标时仍可用其他特征评分。完整字段定义见源码 `src/InventoryRuleSorter/Core/ItemInfo.cs`。

更看重某种特征，就调高它的系数。例如，下面的脚本只比较图标名和宽高比。

```js
function score(distance) {
    return 8 * distance('IconName') + 5 * distance('IconAspect');
}
```

也可以分别写出中间结果。下例在两种图标差异中选较大值，再加上标签差异。

```js
function score(distance) {
    const icon = 8 * distance('IconName');
    const shape = 5 * distance('IconAspect');
    return Math.max(icon, shape) + 3 * distance('Tags');
}
```

- 类别、槽位、组件类型等比较是否相同。还可用 `distance('IconShape')` 比较图标轮廓家族，用 `distance('WearableVisualOffset')` 比较穿戴绘制偏移。物品名和图标名比较共享的单字及相邻字符，中文名无需分词。
- 标签、制作属性、配方用途、液体与电池等提供用途和状态线索。数值按相对差异比较，不让价格或容量的单位压过外形；默认脚本对数量、耐久、剩余电量等变化较快的字段赋予较低权重。
- `distance` 只能以固定字符串字段名直接调用，区分大小写。脚本引用的字段都会参与平局判定，包括零权重项。要将某个字段留给后续规则，就移除该字段的调用。
- 单条 `return` 中由非负数字、`distance`、`+` 和 `*` 组成的有限权重表达式会编译一次，比较时不调用 JS 引擎。其他写法可使用 `const`、`let`、普通辅助函数、条件以及 `Math.abs/min/max/round/ceil/floor/trunc/sqrt/pow/hypot`。不能使用日期、随机数、宿主对象或动态构造代码；每次评分的局部状态独立，并且必须返回有限、非负的 **number**，不会把字符串转为数字。
- 磁盘文件不再接受裸 `return`。旧数值脚本可把原表达式直接放进 `function score(distance) { ... }`；仅 C# API 保留旧单 `return` 权重表达式兼容。纯 JSON 规则不需要修改。

## 排序保证

装备只在同槽同家族内、工具只在同组同等级序列内计算相邻顺序。材料在同一配方依赖族内按制作关系排列，制作等级用于区分独立配方，不把同族物品硬拆成多个区间。没有依赖族的普通材料排在已分组材料之后。降序可以改变组内相邻顺序，不会倒置槽位、家族、工具组别或等级。

在一次视觉评分中，有 **10 种或更少**不同特征组合时，精确求解最小相邻总差异；更多组合使用确定性的最近邻近似。这个最优性只针对视觉评分，后续的配方约束和 ID 排列仍可调整结果。脚本引用的字段全部等价时，视觉评分不区分这些物品。整个视觉规则打平时，继续比较后续规则，仍打平则保留输入次序。

其他 Mod 可调用 `InventorySortApi.Sort`，或将参与排序的同一批快照传给 `RuleSorter.CreateComparer(profile, inputOrder)`。在相同的前序规则结果和视觉组内，后来加入的陌生快照排在已排名项之后。无参考序列的 `CreateComparer(profile)` 会跳过视觉阶段。

## 查看分组边框

在 **Sort → 调试 → 分组边框** 中启用并点 **保存更改**。Debug 排序预览和兼容 NEI 的右侧物品目录（含搜索结果）都按当前启用的规则画框，没有启用规则就不画。以「来源模组 → 默认排序」为例，外层区分来源，内层再区分装备槽位、工具性质组、材料组和其余物品组。同槽位内仍按装备家族排序，但不按家族另画边框；工具等级也只影响排序。`Group` 规则框出每件物品命中的第一组（包括脚本、标签条件）或未命中组。

边框只沿当前页上下左右相邻的同组格子描外缘，不跨空格、不改变排序；同一格边最多显示两层，外层粗、内层细。因此 NEI 在搜索或其他排序模式下也能查看规则分组，只是同组物品不保证连成一片。

边框独立于排序模式。要让 NEI 按上述视觉组序排列，设置 `CatalogSort = Rules`，并将视觉规则放在首位。经核对，NEI 0.3.30 在此配置下直接显示排序结果，可以跨来源排列同组物品。若首条改用其他规则，NEI 会将同一来源的物品归在一起，并将液体放在该来源末尾。[设置入口与预览](README.md#查看分组边框)
