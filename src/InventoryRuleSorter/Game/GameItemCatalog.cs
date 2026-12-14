using System;
using System.Collections.Generic;
using System.Linq;
using BepInEx.Bootstrap;
using CUCoreLib.Data;
using CUCoreLib.Registries;
using HarmonyLib;
using UnityEngine;

namespace InventoryRuleSorter;

/// <summary>Projects the Casualties: Unknown item registry and live instances into portable sort metadata.</summary>
/// <remarks>Call on the Unity main thread after the game has loaded the item registry.</remarks>
public static class GameItemCatalog
{
    /// <summary>Stable source ID used for the base game.</summary>
    public const string VanillaModId = "casualties-unknown";

    /// <summary>Stable source ID used when no registered owner is available.</summary>
    public const string UnknownModId = "unknown";

    private static Dictionary<string, int>? vanillaOrder;
    private static (List<Recipe>? Source, int Count, RecipeRoleIndex? Index) recipeRoles;

    /// <summary>Gets a fresh snapshot of all item definitions known to the game and CUCoreLib.</summary>
    /// <returns>One metadata record per registered item ID, including secret or unobtainable definitions.</returns>
    public static IReadOnlyList<ItemInfo> GetItems()
    {
        var registered = new HashSet<string>(ItemRegistry.GetRegisteredItemIds(), StringComparer.OrdinalIgnoreCase);
        var ids = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var result = new List<ItemInfo>();
        if (Item.GlobalItems is { } items)
        {
            foreach (var pair in items)
            {
                if (pair.Value != null && ids.Add(pair.Key))
                    result.Add(Describe(pair.Key, pair.Value, registered.Contains(pair.Key), result.Count));
            }
        }
        foreach (string id in registered)
        {
            if (ids.Add(id) && ItemRegistry.TryGetCustomInfo(id, out var info))
                result.Add(Describe(id, info, true, result.Count));
        }
        return result.AsReadOnly();
    }

    /// <summary>Looks up the metadata for a game item ID.</summary>
    /// <param name="id">Native or CUCoreLib item ID.</param>
    /// <param name="item">The resolved definition, if available.</param>
    /// <returns>Whether a definition was found.</returns>
    public static bool TryGetItem(string id, out ItemInfo? item)
    {
        item = null;
        if (string.IsNullOrWhiteSpace(id)) return false;
        if (Item.GlobalItems != null && Item.GlobalItems.TryGetValue(id, out var native) && native != null)
        {
            item = Describe(id, native, ItemRegistry.TryGetCustomInfo(id, out _));
            return true;
        }
        if (!ItemRegistry.TryGetCustomInfo(id, out var custom)) return false;
        item = Describe(id, custom, true);
        return true;
    }

    /// <summary>Creates metadata for a live inventory item, including current condition.</summary>
    /// <param name="item">A live Unity item instance.</param>
    /// <returns>Metadata suitable for passing to the sort API.</returns>
    public static ItemInfo Describe(Item item)
    {
        if (!item) throw new ArgumentNullException(nameof(item));
        string id = item.id ?? string.Empty;
        global::ItemInfo? info = null;
        Item.GlobalItems?.TryGetValue(id, out info);
        bool registered = ItemRegistry.TryGetCustomInfo(id, out var custom);
        var snapshot = Describe(id, info ?? custom, registered, condition: item.condition, live: item);
        var ammo = item.GetComponent<AmmoScript>();
        var gun = item.GetComponent<GunScript>();
        var battery = item.GetComponent<BatteryItem>();
        var liquid = item.GetComponent<WaterContainerItem>();
        var container = item.GetComponent<Container>();
        snapshot = snapshot.WithContainerInfo(container, container ? container.maxWeight : null,
            liquid, liquid ? liquid.Capacity : null);
        if (!ammo && !gun && !battery && !liquid && (info ?? custom) is not BatteryInfo) return snapshot;

        bool hasGunFeed = gun && (gun.feedType == GunScript.FeedType.Direct || gun.hasMag);
        int? ammoRounds = gun ? (hasGunFeed ? gun.roundsInMag : 0) + (gun.roundInChamber == GunScript.RoundInChamber.Round ? 1 : 0)
            : ammo ? (ammo.itemType == AmmoScript.AmmoItemType.Round ? 1 : ammo.rounds) : null;
        int? ammoMaxRounds = gun ? (hasGunFeed ? gun.magCapacity : 0) + 1
            : ammo ? (ammo.itemType == AmmoScript.AmmoItemType.Round ? 1 : ammo.maxRounds) : null;
        string? ammoType = gun ? gun.ammoType.ToString() : ammo ? ammo.ammoType.ToString() : null;
        var batteryDefinition = (info ?? custom) as BatteryInfo;
        var state = snapshot.WithRuntimeState(
            ammoRounds: ammoRounds,
            ammoMaxRounds: ammoMaxRounds,
            ammoType: ammoType,
            batteryCharge: battery ? (battery.hasBattery ? item.condition * battery.maxCharge : 0)
                : batteryDefinition != null ? item.condition * batteryDefinition.maxCharge : null,
            batteryMaxCharge: battery ? (battery.hasBattery ? battery.maxCharge : null) : batteryDefinition?.maxCharge,
            batteryType: battery ? battery.batteryType : batteryDefinition != null ? id : null,
            liquidContents: (liquid ? liquid.stack : null)?.Where(stack => stack != null)
                .Select(stack => new KeyValuePair<string, double>(stack.liquidId, stack.amount)));
        return liquid ? state.WithLiquidQualities(ReadLiquidQualities) : state;
    }

