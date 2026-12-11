# Inventory Rule Sorter

《未知伤亡》的可配置物品排序 Mod。全新安装只启用 **视觉同类相邻（JS）**。先排装备：同槽位内让图标轮廓相似的装备靠在一起。再排工具：按制作性质分组，同组低等级在前。随后是材料和其余物品。各组内打平的物品再由 JavaScript 比较外观与用途。[视觉分组顺序与评分](<docs/VISUAL-SIMILARITY.md>)

打开背包后，点重量与自定义区右边的 **Sort** 可编辑规则。启用的规则按列表从上到下生效，后面的规则只比较前面打平的物品。保存后，其他 Mod 的下一次 API 排序调用会使用新规则。

随包提供来源模组、显示名称、三种物品 ID 排序、静态分组和视觉同类相邻候选，附带的 JavaScript 仅用于视觉排序。

## 安装和试用

依赖 BepInEx 5 和 [CUCoreLib](https://github.com/jimmyking9999999/CUCoreLib)。本地脚本使用 PowerShell 7 和 .NET SDK。项目位于游戏的 `mods` 之外时，给脚本传入 `-GameRoot "<游戏根目录>"`。

```powershell
# 构建测试版、运行测试并安装
pwsh -File ./scripts/Install.ps1 -Build -Configuration Debug

# 运行测试并生成发布包与 SHA-256 校验文件
pwsh -File ./scripts/Release.ps1
```

手动全新安装时，将发布包里的整个 `InventoryRuleSorter` 文件夹放到 `BepInEx/plugins/` 下。手动升级前请备份已有的 `rules/`，保留自己的规则和脚本。单独构建的文件位于 `dist/<配置>/InventoryRuleSorter/`。[构建脚本](<scripts/Build.ps1>) · [安装脚本](<scripts/Install.ps1>)

Debug 版支持按住 **Shift** 点击背包的 **Sort**，查看按当前规则排序的物品。Release 版的 **Sort** 直接打开设置。材质格式见[材质包规范](<docs/MATERIAL-PACK-STRUCTURE.md>)。

### 查看分组边框

分组边框默认关闭。在 **Sort → 调试 → 分组边框** 中启用并点 **保存更改**，即可在 Debug 排序预览和兼容的 NotEnoughItems（NEI）右侧物品目录查看当前启用规则划出的范围。比如启用「来源模组 → 视觉同类相邻」时，先框同一来源，再框其中的装备槽位或工具组。相邻同组格子只描外缘；关闭所有规则则没有边框。

要让 NEI 采用已保存的规则，将其目录排序设置为 `CatalogSort = Rules`。在已核对的 NEI 0.3.30 中，视觉规则位于首位时，目录直接使用规则排出的顺序，来自不同模组的同槽位装备也能相邻。以来源模组规则开头时，NEI 会将同一来源的物品排在一起，并把液体放在该来源末尾。其他目录排序模式也能显示分组边框。

## 在背包里自定义标签和规则

**Sort → 自定义标签** 内置「材料」「工具」「装备」。默认视觉规则通过 `context.group()` 读取这三个标签。可在 **静态物品 ID** 或 **JavaScript** 中编辑标签，再点 **保存更改** 应用到排序。[标签判定与脚本示例](<docs/DYNAMIC-TAGS.md>)

以默认方案为例，在 **自定义规则** 页点 **+ 新建规则**，输入「工具与材料优先」，在右侧 **自定义** 中先选「工具」，再选「材料」。点 **排序阶段…** 可查看规则优先级。新规则位于首位，保存后会先按工具、材料、其余物品分组，再在各组内应用视觉规则。

已启用、使用 `matches(item, context)` 的自定义 JS 分组继续参与排序。已有的单组 JS 规则可在 **自定义规则** 页修改，新增 JS 分组请编辑规则 JSON。[自定义分组写法](<docs/RULE-JSON.md#按自定义分组排序>)

## 手动编辑规则文件

可在 JSON 中按物品字段排序，或用 `Group` 自定义物品分组。[规则 JSON 规范](<docs/RULE-JSON.md>) · [JSON Schema](<docs/inventory-rule.schema.json>)

`rules/` 下每个 JSON 对应一条规则。规则列表显示文件内的 `name`，缺省或留空时显示去掉 `.json` 的完整文件名。游戏启动时按文件名排序。要让医疗类别优先于全新安装的视觉规则，可把下面的例子另存为 `0000-medical.json`，排在 `0001.json` 之前。空目录表示不用任何规则。手动修改后重启游戏读取。

```json
{
  "name": "医疗用品优先",
  "kind": "Category",
  "descending": false,
  "orderedValues": ["medical", "custom", "tool"]
}
```

`name` 可自由命名。`kind` 决定比较方式，使用 [RuleKind](<src/InventoryRuleSorter/Core/SortProfile.cs#L9>) 中的名称。`descending` 控制升序或降序。`orderedValues` 可省略，用于指定文本值的优先顺序。「来源模组」规则在升序和降序下都将原版列为第一个来源，其他模组可用 CUCoreLib 提供的来源 ID 指定优先顺序。

通过[安装脚本](<scripts/Install.ps1>)从 **0.7.0 或更新版本**升级时，已有规则及其优先级不动；例如自行启用的「来源模组 → 视觉同类相邻」仍按这个次序。安装器按脚本内容识别原版：无论启用脚本或候选脚本是具名还是编号保存，未改的旧评分脚本会就地更新，玩家改过的脚本会保留。已有的空规则目录仍表示关闭排序。

从 **0.6.0 或更早版本**升级时，完整未改的旧出厂方案、只剩旧出厂 ID 规则的方案，会换成视觉规则。若只在旧出厂项之外启用了一条视觉规则，则只保留这条视觉规则及其自定义权重。含其他自定义规则的混合方案只清理原装 ID 排序项，不打乱其余规则的次序。

启动时从 `rules/` 读取启用的规则，旧版已启用的 JSON 规则仍可加载。打开 **Sort → 规则优先级 → + 添加规则** 可选择 `rule-candidates/` 中的候选，这个目录中的自定义 JSON 也遵循上述候选范围。修改启动规则后重启游戏，修改候选规则后重新打开设置页。设置页保存时按优先级重写启动规则文件，并把上一组文件放到同级的 `rules.bak/`。[启动规则](<rules/>) · [候选规则](<rule-candidates/>)

已有方案可在 **+ 添加规则** 中选择 **视觉同类相邻（JS）**，调整优先级后点 **保存更改**。要调整组内权重，编辑启用规则的 `scriptFile` 所指向的脚本。[默认评分脚本](<rules/scripts/visual-similarity.js>) · [启用步骤与算法说明](<docs/VISUAL-SIMILARITY.md>)

## 给其他 Mod 的接口

其他 Mod 可用 `DynamicTagCondition.FromJavaScript(source)` 将具名 `matches` 函数编译为分组条件。已有 Mod 仍可在内存中调用 `RuleGraphV1` 构造规则，排序由 `InventorySortApi` 执行。[JavaScript 规则](<docs/DYNAMIC-TAGS.md>) · [V1 API 兼容说明](<docs/GRAPH-API.md>)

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

`LoadRuleFile` 读取单个 JSON。`LoadRuleDirectory` 按文件名加载指定目录的规则。两者只读取文件，调用方可将结果用于自己的排序。`GameItemCatalog.TryGetItem` 可按 ID 查定义，`Describe` 可读取游戏内实例的当前耐久。`SetCurrentProfile` 更新本次进程的共享规则。背包设置页负责将玩家配置写到磁盘。排序返回新列表并保留平局项的输入顺序。

## 原版分类参考

扫描结果、可切割/可捶打物品、制作性质和运行时组件见[原版分类扫描](<docs/VANILLA-CLASSIFICATION.md>)。

## 规则移植

本项目参考本地 InventoryBogoSorter 的优先级序列、反转和稳定比较机制。名称、ID、来源、耐久和数量分别有对应规则。类别和装备位置使用游戏自带的 `category`、`wearSlotId`。来源取自 CUCoreLib 的物品归属和 BepInEx 的显示名，并留出稳定来源 ID 供跨语言配置。缺少的元数据按规则的缺失值处理。Minecraft 特有的矿辞和 NBT 无对应游戏数据。数量适用于调用方提供的堆栈或分组元数据。
