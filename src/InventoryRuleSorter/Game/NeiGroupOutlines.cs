using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using BepInEx.Bootstrap;
using HarmonyLib;
using UnityEngine;

namespace InventoryRuleSorter;

// NEI is optional. Bind only the installed plug-in and keep all NEI types out of our assembly references.
internal sealed class NeiGroupOutlines
{
    private const BindingFlags Instance = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
    private static NeiGroupOutlines? active;
    private readonly Action<string> warn;
    private readonly FieldInfo layout, grid, filtered, page;
    private readonly PropertyInfo scale, id, category, nativeInfo, tags, qualities, isLiquid, isVirtual, icon;
    private readonly List<string> keys = new();
    private IReadOnlyList<object>? lastRows;
    private int lastStart, lastRecipeCount;
    private List<Recipe>? lastRecipes;

    internal static void Install(Harmony harmony, Action<string> warn)
    {
        const string guid = "casualtiesunknown.notenoughitems";
        if (!Chainloader.PluginInfos.TryGetValue(guid, out var plugin) || plugin.Instance == null) return;
        Install(harmony, warn, plugin.Instance.GetType().Assembly);
    }

    internal static void Install(Harmony harmony, Action<string> warn, Assembly assembly)
    {
        try
        {
            var window = assembly.GetType("NotEnoughItems.NeiWindow", true)!;
            var item = assembly.GetType("NotEnoughItems.CatalogItem", true)!;
            var panel = assembly.GetType("NotEnoughItems.NeiLayout+CatalogPanel", true)!;
            var draw = window.GetMethod("DrawCatalog", Instance, null, new[] { typeof(Rect), panel }, null);
            if (draw?.ReturnType != typeof(void)) throw new MissingMethodException(window.FullName, "DrawCatalog");
            var bridge = new NeiGroupOutlines(window, item, panel, warn);
            harmony.Patch(draw, postfix: new HarmonyMethod(typeof(NeiGroupOutlines), nameof(AfterCatalog)));
            active = bridge;
            // This method's only caller is SortCatalogByRules, after the provider has sorted
            // and removed hidden rows. An explicit first visual stage owns the cross-source order.
            var fallback = assembly.GetType("NotEnoughItems.CatalogListing")?.GetMethod("ApplyRuleFallback",
                BindingFlags.Static | BindingFlags.NonPublic, null, new[] { typeof(IEnumerable<>).MakeGenericType(item) }, null);
            if (fallback?.ReturnType == item.MakeArrayType())
            {
                var prefix = typeof(NeiGroupOutlines).GetMethod(nameof(KeepVisualOrder), BindingFlags.Static | BindingFlags.NonPublic)!;
                harmony.Patch(fallback, prefix: new HarmonyMethod(prefix.MakeGenericMethod(item)));
            }
            // NEI 0.3.30 passes category/slot/qualities and recipe roles to Rules, but omits its icon.
            var describe = assembly.GetType("NotEnoughItems.RuleSort")?.GetMethod("DescribeDefinition", Instance,
                null, new[] { typeof(object), item }, null);
            if (describe?.ReturnType == typeof(object))
                harmony.Patch(describe, postfix: new HarmonyMethod(typeof(NeiGroupOutlines), nameof(AddCatalogIcon)));
        }
        catch (Exception error) { warn("Could not fully bind optional NEI catalog integration: " + error.GetBaseException().Message); }
    }

    private NeiGroupOutlines(Type window, Type item, Type panel, Action<string> warn)
    {
        this.warn = warn;
        layout = Field(window, "_catalogLayout", panel);
        grid = Field(panel, "Grid", typeof(Rect));
        filtered = Field(window, "_filtered", typeof(IReadOnlyList<>).MakeGenericType(item));
        page = Field(window, "_page", typeof(int));
        scale = Property(window, "IconScale", typeof(float));
        id = Property(item, "Id", typeof(string));
        category = Property(item, "CategoryId", typeof(string));
        nativeInfo = Property(item, "NativeItemInfo", typeof(global::ItemInfo));
        tags = Property(item, "Tags", typeof(IReadOnlyList<string>));
        qualities = Property(item, "Qualities", typeof(IReadOnlyList<CraftingQuality>));
        isLiquid = Property(item, "IsLiquid", typeof(bool));
        isVirtual = Property(item, "IsVirtual", typeof(bool));
        icon = Property(item, "Icon", typeof(Sprite));
    }

    private static FieldInfo Field(Type type, string name, Type expected) =>
        type.GetField(name, Instance) is { } field && field.FieldType == expected ? field : throw new MissingFieldException(type.FullName, name);

