# Vanilla item classification scan

[Guide](README.md) · [简体中文](../zh_cn/VANILLA-CLASSIFICATION.md)

## Scan source

The scan covers the decompiled item and recipe tables from a local copy of `CasualtiesUnknown_Data/Managed/Assembly-CSharp.dll`. Assembly SHA-256: `48C7F2296FC4A659FAAE3B1822884CA5B7FF73D6767EF159E6A6C2BC0B2D38F1`. The base game registered **300 item definitions** and **137 recipes**.

This list describes the definitions in that assembly. Actual item counts, condition and liquid contents can vary with the save, installed mods and current game state.

## Static fields in vanilla item definitions

In this table, `ItemInfo` is the game's item definition type. Not every field in the scan is a public property of the sorter's `ItemInfo` or a JSON group condition.

| Field | Values in the scanned game | Source |
| --- | --- | --- |
| `category` | `container`, `custom`, `drug`, `food`, `medical`, `tool`, `trash`, `unobtainable`, `utility`, `water` | `ItemInfo.category` |
| `wearSlotId` | `arms`, `back`, `balaclava`, `bandolier`, `belt`, `blindfold`, `eyes`, `feet`, `hands`, `hat`, `knees`, `mouth`, `neck`, `outertorso`, `thigh`, `thighback`, `torso`, `torsofront`, `wraps` | `ItemInfo.wearSlotId` |
| `desiredWearLimb` | `CrusF`, `DownArmF`, `DownTorso`, `FootF`, `HandF`, `Head`, `ThighB`, `ThighF`, `UpTorso` | `ItemInfo.desiredWearLimb` |
| `tags` | `antiseptic`, `backflip`, `battery`, `belttool`, `bullet`, `cangetwet`, `dressing`, `fruit`, `gun`, `material`, `medicine`, `noautopickup`, `placeable`, `sawianmeat`, `tool`, `water` | `ItemInfo.tags` |
| `wearable` | `true` for 42 definitions | `ItemInfo.wearable` |
| `usable` | `true` for 142 definitions | `ItemInfo.usable` |
| `usableOnLimb` | `true` for 73 definitions | `ItemInfo.usableOnLimb` |
| `onlyHoldInHands` | `true` for 14 definitions | `ItemInfo.onlyHoldInHands` |
| `usableWithLMB` | `true` for 38 definitions | `ItemInfo.usableWithLMB` |
| `combineable` | `true` for 86 definitions | `ItemInfo.combineable` |
| `untradeable` | `true` for 58 definitions | `ItemInfo.untradeable` |
| `secret` | `true` for 9 definitions | `ItemInfo.secret` |
| Type | 243 `ItemInfo`, 54 `LiquidItemInfo`, 3 `BatteryInfo` | Runtime type of each definition |
| `decayInfo` | Bit flags: `NoDecayWithoutContainerItem`, `NoDecayWhenNotWorn`, `NoDecayWhenStill`, `BatteryDecay` | `ItemInfo.decayInfo` |
| `rec` | `Recognition` values from 0–18 in this scan | `ItemInfo.rec` |

Individual items also have current durability, favorite status, manually assigned tags and runtime data from their components. A container with items inside should be distinguished from an empty one. Ammunition counts, battery charge and liquid contents change during play.

## Crafting qualities: cutting, hammering and more

The vanilla recipe system reads `ItemInfo.qualities` as pairs of quality IDs and levels. The following values come from the scanned item table.

| Quality | Vanilla item IDs | Level range | Use |
| --- | --- | --- | --- |
| `cutting` | `makeshiftdiggingtool`, `machete`, `titaniummachete`, `crudecleaver`, `sickle`, `woodsickle`, `claws`, `titaniummultitool`, `flimsyknife` | 5–500 | Cutting capability |
| `hammering` | `primitivediggingtool`, `makeshiftdiggingtool`, `shovel`, `woodshovel`, `heavydrill`, `pickaxe`, `titaniumpickaxe`, `sledgehammer`, `wrench`, `makeshiftwrench`, `woodpickaxe`, `wooddiggingtool`, `titaniummachete`, `rake`, `titaniummultitool`, `scraptube`, `stick`, `titaniumrod` | 1–1000 | Hammering capability |
| `rippable` | `trashbag`, `plasticbag`, `foliagebag`, `pouch`, `brokenbag`, `smallpack`, `duffelbag`, `slingbag`, `bigpack`, `legpouch`, `materialpouch`, `dustmask`, `blindfold`, `balaclava`, `holidayhat`, `scarf`, `armwarmers`, `limbwraps`, `tornshirt`, `sneakers`, `tacticalboots`, `hoodie`, `striderpelt`, `fannypack`, `belt`, `traumarig`, `canvas` | 1–4 | Material that can be torn up |
| `dressing` | `bandage`, `analgesicgauze`, `alginate`, `sterilizedbandage`, `plasticbandage` | 1 | Dressing material |
| `firestarter` | `firestarter`, `lighter`, `torch` | 3–100 | Fire-starting capability |
| `flammable` | `woodscraps`, `woodcube`, `woodpanel`, `stick`, `charcoal` | 1 | Flammable material |
| `heatsource` | `campfire` | 20 | Heat source |
| `nails` | `nails` | 5 | Nails |
| `foliage` | `musharm`, `spicevineleaf`, `foliage`, `redfoliage`, `dryfoliage` | 1 | Plant material |
| `produce` | `geofruit`, `popfruit`, `stonefruitopen`, `banana`, `browncap`, `cactusflesh` | 1 | Produce |
| `meat` | `burger`, `pizzaslice`, `bucketofchicken`, `steak`, `pemmican`, `fleshchunk`, `paprikash`, `experimentflesh`, `animalflesh`, `internalorgans`, `blobflesh` | 1 | Meat |
| `flour` | `ryeflour` | 1 | Flour |

