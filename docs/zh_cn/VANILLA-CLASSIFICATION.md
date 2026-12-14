# 原版物品分类扫描

[文档首页](README.md) · [English](../en/VANILLA-CLASSIFICATION.md)

## 扫描来源

扫描对象是本机 `CasualtiesUnknown_Data/Managed/Assembly-CSharp.dll` 对应的反编译物品表与配方表。程序集 SHA-256：`48C7F2296FC4A659FAAE3B1822884CA5B7FF73D6767EF159E6A6C2BC0B2D38F1`。原版注册了 **300 条**物品定义、**137 个**配方。

此清单描述这份本机程序集中的定义。游戏内实际物品的数量、状态与液体容器内容可能随存档、模组和运行状态变化。

## 原版物品定义的静态字段

下表中的 `ItemInfo` 是游戏的物品定义类型。扫描到的字段并不都是排序器 `ItemInfo` 的公开属性或 JSON 分组条件。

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

规则 `Quality` 按物品是否具有对应性质 ID 来匹配。制作配方还会比较数值：`cutting:4` 要求输入提供至少 4 级切割性质。具有切割能力不等于属于默认视觉工具组，也不说明使用后是否消耗。

公开元数据 `ItemInfo.CraftingQualities` 保存每个物品的性质 ID 与数值。JSON `Quality` 分组按性质 ID 匹配。需要区分等级时，自写 JavaScript 分组可以用 `item.qualities.cutting >= 4` 判断切割等级。当前扫描不会把容器内子物品展开为分类字段，也不会生成容器内容规则。

## 配方与运行时组件

原版配方分类为 `Materials`、`Tools`、`Medicine`、`Utilities`、`Food`，共 137 个配方。`RecipeItem.quality` 表示所需制作性质，`minimumCondition` 表示最低状态，`destroyItem` 表示输入是否消耗，`specificId` 表示指定物品，`isLiquid` 表示液体输入。

`cutting` 和 `hammering` 的配方输入多用 `destroyItem = false`，即不直接销毁输入，不代表没有消耗：固体性质输入仍会扣耐久，耗尽后物品可能消失。例如铁钉（`nails=5`）制作材料包时扣 20%，帆布（`rippable=1`）撕绷带时扣 100%。这两者和能捶打的木棍都有 `material` 标签，不会仅因配方保留该输入而进入默认视觉工具组。

在本次扫描的 300 个原版定义中，27 个有 `tool` 类别或标签且不带 `material` 标签。默认规则优先判断装备，并明确排除原版迷你血肉重塑仪（`minifleshrebuilder`），将其归入[原版用途组](VANILLA-GROUPS.md)中的「急救与复苏器械」。

脆弱小刀（`flimsyknife`）类别虽是 `custom`，但带 `tool` 标签，与粗制菜刀（`crudecleaver`）同属切割工具；切割等级 8 先于 40。反例是营火（`campfire`）：它有 `heatsource=20`，能在配方中提供热量，但没有 `tool` 类别或标签，不是默认视觉工具。[默认分组与等级顺序](VISUAL-SIMILARITY.md#分组顺序)

液体性质来自 `Liquids.Registry` 的 `LiquidType.qualities`。液体容器的实时内容来自 `WaterContainerItem.stack`。物品本身的制作性质取自 `ItemInfo.qualities`；排序器另用 `ItemInfo.LiquidContents` 记录当前液体的 ID 和数量，用 `ItemInfo.LiquidQualities` 记录其中体积大于零的液体所提供的性质 ID。

其他可用于分类的运行时信息包括 `Container.itemCount`、`Container.tagRestriction`、`BatteryItem.batteryType`、`BatteryItem.preset`、`AmmoScript.itemType`、`AmmoScript.ammoType`、`AmmoScript.rounds`、`AmmoScript.maxRounds`、枪械的 `roundsInMag`、`magCapacity`、`roundInChamber` 和 `LightItem` 组件。当前适配层会把弹药余量、电池电量、液体总量、容量和液体 ID 写入 `ItemInfo`。弹药枪械的余量包含弹匣余量和膛内的一发。容器内普通子物品不展开。

## 按制作性质分组

可用自定义 `Group` 规则的 `Quality` 条件匹配可切割、可捶打、可撕碎的物品。每件物品进入第一个命中的组。[分组规则 JSON](RULE-JSON.md#按自定义分组排序) · [视觉分组顺序](VISUAL-SIMILARITY.md#分组顺序)

扫描不会把 `usable`、`wearable`、`rec` 等布尔或数值字段自动转成 `tags`。游戏保留这些字段的原始含义，排序器单独公开了 `ItemInfo.Wearable`。除文本属性和制作性质外，JSON 分组还可匹配弹药、电池和液体的运行时字段，详见 [JSON Schema](../inventory-rule.schema.json)。
