using System.Collections.Generic;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace InventoryRuleSorter.Tests;

[TestClass]
public sealed class ContainerRuleTests
{
    [TestMethod]
    public void StorageRuleOnlyGroupsStorageAndSortsByMaximumWeight()
    {
        var profile = new SortProfile([new SortRule(RuleKind.ContainerGroup, descending: true)]);
        var input = new[] { Item("other"), Bottle("bottle", 900), Storage("small", 3.25),
            Storage("unknown", null), Storage("large", 7.5), Item("last") };
        AssertIds(profile, input, "large", "small", "unknown", "other", "bottle", "last");
        AssertIds(new SortProfile([profile.Rules[0].WithDirection(false)]), input,
            "small", "large", "unknown", "other", "bottle", "last");
    }

    [TestMethod]
    public void LiquidContainerRuleUsesCapacityThenVolumeThenActualIds()
    {
        var profile = new SortProfile([new SortRule(RuleKind.LiquidContainerGroup, descending: true)]);
        var input = new[] { Item("other"), Bottle("empty-large", 600, []), Storage("pack", 10),
            Bottle("water", 300, [("Water", 150)]).WithLiquidQualities(_ => ["aaa"]),
            Bottle("mixture", 300, [("Water", 50), ("oil", 100)]),
            Bottle("empty", 300, []), Bottle("more", 300, [("water", 250)]),
            Bottle("no-runtime", 300), Bottle("unknown-capacity", null, [("water", 200)]),
            Bottle("oil", 300, [("oil", 150)]).WithLiquidQualities(_ => ["zzz"]) };
        AssertIds(profile, input, "empty-large", "more", "oil", "mixture", "water", "empty",
            "no-runtime", "unknown-capacity", "other", "pack");
        var reverse = new SortProfile([profile.Rules[0].WithDirection(false)]);
        AssertIds(reverse, input, "empty", "oil", "mixture", "water", "more", "no-runtime",
            "empty-large", "unknown-capacity", "other", "pack");
    }

    [TestMethod]
    public void CatalogLiquidRowsAndModMedicinesAreNotVessels()
    {
        var test = JavaScriptRule.Compile("function matches(item) { return !item.isLiquidContainer && item.hasLiquid('dose'); }");
        var row = new ItemInfo("dose", null, null, true, "Liquid", null)
            .WithRuntimeState(liquidTotal: double.NaN, liquidContents: [new("dose", 1)]);
        Assert.IsTrue(test.Evaluate(row, _ => false));
        foreach (var category in new[] { " DRUG ", "medicine", "ModStim", "custom" })
        {
            var drug = new ItemInfo("pill", null, "Addon", false, category, null,
                tags: category == "custom" ? [" Medicine "] : null)
                .WithRuntimeState(liquidCapacity: 5, liquidContents: [new("dose", 1)]);
            Assert.IsTrue(test.Evaluate(drug, _ => false), category);
        }
        Assert.IsFalse(Item("non-vessel").WithRuntimeState(liquidCapacity: 0, liquidContents: []).IsLiquidContainer);
        Assert.IsTrue(Item("empty-bottle").WithRuntimeState(liquidCapacity: 300, liquidContents: []).IsLiquidContainer);
    }

    [TestMethod]
    public void LiquidPredicateUsesPositiveLiveContentsAndNeverContainerCapacity()
    {
        var script = JavaScriptRule.Compile("""
            function matches(item) {
                return item.isLiquidContainer && item.hasLiquid() && item.hasLiquid(' WATER ') &&
                    !item.hasLiquid('oil') && !item.hasLiquid('constructor') && !item.hasLiquid(3) &&
                    !item.hasLiquid('water', 'oil') && item.liquidContents.water === 30;
            }
            """);
        Assert.IsTrue(script.Evaluate(Bottle("filled", 200, [("water", 20), ("WATER", 10), ("oil", 0)]), _ => false));
        Assert.IsFalse(script.Evaluate(Bottle("empty", 200, []), _ => false));
        Assert.IsFalse(script.Evaluate(Bottle("definition", 200), _ => false));
        Assert.IsFalse(script.Evaluate(Storage("bag", 10), _ => false));
    }

    private static ItemInfo Item(string id) => new(id, id, "Base", true, null, null);
    private static ItemInfo Storage(string id, double? capacity) => Item(id).WithContainerInfo(true, capacity, false, null);
    private static ItemInfo Bottle(string id, double? capacity, (string Id, double Amount)[]? contents = null) =>
        Item(id).WithContainerInfo(false, null, true, capacity).WithRuntimeState(liquidContents:
            contents?.Select(x => new KeyValuePair<string, double>(x.Id, x.Amount)));

    private static void AssertIds(SortProfile profile, ItemInfo[] input, params string[] expected) =>
        CollectionAssert.AreEqual(expected, RuleSorter.Sort(input, profile).Select(item => item.Id).ToArray());
}
