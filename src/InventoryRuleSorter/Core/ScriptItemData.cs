#nullable enable

using System;
using System.Collections.Generic;
using Acornima.Ast;
using Jint;
using Jint.Native;
using Jint.Native.Object;
using Jint.Runtime.Descriptors;
using Jint.Runtime.Interop;

namespace InventoryRuleSorter;

/// <summary>Copies the rule-visible portion of an item into native, immutable JavaScript values.</summary>
internal static class ScriptItemData
{
    // Allocate all three null-prototype records together without consulting mutable JS globals.
    private static readonly Prepared<Script> EmptyRecords = Engine.PrepareScript(
        "({ __proto__: null, qualities: { __proto__: null }, liquidContents: { __proto__: null } })");

    internal static JsValue ToJsObject(Engine engine, ItemInfo item)
    {
        if (engine == null) throw new ArgumentNullException(nameof(engine));
        if (item == null) throw new ArgumentNullException(nameof(item));

        var data = engine.Evaluate(EmptyRecords).AsObject();
        Add(data, "id", item.Id);
        Add(data, "name", item.Name);
        Add(data, "category", item.Category);
        Add(data, "tags", Strings(engine, item.Tags));
        Add(data, "qualities", FillNumbers(data.Get("qualities").AsObject(), item.CraftingQualities));
        Add(data, "roles", Roles(engine, item.CraftingRoles));
        Add(data, "materialRecipe", item.FirstTierMaterial is { } family ? (JsValue)family.Root : JsValue.Null);
        Add(data, "materialGroup", item.MaterialDependencyGroup is { } group ? (JsValue)group : JsValue.Null);
        Add(data, "isRecipeMaterial", item.IsRecipeMaterial);
        Add(data, "materialTier", Number(item.MaterialTier));
        Add(data, "modId", item.ModId);
        Add(data, "modName", item.ModName);
        Add(data, "isVanilla", item.IsVanilla);
        Add(data, "vanillaGroup", VanillaVisualGroups.Find(item) is { } purpose ? (JsValue)purpose : JsValue.Null);
        Add(data, "equipmentSlot", item.EquipmentSlot);
        Add(data, "wearable", item.Wearable.HasValue ? (JsValue)item.Wearable.Value : JsValue.Null);
        Add(data, "iconName", item.IconName);
        Add(data, "iconAspect", Number(item.IconAspect));
        Add(data, "iconShape", item.IconShape);
        Add(data, "wearableVisualOffset", Number(item.WearableVisualOffset));
        Add(data, "weight", Number(item.Weight));
        Add(data, "value", Number(item.Value));
        Add(data, "condition", Number(item.Condition));
        Add(data, "count", Number(item.Count));
        Add(data, "registryOrder", Number(item.RegistryOrder));
        Add(data, "ammoRounds", Number(item.AmmoRounds));
        Add(data, "ammoMaxRounds", Number(item.AmmoMaxRounds));
        Add(data, "ammoType", item.AmmoType);
        Add(data, "batteryCharge", Number(item.BatteryCharge));
        Add(data, "batteryMaxCharge", Number(item.BatteryMaxCharge));
        Add(data, "batteryType", item.BatteryType);
        Add(data, "isContainer", item.IsContainer);
        Add(data, "containerCapacity", Number(item.ContainerCapacity));
        Add(data, "isLiquidContainer", item.IsLiquidContainer);
        Add(data, "hasRecipe", new ClrFunction(engine, "hasRecipe", (_, args) =>
        {
            if (args.Length > 2 || args.Length > 0 && !args[0].IsString() || args.Length == 2 && !args[1].IsString()) return false;
            string? id = args.Length == 0 ? null : args[0].AsString().Trim();
            CraftingRole role = args.Length == 2 ? args[1].AsString() switch
            {
                "tool" => CraftingRole.Tool, "material" => CraftingRole.Material, "product" => CraftingRole.Product,
                _ => CraftingRole.None,
            } : CraftingRole.Tool | CraftingRole.Material | CraftingRole.Product;
            return role != CraftingRole.None && id != string.Empty && item.MatchesRecipe(id, role);
        }, 2));
        Add(data, "hasLiquid", new ClrFunction(engine, "hasLiquid", (_, args) => args.Length switch
        {
            0 => item.LiquidTypeIds.Count > 0 || item.LiquidTotal > 0,
            1 when args[0].IsString() => item.LiquidContents.ContainsKey(args[0].AsString().Trim()),
            _ => false,
        }, 1));
        Add(data, "liquidTotal", Number(item.LiquidTotal));
        Add(data, "liquidCapacity", Number(item.LiquidCapacity));
        Add(data, "liquidContents", FillNumbers(data.Get("liquidContents").AsObject(), item.LiquidContents));
        Add(data, "liquidTypeIds", Strings(engine, item.LiquidTypeIds));
        Add(data, "liquidQualities", Strings(engine, item.LiquidQualities));
        data.PreventExtensions();
        return data;
    }

    private static JsValue Number(double? n) =>
        n is double value && !double.IsNaN(value) && !double.IsInfinity(value) ? (JsValue)value : JsValue.Null;

    // Define an own data property: even a mod-supplied "__proto__" is just a key.
    private static void Add(ObjectInstance target, JsValue key, JsValue value) =>
        target.DefineOwnProperty(key, new PropertyDescriptor(value, writable: false, enumerable: true, configurable: false));

    private static ObjectInstance FillNumbers(ObjectInstance map, IReadOnlyDictionary<string, double> values)
    {
        foreach (var pair in values) Add(map, pair.Key, Number(pair.Value));
        map.PreventExtensions();
        return map;
    }

    private static JsArray Strings(Engine engine, IReadOnlyList<string> values)
    {
        var array = new JsArray(engine, length: (uint)values.Count);
        for (int i = 0; i < values.Count; i++) Add(array, i, values[i]);
        return FinishArray(array);
    }

    private static JsArray Roles(Engine engine, CraftingRole? roles)
    {
        var array = new JsArray(engine);
        var flags = roles.GetValueOrDefault();
        if ((flags & CraftingRole.Tool) != 0) Add(array, 0, "tool");
        if ((flags & CraftingRole.Material) != 0) Add(array, array.Length, "material");
        return FinishArray(array);
    }

    private static JsArray FinishArray(JsArray array)
    {
        array.DefineOwnProperty("length", new PropertyDescriptor(array.Length, writable: false, enumerable: false, configurable: false));
        array.PreventExtensions();
        return array;
    }
}
