using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace InventoryRuleSorter.Tests;

[TestClass]
public class VanillaVisualGroupTests
{
    private static SortRule Visual => InventorySortApi.LoadRuleFile(
        Path.Combine(AppContext.BaseDirectory, "rules", "visual-similarity.json"));

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void VanillaPurposeGroupsFollowTheSameOrderInSortingAndOutlines(bool descending)
    {
        var rule = Visual.WithDirection(descending);
        var profile = new SortProfile([rule]);
        string[] expected = [
            "box", "pouch", "canteen", "saline", "pistol", "smallmagazine", "casing",
            "soup", "bread", "chips", "burger", "banana", "animalflesh", "venomgland", "roselight",
            "digestioncrystalshard", "bandage", "tourniquet", "disinfectant", "splint", "aed",
            "syringe", "painkillers", "firestarter", "lightbulb", "geigercounter", "watch", "filterstraw",
            "sleepingbag", "blueprint", "aichip", "nopopcorn", "present", "smallbattery"
        ];
        var input = expected.Reverse().Select(id => new ItemInfo(id, id, null, true, null, null));
        var sorted = RuleSorter.Sort(input, profile);

        CollectionAssert.AreEqual(expected, sorted.Select(item => item.Id).ToArray());
        for (int i = 0; i < expected.Length; i++)
            StringAssert.StartsWith(OutlinePage.Value(sorted[i], rule, profile), $"vanilla:{i + 1:D2}:", expected[i]);
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void MaterialsStayTogetherAfterPurposeGroupsAndBeforeUngroupedItems(bool descending)
    {
        var rule = Visual.WithDirection(descending);
        var profile = new SortProfile([rule]);
        var torn = new ItemInfo("rippeddressing", "Torn", null, true, "medical", null)
            .WithMaterialFamily(null, tier: (true, 1));
        var bandage = new ItemInfo("bandage", "绷带", null, true, "medical", null);
        var bag = new ItemInfo("pouch", null, null, true, "container", null);
        var family = new ItemInfo("cereal", null, null, true, "food", null)
            .WithMaterialFamily(null, tier: (true, 1), dependencyGroup: "grain");
        var tool = new ItemInfo("torch", null, null, true, "tool", null);
        var equipment = new ItemInfo("purse", null, null, true, "container", "belt");
        var unknown = new ItemInfo("unknown", null, null, true, "medical", null);
        var material = new ItemInfo("unknown-material", null, null, true, null, null, tags: ["material"]);

        ItemInfo[] input = [unknown, torn, family, tool, bag, material, equipment, bandage];
        var sorted = RuleSorter.Sort(input, profile);
        CollectionAssert.AreEqual(new[] { "equipment:belt", "tool:none", "vanilla:02:bags",
            "vanilla:17:dressings", "vanilla:17:dressings", "material:group:grain", "material", "other" },
            sorted.Select(item => OutlinePage.Value(item, rule, profile)).ToArray());
    }

    [TestMethod]
    public void MatchingIdsDoNotOptModsOrCustomClassifiersIntoPurposeGroups()
    {
        var rule = Visual;
        var profile = new SortProfile([rule]);
        var addon = new ItemInfo("bandage", null, "Addon", false, "medical", null);
        var addonMaterial = new ItemInfo("rippeddressing", null, "Addon", false, "medical", null, tags: ["material"]);
        Assert.AreEqual("other", OutlinePage.Value(addon, rule, profile));
        Assert.AreEqual("other", OutlinePage.Value(addonMaterial, rule, profile));

        var vanilla = new ItemInfo("bandage", null, null, true, "medical", null);
        var custom = SortRule.VisualSimilarity("function classifyItem(item, context) { return 'other'; } function score(distance) { return 0; }");
        Assert.AreEqual("other", OutlinePage.Value(vanilla, custom, new SortProfile([custom])));
    }

    [TestMethod]
    public void RebuilderGroupsWithEmergencyEquipmentWithoutAffectingModItems()
    {
        var rule = Visual;
        var storage = new SortRule(RuleKind.ContainerGroup);
        var profile = new SortProfile([rule]);
        ItemInfo Make(bool vanilla) => new ItemInfo("minifleshrebuilder", null, null, vanilla, "utility", null)
            .WithContainerInfo(true, 5, false, null).WithRuntimeState();
        var rebuilder = Make(true);
        var box = new ItemInfo("medkit", null, null, true, "container", null).WithContainerInfo(true, 10, false, null);
        Assert.IsFalse(profile.HasCustomTag(rebuilder, BuiltInTags.Tool));
        Assert.AreEqual("vanilla:21:emergency", OutlinePage.Value(rebuilder, rule, profile));
        Assert.AreEqual("other", OutlinePage.Value(rebuilder, storage, profile));
        CollectionAssert.AreEqual(new[] { box, rebuilder }, RuleSorter.Sort([rebuilder, box], new SortProfile([storage])).ToArray());

        ItemInfo Tagged(bool vanilla) => new ItemInfo("MiniFleshRebuilder", null, null, vanilla, "utility", null, tags: ["tool"]);
        Assert.AreEqual("vanilla:21:emergency", OutlinePage.Value(Tagged(true), rule, profile));
        Assert.AreEqual("tool:none", OutlinePage.Value(Tagged(false), rule, profile));
        Assert.AreEqual("container", OutlinePage.Value(Make(false), rule, profile));
    }

    [TestMethod]
    public void VanillaCerealBowlStaysWithGrainsDespiteLiquidCapacity()
    {
        var rule = Visual;
        var profile = new SortProfile([rule]);
        var liquid = new SortRule(RuleKind.LiquidContainerGroup);
        ItemInfo Make(string id, bool vanilla = true) => new(id, null, null, vanilla, "custom", null);
        var bowl = Make("bowlofcereal").WithContainerInfo(false, null, true, 500);
        var live = bowl.WithRuntimeState(liquidCapacity: 500, liquidContents: [new("milk", 250)]);
        var catalog = Make("BowlOfCereal").WithRuntimeState(liquidCapacity: 500);
        var cereal = new ItemInfo("cereal", null, null, true, "food", null);
        var canteen = Make("canteen").WithContainerInfo(false, null, true, 500);
        var addon = Make("bowlofcereal", vanilla: false).WithRuntimeState(liquidCapacity: 500);

        Assert.AreEqual("vanilla:09:grains", OutlinePage.Value(cereal, rule, profile));
        foreach (var item in new[] { bowl, live, catalog })
        {
            Assert.AreEqual("vanilla:09:grains", OutlinePage.Value(item, rule, profile));
            Assert.AreEqual("other", OutlinePage.Value(item, liquid, profile));
            Assert.AreEqual(500d, item.LiquidCapacity);
        }
        Assert.AreEqual(250d, live.LiquidContents["milk"]);
        Assert.AreEqual("liquid-container", OutlinePage.Value(canteen, rule, profile));
        Assert.AreEqual("liquid-container", OutlinePage.Value(addon, rule, profile));
        CollectionAssert.AreEqual(new[] { canteen, live }, RuleSorter.Sort([live, canteen], new SortProfile([liquid])).ToArray());
    }

    [TestMethod]
    [DataRow("sleepingpills", "drug", "vanilla:23:medication")]
    [DataRow("morphine", "drug", "vanilla:22:injectors")]
    [DataRow("paincream", "medical", "vanilla:18:wound-care")]
    [DataRow("braingrow", "medical", "vanilla:23:medication")]
    [DataRow("syringe", "custom", "vanilla:22:injectors")]
    public void MedicinesKeepTheirPurposesAndLiquidData(string id, string category, string expected)
    {
        var rule = Visual;
        var liquid = new SortRule(RuleKind.LiquidContainerGroup);
        var profile = new SortProfile([rule]);
        var definition = new ItemInfo(id, null, null, true, category, null).WithContainerInfo(false, null, true, 25);
        var live = definition.WithRuntimeState(liquidContents: [new("dose", 5)]);
        var bottle = new ItemInfo("canteen", null, null, true, "custom", null)
            .WithContainerInfo(false, null, true, 500).WithRuntimeState(liquidContents: [new("dose", 5)]);
        foreach (var item in new[] { definition, live })
        {
            Assert.AreEqual(expected, OutlinePage.Value(item, rule, profile));
            Assert.AreEqual("other", OutlinePage.Value(item, liquid, profile));
            Assert.AreEqual(25d, item.LiquidCapacity);
        }
        Assert.AreEqual(5d, live.LiquidTotal);
        Assert.AreEqual("liquid-container", OutlinePage.Value(bottle, rule, profile));
        CollectionAssert.AreEqual(new[] { bottle, live }, RuleSorter.Sort([live, bottle], new SortProfile([liquid])).ToArray());
    }

    [TestMethod]
    [DataRow(false, false)]
    [DataRow(false, true)]
    [DataRow(true, false)]
    [DataRow(true, true)]
    public void ContainerBandsUseMaximumCapacityBeforeContentsAndRecipe(bool vanilla, bool descending)
    {
        var rule = Visual.WithDirection(descending);
        var profile = new SortProfile([rule]);
        ItemInfo Make(string id, string? category = null, string? slot = null) =>
            new(id, id, "Source", vanilla, category, slot, modId: "sample");
        ItemInfo Storage(string id, double? kg) => Make(id).WithContainerInfo(true, kg, false, null);
        ItemInfo Liquid(string id, double? ml, string? contents = null) => Make(id)
            .WithContainerInfo(false, null, true, ml).WithRuntimeState(liquidContents:
                contents == null ? [] : [new(contents, 10)]);
        var equipment = Make("belt", slot: "belt").WithContainerInfo(true, 40, false, null);
        var tool = Make("tool", "tool").WithContainerInfo(false, null, true, 15);
        var small = Storage("z", 1.25);
        var big = Storage("a", 15).WithRecipeAssociations([new("z", CraftingRole.Material)]);
        var tiny = Liquid("waterjug", 25);
        var oil = Liquid("oil", 500, "oil");
        var water = Liquid("water", 500, "water");
        var empty = Liquid("empty", 500);
        var material = Make("part").WithMaterialFamily(null, tier: (true, 1), dependencyGroup: "family")
            .WithRecipeAssociations([new("part", CraftingRole.Product)]);
        ItemInfo[] expected = [equipment, tool, small, big, Storage("unknown", null), tiny, oil, water, empty,
            Liquid("missing", null, "oil"), material, Make("other")];
        CollectionAssert.AreEqual(expected, RuleSorter.Sort(expected.Reverse(), profile).ToArray());
        Assert.AreEqual("container", OutlinePage.Value(small, rule, profile));
        Assert.AreEqual("liquid-container", OutlinePage.Value(tiny, rule, profile));
        Assert.AreEqual(vanilla ? "material:group:family" : "recipe", OutlinePage.Value(material, rule, profile));
    }

    [TestMethod]
    public void ModFallbackOrdersConsumedInputsAcrossFamiliesAndLeavesToolOnlyItemsLast()
    {
        var rule = Visual;
        var profile = new SortProfile([rule]);
        ItemInfo Part(string id, string family, int tier) => new ItemInfo(id, id, "Addon", false, null, null,
            modId: "sample", tags: ["material"]).WithMaterialFamily(null, tier: (true, tier), dependencyGroup: family);
        var raw = Part("zzz", "z", 30).WithRecipeAssociations([new("middle", CraftingRole.Material)]);
        var middle = Part("middle", "m", 20).WithRecipeAssociations([new("aaa", CraftingRole.Material)]);
        var extra = Part("extra", "z", 25).WithRecipeAssociations([new("aaa", CraftingRole.Material)]);
        var product = Part("aaa", "a", 1).WithRecipeAssociations([new("aaa", CraftingRole.Product)]);
        var retained = Part("held", "a", 0).WithRecipeAssociations([new("aaa", CraftingRole.Tool)]);
        var order = RuleSorter.Sort([retained, product, middle, extra, raw], profile).ToList();
        Assert.IsTrue(order.IndexOf(raw) < order.IndexOf(middle));
        Assert.IsTrue(order.IndexOf(middle) < order.IndexOf(product));
        Assert.IsTrue(order.IndexOf(extra) < order.IndexOf(product));
        Assert.AreSame(retained, order.Last());
        Assert.AreEqual("other", OutlinePage.Value(retained, rule, profile));
    }

    [TestMethod]
    public void ExplicitModRuleExemptsOnlyMatchingItemsFromTheDefaultFallback()
    {
        var rule = Visual;
        var group = new RuleGroup("Special", new Dictionary<RuleMatchField, IReadOnlyList<string>>
        {
            [RuleMatchField.ModId] = ["sample"], [RuleMatchField.Tag] = ["chosen"]
        });
        var profile = new SortProfile([new SortRule([group]), rule]);
        ItemInfo Make(string mod, string tag) => new ItemInfo("part", null, "Addon", false, null, null,
            modId: mod, tags: [tag]).WithMaterialFamily(null, tier: (true, 1), dependencyGroup: "family");
        Assert.AreEqual("material:group:family", OutlinePage.Value(Make("SAMPLE", "chosen"), rule, profile));
        Assert.AreEqual("other", OutlinePage.Value(Make("sample", "unmatched"), rule, profile));
        Assert.AreEqual("other", OutlinePage.Value(Make("different", "chosen"), rule, profile));
    }

    [TestMethod]
    public void SourceSpecificClassifierOverridesFallbackAndFallbackKeepsLongIdMatchesAdjacent()
    {
        var rule = SortRule.VisualSimilarity("""
            function classifyItem(item, context) {
                if (item.modId === 'special') return 'material';
                return 'fallback';
            }
            function score(distance) { return 0; }
            """);
        var profile = new SortProfile([rule]);
        ItemInfo Make(string id, string mod) => new ItemInfo(id, id, mod, false, null, null, modId: mod)
            .WithMaterialFamily(null, tier: (true, 1), dependencyGroup: "shared");
        var special = Make("special", "special");
        var a = Make("a_unbroken_text", "normal");
        var b = Make("z_unbroken_text", "normal");
        var order = RuleSorter.Sort([b, Make("middle", "normal"), a, special], profile).ToList();
        Assert.AreSame(special, order.First());
        Assert.AreEqual("material:group:shared", OutlinePage.Value(special, rule, profile));
        Assert.AreEqual("other", OutlinePage.Value(a, rule, profile));
        Assert.AreEqual(1, Math.Abs(order.IndexOf(a) - order.IndexOf(b)));
    }
}