    private static PropertyInfo Property(Type type, string name, Type expected) =>
        type.GetProperty(name, Instance) is { } p && p.GetGetMethod(true) != null && p.PropertyType == expected ? p : throw new MissingMemberException(type.FullName, name);

    private static void AfterCatalog(object __instance)
    {
        var bridge = active;
        if (bridge == null || !SorterPlugin.ShowGroupOutlines || Event.current.type != EventType.Repaint) return;
        try { bridge.Draw(__instance); }
        catch (Exception error)
        {
            active = null;
            bridge.warn("Disabled optional NEI catalog integration: " + error.GetBaseException().Message);
        }
    }

    private void Draw(object window)
    {
        // DrawCatalog(_right, _catalogLayout) reads these same fields; its postfix runs before tooltips
        // and in the same GUI matrix. _filtered already includes the active query and actual NEI order.
        var bounds = (Rect)grid.GetValue(layout.GetValue(window))!;
        var rows = (IReadOnlyList<object>)filtered.GetValue(window)!;
        int pageIndex = (int)page.GetValue(window)!;
        if (!TryPage(bounds, (float)scale.GetValue(window)!, rows.Count, pageIndex,
                out var first, out int columns, out int start, out int count)) return;
        var recipes = Recipes.recipes;
        int recipeCount = recipes?.Count ?? 0;
        if (!ReferenceEquals(rows, lastRows) || start != lastStart || keys.Count != count ||
            !ReferenceEquals(recipes, lastRecipes) || recipeCount != lastRecipeCount)
        {
            keys.Clear();
            for (int i = start; i < start + count; i++) keys.Add(Key(rows[i]));
            lastRows = rows;
            lastStart = start;
            lastRecipes = recipes;
            lastRecipeCount = recipeCount;
        }
        GroupOutlineRenderer.Draw(keys, columns, first);
    }

    // Mirrors the actual grid/paging in NeiWindow.DrawCatalog (0.3.30); includes its one-unit gutter.
    internal static bool TryPage(Rect grid, float iconScale, int total, int page, out Rect first,
        out int columns, out int start, out int count)
    {
        float cell = Math.Min(28f * iconScale, Math.Min(grid.width, grid.height));
        first = new Rect(grid.x, grid.y, cell, cell);
        columns = start = count = 0;
        if (cell < 12f || total == 0) return false;
        columns = (int)(grid.width / cell);
        int capacity = columns * (int)(grid.height / cell);
        if (capacity <= 0 || page < 0 || page > (total - 1) / capacity) return false;
        start = page * capacity;
        count = Math.Min(capacity, total - start);
        return true;
    }

    private string Key(object row)
    {
        string itemId = (string)id.GetValue(row)!;
        var info = (global::ItemInfo?)nativeInfo.GetValue(row);
        var item = new ItemInfo(itemId, null, null, false, (string)category.GetValue(row)!, info?.wearSlotId,
            tags: (IReadOnlyList<string>)tags.GetValue(row)!, craftingQualities: ((IReadOnlyList<CraftingQuality>)qualities.GetValue(row)!)
                .Where(q => q != null).Select(q => new KeyValuePair<string, double>(q.id, q.amount)));
        // Mirrors NEI RuleSort's descriptor, including its solid-only recipe role lookup. A liquid
        // and an item can have identical raw IDs; liquid/virtual rows must keep their own metadata.
        if (!(bool)isLiquid.GetValue(row)! && !(bool)isVirtual.GetValue(row)! &&
            GameItemCatalog.TryGetItem(itemId, out var gameItem)) item = item.WithCraftingRoles(gameItem!.CraftingRoles);
        return VisualClassification.GetKey(item);
    }

    private static bool KeepVisualOrder<T>(IEnumerable<T> __0, ref T[] __result)
    {
        var rules = InventorySortApi.CurrentProfile.Rules;
        // The verified provider passes a visible CatalogItem[] to its Rules-only regrouping helper.
        if (rules.Count == 0 || rules[0].Kind != RuleKind.VisualSimilarity || __0 is not T[] sorted) return true;
        __result = sorted;
        return false;
    }

    private static void AddCatalogIcon(object __1, ref object __result)
    {
        var bridge = active;
        if (bridge == null || __result is not ItemInfo item || item.IconName.Length != 0) return;
        if (bridge.icon.GetValue(__1) is not Sprite sprite || !sprite) return;
        try
        {
            var rect = sprite.rect;
            __result = item.WithIcon(sprite.name, rect.height > 0 ? (double)rect.width / rect.height : null);
        }
        catch (UnityException) { /* Preserve the provider's valid definition if its sprite is unavailable. */ }
    }
}
