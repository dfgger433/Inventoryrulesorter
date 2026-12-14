# 其他 Mod 使用积木图 API

[文档首页](README.md) · [English](../en/GRAPH-API.md)

发布版 **0.1.0** 包含 `InventoryRuleSorter.RuleGraphV1` 及输入源、条件、文本与正则积木。调用方引用发布包的 `InventoryRuleSorter.dll`，并在自己的插件类上声明 `[BepInDependency("casualtiesunknown.inventoryrulesorter", "0.1.0")]`。同号的早期开发包不含此接口。写好积木和连线后，可以把同一张图用作排序规则或自定义标签。该接口供已有 Mod 在内存中构造条件。游戏和磁盘上的新规则使用标准 JavaScript 函数 `matches(item, context)`。

## 示例一：让医疗用品排在前面

下面的代码在调用方自己的列表上应用规则。`If` 的数据输入接待分类的物品，条件输入接 `matches("Category", "medical")`。只有走真分支的物品进入「医疗」组。不同物品打平时保留输入顺序。

```csharp
using System;
using InventoryRuleSorter;
using Block = InventoryRuleSorter.RuleGraphV1.Block;

var graph = new RuleGraphV1();
int items = graph.Add(Block.Input, 16, 24);
int medical = graph.AddPredicate("matches", "Category", "medical", 16, 144);
int branch = graph.Add(Block.If, 240, 72);
int include = graph.Add(Block.Include, 464, 24);
graph.Connect(items, 0, branch, 0);
graph.Connect(medical, 0, branch, 1);
graph.Connect(branch, 0, include, 0);

SortRule rule = graph.BuildRule("医疗", displayName: "急救用品优先");
var profile = new SortProfile(new[] { rule });
var wrench = new ItemInfo("wrench", "扳手", null, true, "tool", null);
var bandage = new ItemInfo("bandage", "绷带", null, true, "medical", null);
var ordered = InventorySortApi.Sort(new[] { wrench, bandage }, profile);
// ordered[0] 是绷带，ordered[1] 是扳手。

DynamicTagCondition condition = graph.BuildCondition();
var tag = new CustomTag("急救用品", Array.Empty<string>(), condition);
var tagged = new SortProfile(Array.Empty<SortRule>(), new[] { tag });
bool acceptsBandage = tagged.HasCustomTag(bandage, "急救用品"); // true
```

`BuildRule(groupName, displayName, descending)` 创建只有一个组的 `SortRule`。如需多个优先级，可将每张图的 `BuildCondition()` 传给 `new RuleGroup(name, condition)`，再按顺序将这些组传给 `new SortRule(groups)`。`BuildScript()` 返回 V1 客户端的程序化表示。持久化新规则时，使用 `DynamicTagCondition.FromJavaScript(source)` 并提供具名 `matches` 函数。旧布局脚本在磁盘加载阶段被跳过。编译得到的规则和条件都是快照，后续对构建器的修改在下一次编译时生效。引用标签、规则或规则组的名称会在创建 `SortProfile` 时绑定。[谓词与脚本格式](DYNAMIC-TAGS.md) · [规则文件格式](RULE-JSON.md)

## 示例二：嵌套模块并优先排除损坏物品

一件物品命中任一 `Include` 且没有命中任何 `Exclude` 时才入组。下面把全部物品送往 `Include`，同时将 `damaged` 标签的检测结果送入「筛除」模块。模块的输出把损坏物品送往 `Exclude`，因此两个终点都收到的物品仍会被排除。