    private static IEnumerable<string>? ReadLiquidQualities(string id)
    {
        LiquidType? type = null;
        Liquids.Registry?.TryGetValue(id, out type);
        var qualities = type?.qualities;
        if ((qualities == null || qualities.Count == 0) && LiquidRegistry.TryGetCustomInfo(id, out var custom))
            qualities = custom?.qualities;
        return qualities?.Where(quality => quality != null).Select(quality => quality.id);
    }

    /// <summary>Sorts a snapshot of live items without changing the inventory.</summary>
    /// <param name="items">Live item instances to sort.</param>
    /// <param name="profile">An optional profile. Defaults to the shared player profile.</param>
    /// <returns>A newly sorted list of the same instances.</returns>
    public static IReadOnlyList<Item> Sort(IEnumerable<Item> items, SortProfile? profile = null) =>
        InventorySortApi.Sort(items, Describe, profile);

    internal static string DisplayModName(string id)
    {
        if (id == VanillaModId) return "Casualties: Unknown";
        if (id == UnknownModId) return "Unknown source";
        return Chainloader.PluginInfos.TryGetValue(id, out var plugin) ? plugin.Metadata.Name : id;
    }

    private static readonly Dictionary<string, (global::ItemInfo? Source, bool Registered, bool CheckedPrefab, IconData? Icon)>
        icons = new(StringComparer.OrdinalIgnoreCase);
    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<Sprite, IconData> spriteData = new();

    private sealed class IconData
    {
        internal IconData(Sprite sprite)
        {
            Name = sprite.name;
            var rect = sprite.rect;
            Aspect = rect.width > 0 && rect.height > 0 ? (double)rect.width / rect.height : null;
        }

        internal string Name { get; }
        internal double? Aspect { get; }
        internal string? Shape;

        internal ItemInfo Apply(ItemInfo snapshot) => snapshot.WithIcon(Name, Aspect,
            string.IsNullOrWhiteSpace(snapshot.EquipmentSlot) ? null : Shape);
    }

    private static IconData Features(Sprite sprite, bool equipped)
    {
        var data = spriteData.GetValue(sprite, s => new IconData(s));
        // Keep only the features in the definition cache, never a strong reference to its sprite or atlas.
        if (equipped) data.Shape ??= ReadShape(sprite);
        return data;
    }

    internal static ItemInfo WithSprite(ItemInfo snapshot, Sprite? sprite)
    {
        try { return !sprite ? snapshot : Features(sprite!, !string.IsNullOrWhiteSpace(snapshot.EquipmentSlot)).Apply(snapshot); }
        catch (UnityException) { return snapshot; }
    }

