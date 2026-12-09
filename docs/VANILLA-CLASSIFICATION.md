# 原版物品分类扫描

## 扫描来源

扫描对象是本机 `CasualtiesUnknown_Data/Managed/Assembly-CSharp.dll` 对应的反编译物品表与配方表。程序集 SHA-256：`48C7F2296FC4A659FAAE3B1822884CA5B7FF73D6767EF159E6A6C2BC0B2D38F1`。原版注册了 **300 条**物品定义、**137 个**配方。

此清单描述这份本机程序集中的定义。游戏内实际物品的数量、状态与液体容器内容可能随存档、模组和运行状态变化。

## 可直接使用的静态字段

| 字段 | 本机原版数据 | 物品定义来源 |
| --- | --- | --- |
| `category` | `container`、`custom`、`drug`、`food`、`medical`、`tool`、`trash`、`unobtainable`、`utility`、`water` | `ItemInfo.category` |
| `wearSlotId` | `arms`、`back`、`balaclava`、`bandolier`、`belt`、`blindfold`、`eyes`、`feet`、`hands`、`hat`、`knees`、`mouth`、`neck`、`outertorso`、`thigh`、`thighback`、`torso`、`torsofront`、`wraps` | `ItemInfo.wearSlotId` |
| `desiredWearLimb` | `CrusF`、`DownArmF`、`DownTorso`、`FootF`、`HandF`、`Head`、`ThighB`、`ThighF`、`UpTorso` | `ItemInfo.desiredWearLimb` |
| `tags` | `antiseptic`、`backflip`、`battery`、`belttool`、`bullet`、`cangetwet`、`dressing`、`fruit`、`gun`、`material`、`medicine`、`noautopickup`、`placeable`、`sawianmeat`、`tool`、`water` | `ItemInfo.tags` |
| `wearable` | 42 条定义设为 `true` | `ItemInfo.wearable` |
| `usable` | 142 条定义设为 `true` | `ItemInfo.usable` |
| `usableOnLimb` | 73 条定义设为 `true` | `ItemInfo.usableOnLimb` |
| `onlyHoldInHands` | 14 条定义设为 `true` | `ItemInfo.onlyHoldInHands` |
| `usableWithLMB` | 38 条定义设为 `true` | `ItemInfo.usableWithLMB` |
| `combineable` | 86 条定义设为 `true` | `ItemInfo.combineable` |
| `untradeable` | 58 条定义设为 `true` | `ItemInfo.untradeable` |
| `secret` | 9 条定义设为 `true` | `ItemInfo.secret` |
| 类型 | 243 条 `ItemInfo`、54 条 `LiquidItemInfo`、3 条 `BatteryInfo` | 定义的运行时继承类型 |
| `decayInfo` | `NoDecayWithoutContainerItem`、`NoDecayWhenNotWorn`、`NoDecayWhenStill`、`BatteryDecay` 位标记 | `ItemInfo.decayInfo` |
| `rec` | `Recognition`，本机物品定义为 0–18 | `ItemInfo.rec` |

此外，实际物品实例还提供当前耐久、是否收藏、手工标签，以及物体组件带来的运行时数据。装有子物品的容器不应与空容器混为一类；弹匣余弹、电池电量、液体内容会随游戏运行变化。

## 制作性质：可切割与可捶打

`ItemInfo.qualities` 是原版配方系统使用的明确性质字段，格式为性质 ID 和等级。根据本机物品表提取：