```csharp
using InventoryRuleSorter;
using Block = InventoryRuleSorter.RuleGraphV1.Block;
using Signal = InventoryRuleSorter.RuleGraphV1.Signal;

var graph = new RuleGraphV1();
int source = graph.Add(Block.Input, 12, 10);
int damaged = graph.AddPredicate("tag", "damaged", x: 12, y: 112);
int filter = graph.AddModule("筛除", out var body, 222.5f, 64);
int include = graph.Add(Block.Include, 442, 20);
int exclude = graph.Add(Block.Exclude, 442, 120);

int dataIn = body.AddInlet("物品", Signal.Data, 8, 16);
int testIn = body.AddInlet("要排除？", Signal.Condition, 8, 160);
int pass = body.AddModule("条件直通", out var nested, 190, 160);
int nestedIn = nested.AddInlet("进入", Signal.Condition, 16, 40);
int nestedOut = nested.AddOutlet("离开", Signal.Condition, 208, 40);
nested.Connect(nestedIn, 0, nestedOut, 0);

int branch = body.Add(Block.If, 390, 64);
int rejected = body.AddOutlet("被排除的物品", Signal.Data, 580, 64);
body.Connect(testIn, 0, pass, nestedIn);
body.Connect(pass, nestedOut, branch, 1);
body.Connect(dataIn, 0, branch, 0);
body.Connect(branch, 0, rejected, 0);

graph.Connect(source, 0, include, 0);
graph.Connect(source, 0, filter, dataIn);
graph.Connect(damaged, 0, filter, testIn);
graph.Connect(filter, rejected, exclude, 0);
SortRule rule = graph.BuildRule("可用物品");
```

## 示例三：条件、文本与正则

`AddSource` 创建的输入源默认不带绑定，需要调用 `BindCurrentItem`（全部通过）或 `BindPredicate`（只通过命中判断的物品；例如筛选装有液体的物品可用 `matches("HasLiquid", "true")`）。文本积木的输出是数据，每行一个静态物品 ID；把它接到文本输入（例如正则表达式的文本口）时则保留原文。正则积木的端口从 `0` 开始编号：输入 `0` 接待筛内容，输入 `1` 接正则文本，输入 `2` 是可选范围。

```csharp
using InventoryRuleSorter;
using Block = InventoryRuleSorter.RuleGraphV1.Block;

var graph = new RuleGraphV1();
int metal = graph.AddSource(12, 12);
graph.BindPredicate(metal, "tag", "metal"); // 条件筛选直接绑定在输入上
int pattern = graph.AddText("^ore", 12, 220);
int regex = graph.AddRegex(460, 120);
int include = graph.Add(Block.Include, 700, 120);
graph.Connect(metal, 0, regex, 0);   // 数据输入：按物品字段匹配
graph.Connect(pattern, 0, regex, 1); // 文本输入：正则表达式
graph.Connect(regex, 0, include, 0);
SortRule rule = graph.BuildRule("金属矿");

// 文本直接接到数据口，等价于静态 ID 名单。
var ids = new RuleGraphV1();
int text = ids.AddText("machete\n  knife ");
int terminal = ids.Add(Block.Include);
ids.Connect(text, 0, terminal, 0);
DynamicTagCondition condition = ids.BuildCondition(); // textIds("machete\n  knife ")
```

如果把范围接到正则的输入 `2`，生成的条件是「匹配内容 && 范围数据」。**未接输入 `2` 时不限制范围**，不会默认按物品 ID 过滤。输入 `0` 是文本时，对每一非空原始行（保留空格）应用正则，命中行再作为静态 ID 名单；输入 `0` 是物品数据时，按全部字段匹配。

## 节点和端口

`Connect(from, output, to, input)` 连接同一张图中的两个节点。一个输出可以分给多个输入。向已有连线的输入建立有效连接会替换原连线。端口类型必须兼容，且连接后的图必须无环。节点 ID 仅在返回它的构建器中有意义。模块内部的 `AddInlet` 和 `AddOutlet` 返回值同时也是父图连接模块时使用的端口编号。保存这些返回值即可给接口命名、安排位置并连线。

