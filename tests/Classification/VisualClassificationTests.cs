extern alias GameAssembly;

using System.Collections.Generic;
using NativeRecipes = GameAssembly::Recipes;
using System.Linq;
using InventoryRuleSorter;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace SorterTests;

[TestClass]
public sealed class VisualClassificationTests
{
    private static ItemInfo Item(string id, string? category = null, string? slot = null,
        CraftingRole? role = null, string[]? tags = null, params string[] qualities) =>
        new ItemInfo(id, id, null, false, category, slot, tags: tags,
            craftingQualities: qualities.Select((q, level) => new KeyValuePair<string, double>(q, level)))
            .WithCraftingRoles(role);

    private static SortRule Visual(string expression, bool descending = false) =>
        SortRule.VisualSimilarity("function score(distance) { return " + expression + "; }", descending);

    [TestMethod]
    public void MetadataIdentifiesVanillaAndModToolsWithoutMistakingMaterialsForTools()
    {
        // The native makeshiftdiggingtool and flimsyknife definitions have category "custom" and tag "tool".
        Assert.AreEqual("tool:multi:2", VisualClassification.GetKey(Item("makeshiftdiggingtool", "custom", tags: [" Tool "], qualities: ["hammering", "cutting"])));
        Assert.AreEqual("tool:single:cutting", VisualClassification.GetKey(Item("flimsyknife", "custom", tags: ["tool"], qualities: [" CUTTING ", "cutting"])));
        Assert.AreEqual("other", VisualClassification.GetKey(Item("scraptube", tags: ["material"], qualities: ["hammering"])));
        Assert.AreEqual("other", VisualClassification.GetKey(Item("torch", "utility", qualities: ["firestarter"])));
        Assert.AreEqual("equipment:hat", VisualClassification.GetKey(Item("gear-tool", "tool", " Hat ", qualities: ["cutting"])));
        Assert.AreEqual("tool:single:mod:polish", VisualClassification.GetKey(Item("custom1", " TOOL ", qualities: [" MOD:Polish "])));
        Assert.AreEqual("tool:single:mod:polish", VisualClassification.GetKey(Item("custom2", "tool", role: CraftingRole.Tool | CraftingRole.Material, qualities: ["mod:polish"])));
        Assert.AreEqual("tool:none", VisualClassification.GetKey(Item("specific-recipe-tool", tags: ["tool"], role: CraftingRole.Tool)));
        Assert.AreEqual("other", VisualClassification.GetKey(Item("canvas", "trash", "  ", CraftingRole.Material, qualities: ["rippable"])));
        Assert.AreEqual("other", VisualClassification.GetKey(Item("custom3", qualities: ["wood", "mod:polish"])));
        Assert.AreEqual("other", VisualClassification.GetKey(Item("consumed-only", role: CraftingRole.Material, qualities: ["firestarter"])));
    }

    [TestMethod]
    public void RetainedRecipeInputsDoNotAutomaticallyBecomeTools()
    {
        var previous = NativeRecipes.recipes;
        try
        {
            NativeRecipes.SetUpRecipes();
            var index = new RecipeRoleIndex(NativeRecipes.recipes);
            void Check(string id, string category, string[] tags, string[] qualities, float level, string expected)
            {
                var native = qualities.Select(q => new CraftingQuality(q, level)).ToList();
                Assert.AreEqual(expected, VisualClassification.GetKey(Item(id, category, role: index.GetRoles(id, native), tags: tags, qualities: qualities)));
            }
            Check("flimsyknife", "custom", ["tool"], ["cutting"], 8, "tool:single:cutting");
            Check("scraptube", "custom", ["material"], ["hammering"], 2, "other");
            Check("stick", "custom", ["material"], ["hammering", "flammable"], 1, "other");
            Check("torch", "utility", ["cangetwet", "backflip"], ["firestarter"], 5, "other");
            Check("canvas", "custom", ["material"], ["rippable"], 1, "other");
            Check("woodscraps", "custom", ["material"], ["flammable"], 1, "other");
        }
        finally { NativeRecipes.recipes = previous; }
    }