    private static string ReadShape(Sprite sprite)
    {
        try
        {
            var texture = sprite.texture;
            if (!texture || !texture.isReadable || sprite.associatedAlphaSplitTexture ||
                (sprite.packed && (sprite.packingMode == SpritePackingMode.Tight || sprite.packingRotation != SpritePackingRotation.None)))
                return string.Empty;
            var rect = sprite.textureRect;
            int x0 = Mathf.RoundToInt(rect.x), y0 = Mathf.RoundToInt(rect.y);
            int w = Mathf.RoundToInt(rect.width), h = Mathf.RoundToInt(rect.height);
            if (x0 < 0 || y0 < 0 || w <= 0 || h <= 0 || w > texture.width - x0 || h > texture.height - y0) return string.Empty;
            // Read only this sprite rect, never the full atlas. Small pixel-art sprites fit
            // in one native call; oversized mod sprites have a strict 32x32 sample budget.
            if (w <= 32 && h <= 32)
            {
                var pixels = texture.GetPixels(x0, y0, w, h);
                return EquipmentVisualFamily.Measure(w, h, (x, y) => pixels[y * w + x].a >= .5f);
            }
            return EquipmentVisualFamily.Measure(w, h, (x, y) => texture.GetPixel(x0 + x, y0 + y).a >= .5f);
        }
        catch (UnityException) { return string.Empty; }
    }

    private static IconData? ReadIcon(string id, global::ItemInfo? info, bool registered, Item? live)
    {
        if (string.IsNullOrEmpty(id)) return null;
        bool equipped = !string.IsNullOrWhiteSpace(info?.wearSlotId);
        bool preferDefinition = live == null || equipped;
        if (!icons.TryGetValue(id, out var entry) || !ReferenceEquals(info, entry.Source) || registered != entry.Registered ||
            (preferDefinition && !entry.CheckedPrefab && entry.Icon == null))
        {
            IconData? data = null;
            try
            {
                // Only call TryGetIcon for registered IDs: for other IDs it may create a template.
                Sprite? icon = registered && ItemRegistry.TryGetIcon(id, out var custom) ? custom : null;
                if (icon == null && preferDefinition)
                {
                    var prefab = Resources.Load<GameObject>(id);
                    if (prefab != null) icon = prefab.GetComponent<SpriteRenderer>()?.sprite ??
                        prefab.GetComponentsInChildren<SpriteRenderer>(true).Select(r => r.sprite).FirstOrDefault(s => s);
                }
                if (icon == null) icon = CUCoreLib.Helpers.AssetLoader.GetCachedSprite(id);
                if (icon != null) data = Features(icon, equipped);
            }
            catch (Exception) { /* An unavailable icon must not interrupt sorting. */ }
            icons[id] = entry = (info, registered, preferDefinition, data);
        }
        if (entry.Icon != null || live == null) return entry.Icon;
        // Match the game's inventory image; do not turn a bitten fruit or an empty gun into its definition icon.
        try
        {
            var sprite = live.GetComponent<SpriteRenderer>()?.sprite;
            return sprite == null ? null : Features(sprite, equipped);
        }
        catch (Exception) { return null; }
    }

    private static ItemInfo Describe(string id, global::ItemInfo? info, bool registered, int? registryOrder = null, double? condition = null, Item? live = null)
    {
        bool owned = ItemRegistry.TryGetOwnerModGuid(id, out string owner);
        int? originalIndex = vanillaOrder != null && vanillaOrder.TryGetValue(id, out int index) ? index : null;
        bool isVanilla = !owned && !registered && (originalIndex.HasValue || (vanillaOrder == null && info != null));
        string modId = owned ? owner : isVanilla ? VanillaModId : UnknownModId;
        var locale = Locale.currentLang?.main;
        string? name = locale != null && locale.TryGetValue(id, out string localized) ? localized : info?.fullName;
        var qualities = info?.qualities?.Where(quality => quality != null)
            .Select(quality => new KeyValuePair<string, double>(quality.id, quality.amount));
        var snapshot = new ItemInfo(id, name, DisplayModName(modId), isVanilla, info?.category,
            info?.wearSlotId, weight: info?.weight, value: info?.value, condition: condition,
            registryOrder: originalIndex ?? registryOrder, modId: modId, tags: info?.tags?.Split(','),
            wearable: info?.wearable, craftingQualities: qualities);
        snapshot = WithMaterialGrouping(WithRecipes(snapshot, info));
        if (live == null) snapshot = WithDefinitionContainers(snapshot, info);
        if (info != null && !string.IsNullOrWhiteSpace(info.wearSlotId))
            snapshot = snapshot.WithWearableVisualOffset(info.wearableVisualOffset);
        return ReadIcon(id, info, registered, live)?.Apply(snapshot) ?? snapshot;
    }

