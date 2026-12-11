using System;
using System.Collections.Generic;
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
    private const BindingFlags Static = BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
    private readonly FieldInfo layout, grid, filtered, page, browse;
    private readonly PropertyInfo scale, id, nativeInfo, isLiquid, isVirtual, icon, visible;
    private readonly OutlinePageCache cache = new();
    private readonly Dictionary<object, int> registryOrder = new();
    private readonly Func<object, ItemInfo> descriptor;
    private readonly MethodInfo connect, arguments, definition;
    private readonly Func<string, string> sourceName;
    private object? provider;
    private ConstructorInfo? constructor;
    private bool qualitiesAvailable;
    private Func<object, string, object>? copyRoles;
    private IReadOnlyList<object>? lastCatalog;
    private int lastRecipeCount;
    private bool outlinesUnavailable;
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
            // SortCatalogByRules has already sorted and removed hidden rows. Preserve its cross-source groups when applicable.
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
        browse = Field(window, "_browseSnapshot", filtered.FieldType);
        visible = Property(item, "IsCatalogVisible", typeof(bool));
        nativeInfo = Property(item, "NativeItemInfo", typeof(global::ItemInfo));
        var type = item.Assembly.GetType("NotEnoughItems.RuleSort", true)!;
        connect = Method(type, "Connect", Static, typeof(Assembly));
        arguments = Method(type, "DescribeArguments", Static, item, typeof(int), typeof(Func<string, string>), typeof(bool));
        definition = Method(type, "DescribeDefinition", Instance, typeof(object), item);
        var names = item.Assembly.GetType("NotEnoughItems.NativeTooltip", true)!;
        sourceName = (Func<string, string>)Method(names, "SourceName", Static, typeof(string)).CreateDelegate(typeof(Func<string, string>));
        descriptor = Describe;
        isLiquid = Property(item, "IsLiquid", typeof(bool));
        isVirtual = Property(item, "IsVirtual", typeof(bool));
        icon = Property(item, "Icon", typeof(Sprite));
    }

    private static MethodInfo Method(Type type, string name, BindingFlags flags, params Type[] signature) =>
        type.GetMethod(name, flags, null, signature, null) ?? throw new MissingMethodException(type.FullName, name);

    private static FieldInfo Field(Type type, string name, Type expected) =>
        type.GetField(name, Instance) is { } field && field.FieldType == expected ? field : throw new MissingFieldException(type.FullName, name);

    private static PropertyInfo Property(Type type, string name, Type expected) =>
        type.GetProperty(name, Instance) is { } p && p.GetGetMethod(true) != null && p.PropertyType == expected ? p : throw new MissingMemberException(type.FullName, name);

    private static void AfterCatalog(object __instance)
    {
        var bridge = active;
        if (bridge == null || !SorterPlugin.ShowGroupOutlines || bridge.outlinesUnavailable || Event.current.type != EventType.Repaint) return;
        try { bridge.Draw(__instance); }
        catch (Exception error)
        {
            bridge.outlinesUnavailable = true;
            bridge.warn("Disabled optional NEI group outlines: " + error.GetBaseException().Message);
        }
    }

    private void Draw(object window)
    {
        // DrawCatalog(_right, _catalogLayout) reads these same fields; its postfix runs before tooltips
        // and in the same GUI matrix. _filtered already includes the active query and actual NEI order.
        var profile = InventorySortApi.CurrentProfile;
        if (profile.Rules.Count == 0) return;
        var bounds = (Rect)grid.GetValue(layout.GetValue(window))!;
        var rows = (IReadOnlyList<object>)filtered.GetValue(window)!;
        int pageIndex = (int)page.GetValue(window)!;
        if (!TryPage(bounds, (float)scale.GetValue(window)!, rows.Count, pageIndex,
                out var first, out int columns, out int start, out int count)) return;
        var recipes = Recipes.recipes;
        int recipeCount = recipes?.Count ?? 0;
        var catalog = (IReadOnlyList<object>?)browse.GetValue(window);
        if (catalog == null) return;
        if (!ReferenceEquals(catalog, lastCatalog))
        {
            registryOrder.Clear();
            foreach (var row in catalog)
                if ((bool)visible.GetValue(row)!) registryOrder.Add(row, registryOrder.Count);
            lastCatalog = catalog;
            cache.Clear();
        }
        if (!ReferenceEquals(recipes, lastRecipes) || recipeCount != lastRecipeCount)
        {
            cache.Clear();
            lastRecipes = recipes;
            lastRecipeCount = recipeCount;
        }
        GroupOutlineRenderer.Draw(cache.Get(profile, rows, start, count, columns, descriptor), columns, first);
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

    // Use NEI's own constructor arguments and descriptor, including source display name, original
    // visible registry index, definition contents, our icon postfix, and the solid-only role copier.
    private ItemInfo Describe(object row)
    {
        if (provider == null)
        {
            provider = connect.Invoke(null, new object[] { typeof(ItemInfo).Assembly })
                ?? throw new InvalidOperationException("NEI could not connect to the sorter.");
            var type = provider.GetType();
            constructor = (ConstructorInfo)Field(type, "_describe", typeof(ConstructorInfo)).GetValue(provider)!;
            qualitiesAvailable = (bool)Field(type, "_describesQualities", typeof(bool)).GetValue(provider)!;
            copyRoles = (Func<object, string, object>?)Field(type, "_copyCraftingRoles", typeof(Func<object, string, object>)).GetValue(provider);
        }
        var args = (object[])arguments.Invoke(null, new object[] { row, registryOrder[row], sourceName, qualitiesAvailable })!;
        var snapshot = (ItemInfo)definition.Invoke(provider, new[] { constructor!.Invoke(args), row })!;
        if (copyRoles != null && !(bool)isLiquid.GetValue(row)! && !(bool)isVirtual.GetValue(row)!)
            snapshot = (ItemInfo)copyRoles(snapshot, (string)id.GetValue(row)!);
        return snapshot;
    }

    private static bool KeepVisualOrder<T>(IEnumerable<T> __0, ref T[] __result)
    {
        var rules = InventorySortApi.CurrentProfile.Rules;
        // The verified provider passes a visible CatalogItem[] to its Rules-only regrouping helper.
        if (rules.Count == 0 || rules[0].Kind is not (RuleKind.VisualSimilarity or RuleKind.MaterialRecipe or
            RuleKind.ContainerGroup or RuleKind.LiquidContainerGroup) || __0 is not T[] sorted) return true;
        __result = sorted;
        return false;
    }

    private static void AddCatalogIcon(object __1, ref object __result)
    {
        var bridge = active;
        if (bridge == null || __result is not ItemInfo item) return;
        bool solid = !(bool)bridge.isLiquid.GetValue(__1)! && !(bool)bridge.isVirtual.GetValue(__1)!;
        if (solid)
        {
            item = GameItemCatalog.WithMaterialGrouping(item);
            var info = bridge.nativeInfo.GetValue(__1) as global::ItemInfo;
            item = GameItemCatalog.WithDefinitionContainers(GameItemCatalog.WithRecipes(item, info), info);
            if (!string.IsNullOrWhiteSpace(item.EquipmentSlot) && info != null)
                item = item.WithWearableVisualOffset(info.wearableVisualOffset);
        }
        __result = GameItemCatalog.WithSprite(item, bridge.icon.GetValue(__1) as Sprite);
    }
}