    [TestMethod]
    public void LowerStrengthBandsPrecedeVisualDistanceWithinEachToolClass()
    {
        ItemInfo Make(string id, params double[] levels) => new ItemInfo(id, null, null, true, "tool", null,
            craftingQualities: levels.Select((amount, index) => new KeyValuePair<string, double>(index == 0 ? "cutting" : "custom:work", amount)));
        var input = new[] { Make("strong", 500), Make("mixed-high", 3, 40), Make("weak", 0), Make("even", 4, 4), Make("mixed-low", 1, 40), Make("middle", 8) };
        foreach (bool descending in new[] { false, true })
        {
            var profile = new SortProfile([Visual("0", descending)]);
            CollectionAssert.AreEqual(new[] { "weak", "middle", "strong", "even", "mixed-low", "mixed-high" },
                RuleSorter.Sort(input, profile).Select(item => item.Id).ToArray());
        }
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void ArbitraryJsWeightCannotSplitSlotsOrToolClasses(bool descending)
    {
        var items = new[]
        {
            Item("other"), Item("three", "tool", qualities: ["a", "b", "c"]),
            Item("hat1", slot: "Hat"), Item("cut", "tool", qualities: ["cutting"]),
            Item("two1", "tool", qualities: ["hammering", "cutting"]), Item("back1", slot: "back"),
            Item("zero", "tool"), Item("two2", "tool", qualities: ["m", "z"]),
            Item("single-a", "tool", qualities: ["a"]), Item("hat2", "tool", " HAT "),
            Item("hammer", "tool", qualities: ["hammering"]), Item("single-z", "tool", qualities: ["z"]),
            Item("ten", "tool", qualities: Enumerable.Range(0, 10).Select(n => "q" + n).ToArray()),
            Item("back2", slot: "BACK"),
        }.Select((item, i) => item.WithIcon(i % 3 == 0 ? "same_rod" : "same_box", 1)).ToArray();
        var profile = new SortProfile([Visual("1e250 * distance('IconName')", descending)]);
        var sorted = RuleSorter.Sort(items, profile);
        CollectionAssert.AreEqual(new[] { "equipment:back", "equipment:back", "equipment:hat", "equipment:hat",
            "tool:single:cutting", "tool:single:hammering", "tool:single:a", "tool:single:z", "tool:multi:2",
            "tool:multi:2", "tool:multi:3", "tool:multi:10", "tool:none", "other" }, sorted.Select(VisualClassification.GetKey).ToArray());
    }

    [TestMethod]
    public void WithinOneClassJsOrdersFeaturesAndLeavesTiesToInputOrLaterRules()
    {
        var a = Item("A", slot: "hat").WithIcon("light", 1);
        var b = Item("B", slot: "HAT").WithIcon("heavy", 2);
        var c = Item("C", slot: "hat").WithIcon("light", 1);
        var d = Item("D", slot: "feet");
        var input = new[] { c, b, d, a };
        var rule = Visual("distance('IconName')");
        CollectionAssert.AreEqual(new[] { d, c, a, b }, RuleSorter.Sort(input, new SortProfile([rule])).ToArray());
        CollectionAssert.AreEqual(new[] { d, a, c, b }, RuleSorter.Sort(input, new SortProfile([rule, new SortRule(RuleKind.Id)])).ToArray());
        CollectionAssert.AreEqual(new[] { d, b, c, a }, RuleSorter.Sort(input, new SortProfile([rule.WithDirection(true)])).ToArray());
    }

    [TestMethod]
    public void OnlyVisualStagesApplyHardGroupsAndOnlyInsideTheirPrefix()
    {
        var gear = Item("01", "B", "hat");
        var material = Item("02", "A");
        var tool = Item("03", "B", role: CraftingRole.Tool);
        var items = new[] { gear, tool, material };
        var category = new SortRule(RuleKind.Category);
        CollectionAssert.AreEqual(new[] { material, tool, gear }, RuleSorter.Sort(items.Reverse(), new SortProfile([category])).ToArray());
        CollectionAssert.AreEqual(new[] { material, gear, tool }, RuleSorter.Sort(items, new SortProfile([category, Visual("0")])).ToArray());
        var visual = new SortProfile([Visual("0")]);
        var captured = RuleSorter.CreateComparer(visual, [material]);
        Assert.IsTrue(captured.Compare(gear, material) < 0);
        Assert.IsTrue(captured.Compare(material, Item("another material")) < 0);
    }
}