| 性质 | 原版定义物品 | 等级范围 | 说明 |
| --- | --- | --- | --- |
| `cutting` | `makeshiftdiggingtool`、`machete`、`titaniummachete`、`crudecleaver`、`sickle`、`woodsickle`、`claws`、`titaniummultitool`、`flimsyknife` | 5–500 | 提供切割能力 |
| `hammering` | `primitivediggingtool`、`makeshiftdiggingtool`、`shovel`、`woodshovel`、`heavydrill`、`pickaxe`、`titaniumpickaxe`、`sledgehammer`、`wrench`、`makeshiftwrench`、`woodpickaxe`、`wooddiggingtool`、`titaniummachete`、`rake`、`titaniummultitool`、`scraptube`、`stick`、`titaniumrod` | 1–1000 | 提供捶打能力 |
| `rippable` | `trashbag`、`plasticbag`、`foliagebag`、`pouch`、`brokenbag`、`smallpack`、`duffelbag`、`slingbag`、`bigpack`、`legpouch`、`materialpouch`、`dustmask`、`blindfold`、`balaclava`、`holidayhat`、`scarf`、`armwarmers`、`limbwraps`、`tornshirt`、`sneakers`、`tacticalboots`、`hoodie`、`striderpelt`、`fannypack`、`belt`、`traumarig`、`canvas` | 1–4 | 提供可撕碎材料 |
| `dressing` | `bandage`、`analgesicgauze`、`alginate`、`sterilizedbandage`、`plasticbandage` | 1 | 敷料材料 |
| `firestarter` | `firestarter`、`lighter`、`torch` | 3–100 | 提供点火能力 |
| `flammable` | `woodscraps`、`woodcube`、`woodpanel`、`stick`、`charcoal` | 1 | 易燃材料 |
| `heatsource` | `campfire` | 20 | 热源 |
| `nails` | `nails` | 5 | 钉子材料 |
| `foliage` | `musharm`、`spicevineleaf`、`foliage`、`redfoliage`、`dryfoliage` | 1 | 植物材料 |
| `produce` | `geofruit`、`popfruit`、`stonefruitopen`、`banana`、`browncap`、`cactusflesh` | 1 | 农产品 |
| `meat` | `burger`、`pizzaslice`、`bucketofchicken`、`steak`、`pemmican`、`fleshchunk`、`paprikash`、`experimentflesh`、`animalflesh`、`internalorgans`、`blobflesh` | 1 | 肉类 |
| `flour` | `ryeflour` | 1 | 面粉 |

规则 `Quality` 按物品是否具有对应性质 ID 来匹配。制作配方会进一步比较所需等级：`cutting:4` 是等级至少为 4 的切割工具，配方还可能要求 `destroyItem = false` 来表示工具不消耗。因此「有 `cutting` 性质」表示具备该能力；具体某个配方是否接受该工具，还要比较性质等级和该配方的要求。

当前公开元数据 `ItemInfo.CraftingQualities` 保存每个物品的性质 ID 与数值。当前 JSON `Quality` 分组按性质 ID 匹配，后续如果需要区分工具等级，可以增加 `QualityAtLeast` 规则条件。当前扫描不会把容器内子物品展开为分类字段，也不会生成容器内容规则。

## 配方与运行时组件

原版配方分类为 `Materials`、`Tools`、`Medicine`、`Utilities`、`Food`，共 137 个配方。`RecipeItem.quality` 表示所需制作性质，`minimumCondition` 表示最低状态，`destroyItem` 表示输入是否消耗，`specificId` 表示指定物品，`isLiquid` 表示液体输入。

`cutting` 和 `hammering` 的配方输入多数设置 `destroyItem = false`，表示工具只提供制作能力。`rippable`、`dressing`、`flammable`、`foliage`、`meat` 和 `produce` 通常代表被消耗的材料。`nails` 同时存在保留工具和消耗材料的配方。

液体性质来自 `Liquids.Registry` 的 `LiquidType.qualities`。液体容器的实时内容来自 `WaterContainerItem.stack`，因此静态物品排序读取 `ItemInfo.qualities`，液体容器内容需要结合实例状态判断。

其他可用于分类的运行时信息包括 `Container.itemCount`、`Container.tagRestriction`、`BatteryItem.batteryType`、`BatteryItem.preset`、`AmmoScript.itemType`、`AmmoScript.ammoType`、`AmmoScript.rounds`、`AmmoScript.maxRounds`、枪械的 `roundsInMag`、`magCapacity`、`roundInChamber` 和 `LightItem` 组件。当前适配层会把弹药余量、电池电量、液体总量、容量和液体 ID 写入 `ItemInfo`。弹药枪械的余量包含弹匣余量和膛内的一发。容器内普通子物品不展开。

## 已加入的候选规则

候选规则 [0012.json](<../rule-candidates/0012.json>) 使用 `Quality` 和 `Tag` 分组，顺序为同时带工具标签且可切割、可切割、可捶打、可撕碎。规则加载后可以在设置页启用。分组条件使用完整文本并忽略大小写，匹配到第一组即停止。

扫描不会把 `usable`、`wearable`、`rec` 等布尔或数值字段自动塞入 `tags`。这些字段仍保留在游戏适配层，避免丢失语义。当前 JSON 分组面向稳定的文本属性和制作性质。