# Inventory Rule Sorter

《未知伤亡》的可配置物品排序 Mod。打开背包后，点重量与自定义区右边的 **Sort** 可编辑规则。启用的规则按列表从上到下生效，后面的规则只比较前面打平的物品。「来源模组」规则将原版固定为第一个来源，升序和降序都适用。保存后，其他 Mod 的下一次 API 调用会使用新规则。

## 安装和试用

依赖 BepInEx 5 和 [CUCoreLib](https://github.com/jimmyking9999999/CUCoreLib)。本地脚本使用 PowerShell 7 和 .NET SDK。项目位于游戏的 `mods` 之外时，给脚本传入 `-GameRoot "<游戏根目录>"`。

```powershell
# 构建测试版、运行测试并安装
pwsh -File ./scripts/Install.ps1 -Build -Configuration Debug

# 运行测试并生成发布包与 SHA-256 校验文件
pwsh -File ./scripts/Release.ps1
```

也可单独运行 [构建脚本](<scripts/Build.ps1>) 生成 `dist/<配置>/InventoryRuleSorter/`。[安装脚本](<scripts/Install.ps1>) 会保留已有的 `rules/`，包括空目录，并补充缺少的候选文件。手动安装时，将发布包里的整个 `InventoryRuleSorter` 文件夹放到 `BepInEx/plugins/` 下。

Debug 版支持按住 **Shift** 点击背包的 **Sort**，查看按当前规则排序的物品。Release 版的 **Sort** 直接打开设置。材质格式见[材质包规范](<docs/MATERIAL-PACK-STRUCTURE.md>)。

可按以下步骤验收。

1. 打开普通背包。确认未加载 NotEnoughItems 时使用重量区右侧第一个空位。加载 NotEnoughItems 后确认按钮跳过其覆盖区域。
2. 左键进设置。移动某条规则的优先级，调整类别或槽位顺序并保存。关闭重开或重启游戏，确认配置保留。
3. Debug 版按住 **Shift** 点击 **Sort** 打开目录，确认顺序随保存的规则变化，并确认「来源模组」规则比较的第一个来源始终是原版。Release 版的 **Sort** 直接打开设置。

## 在背包里自定义标签和规则

1. 打开背包的 **Sort → 自定义标签**，新建「工具」。在物品 ID 输入框中逐行填写 `machete`、`titaniummachete` 等 ID，或直接粘贴多行文本。也可以预先填入尚未加载的 Mod 物品 ID。
2. 切到 **自定义规则**，新建「工具与材料优先」。先选自定义标签「工具」，再选物品自带的 `material` 标签。按升序排列时，砍刀在第一组，其他带 `material` 的物品在第二组，其余物品随后。
3. 点 **排序阶段…**，在 **规则优先级** 中查看这条规则的位置。要让组内相同 ID 的物品相邻，可通过 **添加规则** 选「按物品 ID 聚拢」，用上下箭头将它移到分类规则的下一行。点 **保存更改** 后生效，点 **取消** 可放弃本次编辑。[聚拢和耐久排序示例](<docs/RULE-JSON.md#按物品-id-聚拢>)

自定义标签也可以用 JavaScript 自动识别工具、材料或其他分组。先识别手工列出的物品，再计算脚本。在 **自定义规则 → JavaScript** 和 **自定义标签 → JavaScript** 中，可点 **图形编程** 拖动积木、连接输入输出并编辑模块内部画布。新建积木默认不带数据；展开卡片后可绑定全部物品、流体、全部物品+流体，或在文本/正则积木中填写内容。自定义标签与动态脚本分别保存为 `rules/tags/` 和 `rules/scripts/` 下的独立文件；随包还提供默认动态分组「动态工具」。预览生成的 JavaScript 后，点 **应用到草稿 → 保存更改**。[JavaScript 写法与示例](<docs/DYNAMIC-TAGS.md>)

## 手动编辑规则文件

可在 JSON 中按物品字段排序，或用 `Group` 自定义物品分组。[规则 JSON 规范](<docs/RULE-JSON.md>) · [JSON Schema](<docs/inventory-rule.schema.json>)

每个 JSON 对应一条规则，例如 `0001.json`。规则列表显示文件内的 `name`，缺省或留空时显示去掉 `.json` 的完整文件名。游戏启动时按文件名排序，数字前缀越小，规则优先级越高。添加或移除 JSON 可以启用或移除规则。空目录表示不用任何规则。手动修改后重启游戏读取。

```json
{
  "name": "医疗用品优先",
  "kind": "Category",
  "descending": false,
  "orderedValues": ["medical", "custom", "tool"]
}
```

`name` 可自由命名。`kind` 决定比较方式，使用 [RuleKind](<src/InventoryRuleSorter/Core/SortProfile.cs#L9>) 中的名称。`descending` 控制升序或降序。`orderedValues` 可省略，用于指定文本值的优先顺序。来源模组的值可以使用 CUCoreLib 提供的来源 ID。

发布包在 DLL 同级提供两个规则目录。插件启动时读取 `rules/` 中的五条启动规则。打开设置页时，插件读取 `rule-candidates/`，在 **添加规则** 中显示尚未启用的规则。候选目录包含 5 条启动规则的副本、重量、价值、耐久状态、堆叠数量、注册顺序，以及按物品属性和制作性质分组的候选规则。[启动规则](<rules/>) · [候选规则](<rule-candidates/>)

两处目录都可以放入自定义 JSON。修改启动规则后重启游戏。修改候选规则后重新打开设置页。启动规则目录缺失或为空时，物品保持原顺序。设置页保存时按优先级重写启动规则文件，并把上一组文件放到同级的 `rules.bak/`。

要按容器里的液体排列，打开 **Sort → 添加规则 → 液体内容排序（同性质优先）**，把这条规则放在希望它优先于的规则上方后保存。清水、碳酸水等同性质液体会先归为一组，组内再按液体 ID 排列。[规则说明](<docs/RULE-JSON.md#液体内容排序>)

## 给其他 Mod 的接口

从 0.2.0 起，`RuleGraphV1` 支持其他 Mod 创建积木、连线、声明模块端口，并导出可在设置页继续编辑的脚本或排序规则；0.3.0 起增加输入源、条件、文本与正则积木。既有调用方可继续使用 `InventorySortApi`。[积木 API、兼容约定和完整示例](<docs/GRAPH-API.md>)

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

本项目参考本地 InventoryBogoSorter 的优先级序列、反转和稳定比较机制。名称、ID、来源、耐久和数量分别有对应规则。类别和装备位置使用游戏自带的 `category`、`wearSlotId`。随包规则包含 `medical`、`custom`、`hat`、`outertorso` 等。来源取自 CUCoreLib 的物品归属和 BepInEx 的显示名，并留出稳定来源 ID 供跨语言配置。缺少的元数据按规则的缺失值处理。Minecraft 特有的矿辞和 NBT 无对应游戏数据。数量适用于调用方提供的堆栈或分组元数据。