    private static (List<Recipe>? Source, int Count, Dictionary<string, global::ItemInfo>? Items, int ItemCount,
        MaterialRecipeIndex? Index) materialRecipes;

    internal static ItemInfo WithMaterialGrouping(ItemInfo item)
    {
        var recipes = Recipes.recipes;
        var items = Item.GlobalItems;
        if (recipes == null || items == null) return item;
        if (materialRecipes.Index == null || !ReferenceEquals(materialRecipes.Source, recipes) ||
            materialRecipes.Count != recipes.Count || !ReferenceEquals(materialRecipes.Items, items) ||
            materialRecipes.ItemCount != items.Count)
        {
            var definitions = new Dictionary<string, global::ItemInfo>(items, StringComparer.Ordinal);
            foreach (var id in ItemRegistry.GetRegisteredItemIds())
                if (!definitions.ContainsKey(id) && ItemRegistry.TryGetCustomInfo(id, out var custom)) definitions.Add(id, custom);
            var metadata = definitions.Select(pair => (pair.Key, pair.Value?.category, pair.Value?.tags,
                (IEnumerable<CraftingQuality>?)pair.Value?.qualities));
            materialRecipes = (recipes, recipes.Count, items, items.Count, GameMaterialRecipes.Build(metadata, recipes));
            SortDebugLogger.LogMaterialIndex(materialRecipes.Index, definitions.Count, recipes.Count);
        }
        return materialRecipes.Index.Apply(item);
    }

    internal static ItemInfo WithRecipes(ItemInfo item, global::ItemInfo? info)
    {
        var recipes = Recipes.recipes;
        if (recipes == null || recipes.Count == 0) return item;
        // CUCoreLib injects into the live list. Reindex on late registrations or a new game list.
        if (recipeRoles.Index == null || recipeRoles.Source != recipes || recipeRoles.Count != recipes.Count)
            recipeRoles = (recipes, recipes.Count, new RecipeRoleIndex(recipes));
        return recipeRoles.Index.Apply(item, info?.qualities);
    }

    private static readonly Dictionary<string, (global::ItemInfo? Info, float? Weight)> storageDefinitions = new(StringComparer.Ordinal);

    internal static ItemInfo WithDefinitionContainers(ItemInfo item, global::ItemInfo? info)
    {
        var custom = info as CustomItemInfo;
        if (!storageDefinitions.TryGetValue(item.Id, out var storage) || !ReferenceEquals(storage.Info, info))
        {
            float? weight = custom?.Container?.Capacity;
            if (!weight.HasValue && item.Id.Length > 0)
            {
                var prefab = Resources.Load<GameObject>(item.Id);
                if (prefab && prefab.GetComponent<Container>() is { } container && container) weight = container.maxWeight;
            }
            storageDefinitions[item.Id] = storage = (info, weight);
        }
        var liquid = info as LiquidItemInfo;
        bool isLiquid = custom == null ? liquid != null :
            custom.capacity > 0 || custom.defaultContents?.Count > 0 || custom.Syringe != null;
        float? capacity = liquid?.capacity;
        if (!(capacity > 0) && custom?.Syringe is { } syringe) capacity = syringe.Capacity;
        return storage.Weight.HasValue || isLiquid
            ? item.WithContainerInfo(storage.Weight.HasValue, storage.Weight, isLiquid, capacity) : item;
    }

    internal static void Install(Harmony harmony)
    {
        var capture = new HarmonyMethod(typeof(GameItemCatalog), nameof(CaptureVanilla))
        {
            priority = Priority.First,
            before = new[] { SorterPlugin.CoreLibGuid },
        };
        harmony.Patch(AccessTools.Method(typeof(Item), nameof(Item.SetupItems)), postfix: capture);
    }

    private static void CaptureVanilla()
    {
        icons.Clear();
        storageDefinitions.Clear();
        recipeRoles = default;
        materialRecipes = default;
        if (Item.GlobalItems == null) return;
        vanillaOrder = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        foreach (string id in Item.GlobalItems.Keys)
            vanillaOrder[id] = vanillaOrder.Count;
    }
}