The `Quality` condition matches the presence of a quality ID. Recipes also check its level: `cutting:4` requires an input with a cutting level of at least 4. The cutting quality alone tells you neither whether the default visual rule treats an item as a tool nor whether crafting consumes it.

The sorter's public `ItemInfo.CraftingQualities` maps quality IDs to levels for each item. JSON groups match `Quality` by ID. To check a level, use a JavaScript group with a condition such as `item.qualities.cutting >= 4`. The scan does not turn items inside containers into classification fields or generate rules for container contents.

## Recipes and runtime components

The 137 vanilla recipes fall into five categories: `Materials`, `Tools`, `Medicine`, `Utilities` and `Food`. `RecipeItem.quality` specifies the required crafting quality, `minimumCondition` the minimum condition, `destroyItem` whether to destroy the input, `specificId` a required item ID and `isLiquid` whether the input is a liquid.

Most `cutting` and `hammering` inputs use `destroyItem = false`. This prevents immediate destruction, but solid inputs that supply a quality can still lose durability and disappear when it runs out. Crafting a material pouch costs nails (`nails=5`) 20% durability. Tearing canvas (`rippable=1`) into bandages costs 100%. Both have the `material` tag, as does the stick that supplies hammering. A recipe retaining an input does not by itself put that input in the default visual tool group.

Of the 300 vanilla definitions, 27 have the `tool` category or tag without the `material` tag. The default rule checks equipment first and explicitly excludes the vanilla mini flesh rebuilder (`minifleshrebuilder`) from tools. It belongs to the first aid and resuscitation group in the [vanilla purpose list](VANILLA-GROUPS.md).

The flimsy knife (`flimsyknife`) has the `custom` category but carries the `tool` tag. It shares the cutting tools group with the crude cleaver (`crudecleaver`), with cutting level 8 before 40. In contrast, the campfire (`campfire`) supplies heat for recipes through `heatsource=20` but has neither the `tool` category nor the tag. The default visual rule does not classify it as a tool. See [default groups and level order](VISUAL-SIMILARITY.md#group-order).

In `Liquids.Registry`, `LiquidType.qualities` lists the qualities of each liquid. `WaterContainerItem.stack` provides the current contents of a liquid container. The item's own crafting qualities come from `ItemInfo.qualities`. The sorter separately records current liquid IDs and amounts in `ItemInfo.LiquidContents`, and the quality IDs of liquids with positive volume in `ItemInfo.LiquidQualities`.

Other runtime data available for classification includes `Container.itemCount`, `Container.tagRestriction`, `BatteryItem.batteryType`, `BatteryItem.preset`, `AmmoScript.itemType`, `AmmoScript.ammoType`, `AmmoScript.rounds`, `AmmoScript.maxRounds`, the game fields `roundsInMag`, `magCapacity` and `roundInChamber`, and the `LightItem` component. The game adapter writes ammunition counts, battery charge, total liquid volume, capacity and liquid IDs to `ItemInfo`. For in-game firearms, the ammunition count includes the magazine count and any chambered round. The adapter does not expand ordinary items inside containers.

## Grouping by crafting quality

In a custom `Group` rule, use the `Quality` condition to match items that supply cutting or hammering, or materials that can be torn up. Each item goes into the first matching group. See [JSON group rules](RULE-JSON.md) and [visual group order](VISUAL-SIMILARITY.md#group-order).

The scan does not convert Boolean or numeric fields such as `usable`, `wearable` or `rec` into `tags`. The game keeps their original meanings, and the sorter exposes `ItemInfo.Wearable` separately. Besides text attributes and crafting qualities, JSON groups can match runtime ammunition, battery and liquid fields. See the [JSON schema](../inventory-rule.schema.json).
