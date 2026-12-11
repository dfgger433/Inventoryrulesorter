using System;
using System.Collections.Generic;
using Jint;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace InventoryRuleSorter.Tests;

[TestClass]
public class ScriptItemDataTests
{
    private static ItemInfo Example() => new ItemInfo("kit", "Kit", "Vanilla", true, "tools", "pack",
        weight: 1.25, value: 4, condition: 0.75, count: 0, registryOrder: 6, modId: "base",
        tags: new[] { "portable", "used" }, wearable: false,
        craftingQualities: new Dictionary<string, double> { ["__proto__"] = 3, ["constructor"] = 2 })
        .WithCraftingRoles(CraftingRole.Tool | CraftingRole.Material).WithIcon("kit-icon", 1.5, "wide").WithWearableVisualOffset(-2)
        .WithRuntimeState(5, 10, "ammo", 6.5, 8, "AA", null, 10,
            new Dictionary<string, double> { ["water"] = 2.5 })
        .WithLiquidQualities(_ => new[] { "clean" });

    [TestMethod]
    public void ExposesNativeDataAndPreservesSpecialMapKeys()
    {
        using var engine = new Engine();
        engine.SetValue("item", ScriptItemData.ToJsObject(engine, Example()));
        Assert.IsTrue(engine.Evaluate("""
            item.id === 'kit' && item.name === 'Kit' && item.category === 'tools' &&
            item.modId === 'base' && item.modName === 'Vanilla' && item.isVanilla === true &&
            item.equipmentSlot === 'pack' && item.wearable === false && item.wearableVisualOffset === -2 && item.iconShape === 'wide' &&
            item.weight === 1.25 && item.value === 4 && item.condition === 0.75 &&
            item.count === 0 && item.registryOrder === 6 && item.iconAspect === 1.5 && item.iconName === 'kit-icon' &&
            Array.isArray(item.tags) && item.tags.join(',') === 'portable,used' && item.tags.includes('used') &&
            Array.isArray(item.roles) && item.roles.join(',') === 'tool,material' &&
            item.qualities.__proto__ === 3 && item.qualities.constructor === 2 && !('GetType' in item) &&
            Object.getPrototypeOf(item) === null && Object.getPrototypeOf(item.qualities) === null &&
            Object.getPrototypeOf(item.liquidContents) === null &&
            item.ammoRounds === 5 && item.ammoMaxRounds === 10 && item.ammoType === 'ammo' &&
            item.batteryCharge === 6.5 && item.batteryMaxCharge === 8 && item.batteryType === 'AA' &&
            item.liquidTotal === 2.5 && item.liquidCapacity === 10 && item.liquidContents.water === 2.5 &&
            item.liquidQualities.join(',') === 'clean' && item.liquidTypeIds.join(',') === 'water'
            """).AsBoolean());
    }

    [TestMethod]
    public void FreezesContainersIncludingArrayLengthAndDoesNotShareCopies()
    {
        using var engine = new Engine();
        var source = Example();
        engine.SetValue("a", ScriptItemData.ToJsObject(engine, source));
        engine.SetValue("b", ScriptItemData.ToJsObject(engine, source));
        Assert.IsTrue(engine.Evaluate("""
            [a, a.tags, a.qualities, a.roles, a.liquidContents, a.liquidTypeIds, a.liquidQualities].every(Object.isFrozen) &&
            a !== b && a.tags !== b.tags && a.qualities !== b.qualities &&
            !Reflect.set(a, 'name', 'changed') && !Reflect.defineProperty(a.qualities, 'new', {value: 4}) &&
            !Reflect.deleteProperty(a.tags, '0') && !Reflect.set(a.tags, 'length', 0) &&
            !Reflect.set(a.roles, 0, 'changed') && b.tags[0] === 'portable'
            """).AsBoolean());
    }

    [TestMethod]
    public void MissingAndNonFiniteMetadataUseNullOrEmptyCollections()
    {
        using var engine = new Engine();
        var source = new ItemInfo(null, null, null, false, null, null, weight: double.NaN,
            condition: double.PositiveInfinity).WithRuntimeState(batteryCharge: double.NegativeInfinity);
        engine.SetValue("item", ScriptItemData.ToJsObject(engine, source));
        Assert.IsTrue(engine.Evaluate("""
            item.weight === null && item.condition === null && item.batteryCharge === null && item.wearable === null &&
            item.ammoRounds === null && item.value === null && item.liquidTotal === null && item.id === '' &&
            item.iconShape === '' && item.wearableVisualOffset === null &&
            item.tags.length === 0 && item.roles.length === 0 && Object.keys(item.qualities).length === 0 &&
            Object.isFrozen(item.tags) && Object.isFrozen(item.liquidContents)
            """).AsBoolean());
        Assert.ThrowsExactly<ArgumentNullException>(() => ScriptItemData.ToJsObject(engine, null!));
        Assert.ThrowsExactly<ArgumentNullException>(() => ScriptItemData.ToJsObject(null!, source));
    }
}
