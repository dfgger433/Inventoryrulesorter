# Inventory Rule Sorter

《未知伤亡》的可配置物品排序 Mod。打开背包后，点重量与自定义区右边的 **Sort** 可编辑规则。启用的规则按列表从上到下生效，后面的规则只比较前面打平的物品。「来源模组」规则将原版固定为第一个来源，升序和降序都适用。保存后，其他 Mod 的下一次 API 调用会使用新规则。

## 安装和试用

依赖本机游戏目录中的 BepInEx 5 和 [CUCoreLib](https://github.com/jimmyking9999999/CUCoreLib)。使用 .NET SDK 构建。如项目没有放在游戏的 `mods` 下，传入 `-p:GameRoot="<游戏根目录>"`。也可用 `-p:CUCoreLibPath="<DLL 路径>"` 指定 CUCoreLib 文件。

```powershell
dotnet build -c Debug
dotnet build -c Release
```

把所需构建输出里 `InventoryRuleSorter.dll` 和随附的 `resourcepacks` 目录一并复制到游戏的 `BepInEx/plugins/InventoryRuleSorter/`，重启后生效。默认 Debug 含测试终端，在背包按住 **Shift** 并点击 **Sort** 即可打开，查看原版与 CCL 注册物品按当前配置排列的顺序。默认 Release 在编译时排除终端及快捷入口。规则逐条保存在插件 DLL 同级的 `rules/` 目录。材质路径和裁切格式见[材质包规范](<assets/MATERIAL-PACK-STRUCTURE.md>)。

可按以下步骤验收。

1. 打开普通背包。确认未加载 NotEnoughItems 时使用重量区右侧第一个空位。加载 NotEnoughItems 后确认按钮跳过其覆盖区域。
2. 左键进设置。移动某条规则的优先级，调整类别或槽位顺序并保存。关闭重开或重启游戏，确认配置保留。
3. Debug 版按住 **Shift** 点击 **Sort** 打开目录，确认顺序随保存的规则变化，并确认「来源模组」规则比较的第一个来源始终是原版。Release 版的 **Sort** 直接打开设置。

## 手动编辑规则文件

每个 JSON 对应一条规则，例如 `0001.json`。规则列表显示文件内的 `name`，缺省或留空时显示去掉 `.json` 的完整文件名。游戏启动时按文件名排序，数字前缀越小，规则优先级越高。添加或移除 JSON 可以启用或移除规则。空目录表示不用任何规则。手动修改后重启游戏读取。

```json
{
  "name": "医疗用品优先",
  "kind": "Category",
  "descending": false,
  "orderedValues": ["medical", "custom", "tool"]
}
```

`name` 可自由命名。`kind` 决定比较方式，使用 [RuleKind](<src/Core/SortProfile.cs#L9>) 中的名称。`descending` 控制升序或降序。`orderedValues` 可省略，用于指定文本值的优先顺序。来源模组的值可以使用 CUCoreLib 提供的来源 ID。

设置页保存时按当前优先级重写文件，并把上一组保存在同级的 `rules.bak/`。首次启动会在 `rules/` 中生成当前规则。已有旧版单文件配置时，首次启动会迁移其中的规则并保留旧文件。

## 给其他 Mod 的接口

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
```

`GameItemCatalog.TryGetItem` 可按 ID 查定义，`Describe` 可读取游戏内实例的当前耐久。`SetCurrentProfile` 更新本次进程的共享规则。背包设置页负责将玩家配置写到磁盘。排序返回新列表并保留平局项的输入顺序。

## 规则移植

本项目参考本地 InventoryBogoSorter 的优先级序列、反转和稳定比较机制。名称、ID、来源、耐久和数量分别有对应规则。类别和装备位置使用游戏自带的 `category`、`wearSlotId`。内置值包含 `medical`、`custom`、`hat`、`outertorso` 等。来源取自 CUCoreLib 的物品归属和 BepInEx 的显示名，并留出稳定来源 ID 供跨语言配置。缺少的元数据按规则的缺失值处理。Minecraft 特有的矿辞和 NBT 无对应游戏数据。数量适用于调用方提供的堆栈或分组元数据。