| 积木 | 输入端口 | 输出端口 |
| --- | --- | --- |
| `Block.Input`（顶层） | 无 | `0` 当前物品数据 |
| `AddSource(...)` / `Block.Source`（顶层） | 无 | `0` 绑定后的物品数据；未绑定时编译报错 |
| `Block.Include` / `Block.Exclude`（顶层） | `0` 数据 | 无 |
| `Block.Condition`（旧版，新建画布不再提供） | `0` 数据 | `0` 同时满足数据输入与绑定判断的物品 |
| `Block.Branch`（旧版，新建画布不再提供） | `0` 数据，`1` 条件（文本/静态组、数据或其他条件） | `0` 满足条件的数据，`1` 数据流内不满足条件的数据 |
| `Block.If`（旧版） | `0` 数据，`1` 条件 | `0` 条件为真时的数据，`1` 条件为假时的数据 |
| `Block.Text` / `AddText(...)` | 无 | `0` 数据：每行一个静态物品 ID；也可接入正则的文本口，保留原文 |
| `Block.Regex` / `AddRegex(...)` | `0` 待筛内容（数据或文本），`1` 正则文本，`2` 可选范围数据 | `0` 匹配内容（数据） |
| `AddPredicate(...)` / `Block.True` / `Block.False` | 无 | `0` 条件 |
| `Block.And` / `Block.Or`（逻辑门） | `0` 条件，`1` 条件 | `0` 条件 |
| `Block.Not`（逻辑门） | `0` 条件 | `0` 条件 |
| `Block.Equal` / `Block.NotEqual`（`===` / `!==`） | `0` 条件，`1` 条件 | `0` 条件 |
| `Block.Conditional`（`? :`） | `0` 测试，`1` 则，`2` 否则 | `0` 条件 |
| `AddInlet(...)`（模块内） | 来自父图 | 模块内 `0`，类型由 `Signal` 指定 |
| `AddOutlet(...)`（模块内） | 模块内 `0`，类型由 `Signal` 指定 | 送往父图 |
| `AddModule(...)` | 该模块各入口节点的 ID | 该模块各出口节点的 ID |

`Signal` 取 `Data`、`Condition` 或 `Text`。数据与条件在分类图里可以互接（都是逐物品的布尔集合）。文本输入只接受 `Text` 信号或文本积木的输出，并保留原文。`AddPredicate(function, first, second, x, y)` 接受固定字符串参数。`hasQuality` 无参数，`tag`、`quality`、`role`、`group`、`rule` 各用一个参数，`matches` 和 `ruleGroup` 各用两个参数。`x`、`y` 为所属画布中的有限浮点数，缺省均为 `0`。

新建的源、条件或分支积木不带绑定。用 `BindCurrentItem(node)` 让输入源通过全部物品，或用 `BindPredicate(node, ...)` 给源、条件、分支选择一个内置判断。只给条件或分支选择判断而不接数据输入时，编译该路径会提示缺少数据。分支的输入 `1` 接条件：文本/静态组、数据或其他积木的条件都可以，真输出是数据流内满足条件的部分，假输出是其补集。

`SetBranchLogic(node, ...)` 为 `Block.Branch` 选择 `BranchLogic.And`（默认）、`Or` 或 `Not`。有绑定判断和条件输入时，`Not` 表示「绑定判断为真且条件输入为假」；只有一个条件时 AND/OR 等价，NOT 取反。逻辑门与输入子集可以直接接到 `Include` 或 `Exclude`，旧版 `Block.If` 和 `Block.Branch` 仍可编译。

请对最外层的构建器调用 `BuildScript()`、`BuildCondition()` 或 `BuildRule()`。没有任何终点时编译为 `return false;`，表示暂不匹配任何物品。放置终点后，至少一个终点需要接入数据，编译器只检查从已连接终点回溯所需的输入。只连接 `Exclude` 时没有物品入组。错误的节点、端口、参数或超限图会在构造、连接或编译时抛出 `ArgumentException` 或其子类。

## 兼容策略

`V1` 是图 API 的主版本。后续更新可添加类型、方法、重载和枚举成员。已发布成员保留其签名、参数名、缺省值、枚举数值和端口语义。需要破坏这些约定的设计使用新的主版本入口（例如 `RuleGraphV2`），让现有 Mod 可以继续使用 `RuleGraphV1`。调用方能直接使用的归档形式是完整脚本字符串，布局注释的内部编码由构建器管理。

程序集标识保持 `InventoryRuleSorter, Version=1.0.0.0, Culture=neutral, PublicKeyToken=null`。插件功能版本和程序集版本分别维护。打包测试在实际出包的 DLL 上检查此标识、图构建器及枚举的已发布签名，以及 `InventorySortApi` 的活动方案属性、读写方案、读取规则文件和目录、两种 `Sort` 重载。行为测试通过实际排序、动态标签匹配和布局重开验证上述示例。仓库中的 `scripts/Test-PublicApi.ps1` 还按 `tests/public-api-v1.txt` 逐项核对从 0.1.0 DLL 提取的公开接口，包括 `GameItemCatalog`、构造器和枚举。
